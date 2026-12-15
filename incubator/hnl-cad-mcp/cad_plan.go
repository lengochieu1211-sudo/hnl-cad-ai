package main

import (
	"bufio"
	"context"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"unicode/utf8"
)

// The CAD command sends only provider/model/units/prompt in a short-lived UTF-8
// file. API key travels over stdin, never in the command line or request file.
func readCADInput(r io.Reader, key string) (AIInput, int, error) {
	raw, e := io.ReadAll(io.LimitReader(r, 16385))
	if e != nil || len(raw) > 16384 || !utf8.Valid(raw) {
		return AIInput{}, 0, errors.New("Invalid UTF-8 CAD request")
	}
	lines := strings.Split(strings.ReplaceAll(strings.TrimPrefix(string(raw), "\ufeff"), "\r\n", "\n"), "\n")
	if len(lines) == 5 && lines[4] == "" {
		lines = lines[:4]
	}
	if len(lines) != 4 {
		return AIInput{}, 0, errors.New("Invalid CAD request format")
	}
	units, e := strconv.Atoi(lines[2])
	if e != nil || units < 0 || units > 24 {
		return AIInput{}, 0, errors.New("Invalid INSUNITS")
	}
	in := AIInput{Provider: lines[0], Model: lines[1], Prompt: lines[3], Key: key}
	return in, units, nil
}
func cadGenerate(ctx context.Context, in AIInput, units int) (M, error) {
	// Explicit local house presets are safe, bounded proposals, not AI-generated design.
	// Never reuse this shortcut across unrelated conversation turns.
	_, cloud := providers[in.Provider]
	if in.Selection != nil && (!in.NativePalette || !cloud) {
		return nil, errors.New("Đọc vùng chọn cần nhà cung cấp AI hoặc Ollama trong Palette")
	}
	if in.Attachment!=nil&&(!in.NativePalette||!cloud||in.Selection!=nil){return nil,errors.New("Tệp đính kèm cần AI trong Palette và không kèm vùng chọn")}
	if in.NativePalette&&in.Selection==nil&&in.Attachment==nil&&(in.Provider=="HNL Offline"||cloud){
        if plan,matched,err:=libraryOffline(in.Prompt,units);matched{return plan,err}
		if complexCeilingPackage(in.Prompt){return M{"message":ceilingPackageNotice},nil}
		if houseProceed(in.Prompt)&&len(in.History)==1&&complexCeilingPackage(in.History[0].User){return M{"message":ceilingPackageNotice},nil}
	}
	if in.Selection == nil && in.Attachment==nil && in.NativePalette && (in.Provider == "HNL Offline" || cloud) {
		if in.Provider == "HNL Offline" { if plan, matched, err := officeStageProposal(in.Prompt, units); matched { return plan, err } }
		if plan, matched, err := officeProposal(in.Prompt, units, len(in.History) == 0 || in.Provider == "HNL Offline"); matched { return plan, err }
		if plan, matched, err := twoFloorProposal(in.Prompt, units, len(in.History) == 0 || in.Provider == "HNL Offline"); matched { return plan, err }
		if plan, matched, err := houseProposal(in.Prompt, units, len(in.History) == 0 || in.Provider == "HNL Offline"); matched {
			return plan, err
		}
		// A single prior self-contained request followed by explicit delegation
		// can use the same preset; do not discard richer multi-turn constraints.
		if len(in.History) == 1 && houseProceed(in.Prompt) {
			if _, err := validatedHistory(in.History, ""); err != nil {
				return nil, err
			}
			if in.Provider != "HNL Offline" || strings.HasPrefix(in.History[0].Assistant, "Kế hoạch đề xuất chưa vẽ:") {
				if plan, matched, err := twoFloorProposal(in.History[0].User, units, true); matched { return plan, err }
				if plan, matched, err := houseProposal(in.History[0].User, units, true); matched {
					return plan, err
				}
			}
		}
	}
	if in.Provider == "HNL Offline" {
		if in.NativePalette {
			if houseProceed(in.Prompt) {
				// Offline only reuses one complete, previously proposed request.
				// Never execute it here or reinterpret an arbitrary conversation.
				history, err := validatedHistory(in.History, "")
				if err != nil {
					return nil, err
				}
				if len(history) == 1 && strings.HasPrefix(history[0].Assistant, "Kế hoạch đề xuất chưa vẽ:") && !houseProceed(history[0].User) {
					return nativeOfflinePlan(history[0].User)
				}
				return M{"message": "Chưa có kế hoạch Offline phù hợp để vẽ tiếp. Nhập lại yêu cầu đầy đủ; HNL chỉ tạo xem trước và không tự ghi DWG."}, nil
			}
			return nativeOfflinePlan(in.Prompt)
		}
		return offlinePlan(in.Prompt)
	}
	if in.Provider == "Demo" {
		return M{"shapes": []any{M{"kind": "rectangle", "start": []any{0.0, 0.0}, "end": []any{6000.0, 8000.0}}, M{"kind": "circle", "center": []any{3000.0, 4000.0}, "radius": 500.0}}}, nil
	}
	p, ok := providers[in.Provider]
	if !ok {
		return nil, errors.New("Unsupported provider")
	}
	in.Key = providerKey(in.Provider, in.Key)
	return aiPlan(ctx, aiHTTP, p, in, units)
}

// Encode a bounded line protocol. No Lisp source, command strings, read/eval,
// or arbitrary DXF codes are accepted from AI. The native CAD UI parses values.
func encodeCADPlan(p M) (string, error) {
	if only(p, "message") && str(p["message"], 4000) {
		return "MESSAGE\n" + p["message"].(string) + "\n", nil
	}
	if !only(p, "layer", "shapes") {
		return "", errors.New("Unexpected plan fields")
	}
	v := M{"drawing": "validation.dwg", "shapes": p["shapes"]}
	if l, ok := p["layer"]; ok {
		v["layer"] = l
	}
	if e := validate("cad_draw", v); e != nil {
		return "", e
	}
	var b strings.Builder
	line := func(s string) { b.WriteString(s); b.WriteByte('\n') }
	n := func(x any) { line(strconv.FormatFloat(x.(float64), 'f', -1, 64)) }
	pt := func(x any) { a := x.([]any); n(a[0]); n(a[1]) }
	line("HNLPLAN1")
	layer, _ := p["layer"].(string)
	line(layer)
	ss := p["shapes"].([]any)
	line(strconv.Itoa(len(ss)))
	for _, x := range ss {
		s := x.(M)
		kind := s["kind"].(string)
		line(kind)
		switch kind {
		case "line", "rectangle":
			pt(s["start"])
			pt(s["end"])
		case "circle":
			pt(s["center"])
			n(s["radius"])
		case "text":
			pt(s["position"])
			n(s["height"])
			line(s["text"].(string))
		case "polyline":
			a := s["points"].([]any)
			line(strconv.Itoa(len(a)))
			if s["closed"].(bool) {
				line("1")
			} else {
				line("0")
			}
			for _, q := range a {
				pt(q)
			}
		}
	}
	return b.String(), nil
}
func cadPlanCLI(args []string, stdin io.Reader) error {
	if len(args) != 1 {
		return errors.New("Expected CAD request path")
	}
	path := args[0]
	root := filepath.Join(installDir(), "sessions")
	// CAD uses its dedicated per-user session directory, not a shared temp folder.
	abs, e := filepath.Abs(path)
	if e != nil {
		return e
	}
	dest, e := filepath.Abs(root)
	if e != nil {
		return e
	}
	if !strings.EqualFold(filepath.Dir(abs), dest) || !strings.HasPrefix(strings.ToLower(filepath.Base(abs)), "hnlx") || !strings.HasSuffix(strings.ToLower(abs), ".req") {
		return errors.New("Invalid session path")
	}
	keyRaw, e := io.ReadAll(io.LimitReader(stdin, 4099))
	if e != nil || len(keyRaw) > 4098 {
		return errors.New("Invalid API key input")
	}
	key := strings.TrimRight(string(keyRaw), "\r\n")
	f, e := os.Open(abs)
	if e != nil {
		return e
	}
	in, units, err := readCADInput(bufio.NewReader(f), key)
	f.Close()
	os.Remove(abs)
	var out string
	if err == nil {
		p, e := cadGenerate(context.Background(), in, units)
		err = e
		if err == nil {
			out, err = encodeCADPlan(p)
		}
	}
	if err != nil {
		msg := strings.NewReplacer("\r", " ", "\n", " ").Replace(err.Error())
		out = "ERROR\n" + msg + "\n"
	}
	file, e := os.OpenFile(abs+".out", os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0600)
	if e != nil {
		return e
	}
	if _, e = fmt.Fprint(file, out); e != nil {
		file.Close()
		return e
	}
	return file.Close()
}
