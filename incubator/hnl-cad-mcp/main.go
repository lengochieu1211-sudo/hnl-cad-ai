package main

import (
	"bufio"
	_ "embed"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"math"
	"os"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"
)

const version = "0.4.6-test"

//go:embed assets/HNL-VXT-EXE-Logo.png
var paletteLogo []byte

//go:embed Palette.cs
var paletteSource []byte

//go:embed bridge.ps1
var bridge []byte

//go:embed inventory_bridge.ps1
var inventoryBridge []byte

//go:embed hnl.lsp
var lisp []byte

//go:embed hnl-ai.dcl
var cadDialog []byte

//go:embed PackageContents.xml
var bundle []byte

//go:embed assets/HNL-CAD-MCP.ico
var logo []byte

type M = map[string]any

func schema(t string) M { return M{"type": t} }
func pointSchema() M {
	return M{"type": "array", "items": schema("number"), "minItems": 2, "maxItems": 2}
}
func object(p M, required ...string) M {
	if required == nil {
		required = []string{}
	}
	return M{"type": "object", "properties": p, "required": required, "additionalProperties": false}
}
func shape(kind string, p M, required ...string) M {
	p["kind"] = M{"type": "string", "enum": []string{kind}}
	return object(p, append([]string{"kind"}, required...)...)
}
func toolsList() []M {
	p := pointSchema()
	shapes := []M{
		shape("line", M{"start": p, "end": p}, "start", "end"), shape("circle", M{"center": p, "radius": M{"type": "number", "exclusiveMinimum": 0}}, "center", "radius"), shape("rectangle", M{"start": p, "end": p}, "start", "end"), shape("polyline", M{"points": M{"type": "array", "items": p, "minItems": 2, "maxItems": 500}, "closed": schema("boolean")}, "points", "closed"), shape("text", M{"text": M{"type": "string", "maxLength": 1000}, "position": p, "height": M{"type": "number", "exclusiveMinimum": 0}}, "text", "position", "height")}
	return []M{
		{"name": "cad_info", "description": "Read active DWG identity, units, version, layer and model entity count. Call before drawing.", "inputSchema": object(M{}), "annotations": M{"readOnlyHint": true, "openWorldHint": false}},
		{"name": "cad_layers", "description": "List up to 300 layers of active DWG.", "inputSchema": object(M{}), "annotations": M{"readOnlyHint": true, "openWorldHint": false}},
		{"name": "cad_draw", "description": "Create 1–100 validated shapes in active DWG Model space, WCS 2D, native drawing units. Requires user authorization HNLMCPON in saved target DWG. Use exact drawing identity from cad_info. Ask user to confirm layout and units before editing; no autosave. One undo group. No shell or Lisp execution.", "inputSchema": object(M{"drawing": schema("string"), "layer": schema("string"), "shapes": M{"type": "array", "minItems": 1, "maxItems": 100, "items": M{"oneOf": shapes}}}, "drawing", "shapes"), "annotations": M{"readOnlyHint": false, "destructiveHint": false, "idempotentHint": false, "openWorldHint": false}},
        {"name":"cad_measure_layer","description":"Read exact named layer in active ModelSpace, count entities or sum CAD area/length. Use cad_info for drawing identity, cad_layers for names. No selection, write authorization, or DWG change. Use hatch_only for hatch area; totals are not geometric union, no nested blocks/Xrefs. Limited scan; report partial errors and native units. Use expected_units from cad_info; metric conversion is based on declared INSUNITS, not calibrated physical size.","inputSchema":object(M{"drawing":schema("string"),"layer":schema("string"),"measure":M{"type":"string","enum":[]string{"count","area","length"}},"hatch_only":schema("boolean"),"expected_units":M{"type":"integer","minimum":0,"maximum":24}},"drawing","layer","measure"),"annotations":M{"readOnlyHint":true,"openWorldHint":false}}, entityQueryTool(), modifyPreviewTool(), drawingInventoryTool()}
}
func num(v any) (float64, bool) {
	n, ok := v.(float64)
	return n, ok && !math.IsNaN(n) && !math.IsInf(n, 0) && math.Abs(n) <= 1e9
}
func point(v any) ([2]float64, bool) {
	var p [2]float64
	a, ok := v.([]any)
	if !ok || len(a) != 2 {
		return p, false
	}
	for i := range p {
		n, ok := num(a[i])
		if !ok {
			return p, false
		}
		p[i] = n
	}
	return p, true
}
func str(v any, n int) bool {
	s, ok := v.(string)
	return ok && len(strings.TrimSpace(s)) > 0 && len(s) <= n && !strings.ContainsAny(s, "\x00\r\n")
}
func only(m M, keys ...string) bool {
	for k := range m {
		found := false
		for _, x := range keys {
			if x == k {
				found = true
				break
			}
		}
		if !found {
			return false
		}
	}
	return true
}
func validate(name string, a M) error {
    if name=="cad_query_entities" {return validateEntityQuery(a)}
    if name=="cad_preview_modify" {return validateModifyPreview(a)}
    if name=="cad_drawing_inventory" {return validateDrawingInventory(a)}
    if name=="cad_measure_layer" {return validateLayerMeasure(a)}
	if name == "cad_info" || name == "cad_layers" {
		if len(a) > 0 {
			return errors.New("No arguments expected")
		}
		return nil
	}
	if name != "cad_draw" {
		return errors.New("Unknown tool")
	}
	if !only(a, "drawing", "layer", "shapes") || !str(a["drawing"], 4096) {
		return errors.New("Invalid drawing identity or arguments")
	}
	if l, ok := a["layer"]; ok && !str(l, 255) {
		return errors.New("Invalid layer")
	}
	ss, ok := a["shapes"].([]any)
	if !ok || len(ss) < 1 || len(ss) > 100 {
		return errors.New("Expected 1–100 shapes")
	}
	for i, v := range ss {
		s, ok := v.(map[string]any)
		if !ok {
			return fmt.Errorf("Shape %d not an object", i+1)
		}
		valid := false
		switch s["kind"] {
		case "line", "rectangle":
			p, b := point(s["start"])
			q, c := point(s["end"])
			valid = b && c && p != q && only(s, "kind", "start", "end")
			if s["kind"] == "rectangle" {
				valid = valid && p[0] != q[0] && p[1] != q[1]
			}
		case "circle":
			_, b := point(s["center"])
			r, c := num(s["radius"])
			valid = b && c && r > 0 && only(s, "kind", "center", "radius")
		case "text":
			_, b := point(s["position"])
			h, c := num(s["height"])
			valid = b && c && h > 0 && str(s["text"], 1000) && only(s, "kind", "text", "position", "height")
		case "polyline":
			ps, b := s["points"].([]any)
			closed, c := s["closed"].(bool)
			valid = b && c && len(ps) >= 2 && len(ps) <= 500 && (!closed || len(ps) >= 3) && only(s, "kind", "points", "closed")
			var prev, first [2]float64
			for j, v := range ps {
				p, ok := point(v)
				if !ok || (j > 0 && p == prev) {
					valid = false
				}
				if j == 0 {
					first = p
				}
				prev = p
			}
			if closed && prev == first {
				valid = false
			}
		}
		if !valid {
			return fmt.Errorf("Invalid geometry at shape %d", i+1)
		}
	}
	return nil
}
func installDir() string { return filepath.Join(os.Getenv("LOCALAPPDATA"), "HNL", "CAD MCP Pro") }
func backend(name string, a M) (any, error) {
	if runtime.GOOS != "windows" {
		return nil, errors.New("AutoCAD bridge requires Windows")
	}
	// Execute only embedded script, encoded UTF-16LE. No user text in command line.
	return callWindows(name, a)
}
func toolResult(v any, err error) M {
	if err != nil {
		return M{"content": []M{{"type": "text", "text": err.Error()}}, "isError": true}
	}
	b, _ := json.MarshalIndent(v, "", "  ")
	return M{"content": []M{{"type": "text", "text": string(b)}}, "isError": false}
}
func serve(in io.Reader, out io.Writer, call func(string, M) (any, error)) {
	sc := bufio.NewScanner(in)
	sc.Buffer(make([]byte, 65536), 4<<20)
	enc := json.NewEncoder(out)
	for sc.Scan() {
		var r M
		if err := json.Unmarshal(sc.Bytes(), &r); err != nil {
			_ = enc.Encode(M{"jsonrpc": "2.0", "id": nil, "error": M{"code": -32700, "message": "Parse error"}})
			continue
		}
		id, has := r["id"]
		if !has {
			continue
		}
		resp := M{"jsonrpc": "2.0", "id": id}
		p, _ := r["params"].(map[string]any)
		var result any
		var e any
		switch r["method"] {
		case "initialize":
			ver, _ := p["protocolVersion"].(string)
			switch ver {
			case "2024-11-05", "2025-03-26", "2025-06-18", "2025-11-25":
			default:
				ver = "2025-11-25"
			}
			result = M{"protocolVersion": ver, "capabilities": M{"tools": M{"listChanged": false}}, "serverInfo": M{"name": "hnl-cad-mcp", "version": version}, "instructions": "Use cad_info first; confirm geometry and drawing units with user. Only authorized saved ModelSpace DWG may be edited."}
		case "ping":
			result = M{}
		case "tools/list":
			result = M{"tools": toolsList()}
		case "tools/call":
			name, _ := p["name"].(string)
			a, ok := p["arguments"].(map[string]any)
			if !ok {
				a = M{}
				if p["arguments"] != nil {
					result = toolResult(nil, errors.New("Arguments must be object"))
					break
				}
			}
			if err := validate(name, a); err != nil {
				result = toolResult(nil, err)
			} else {
				v, err := call(name, a)
				result = toolResult(v, err)
			}
		default:
			e = M{"code": -32601, "message": "Method not found"}
		}
		if e != nil {
			resp["error"] = e
		} else {
			resp["result"] = result
		}
		if enc.Encode(resp) != nil {
			return
		}
	}
}
func coreMain() {
	if len(os.Args) > 1 {
		switch os.Args[1] {
		case "--palette":
			if err := paletteCLI(os.Stdin, os.Stdout); err != nil {
				os.Exit(1)
			}
			return
		case "--cad-plan":
			if err := cadPlanCLI(os.Args[2:], os.Stdin); err != nil {
				fmt.Fprintln(os.Stderr, "CAD planner failed")
				os.Exit(1)
			}
			return
		case "--ai":
			consoleUTF8()
			if err := runUI(); err != nil {
				fmt.Fprintln(os.Stderr, err)
			}
			return
		case "--mcp":
			serve(os.Stdin, os.Stdout, backend)
			return
		case "--desktop-mcp":
			if len(os.Args)!=2 {os.Exit(1)}
			if err:=forwardDesktopMCP();err!=nil{fmt.Fprintln(os.Stderr,err);os.Exit(1)}
			return
		case "--desktop-status":
			if len(os.Args)!=2 {os.Exit(1)}
			consoleUTF8()
			fmt.Println(desktopStatus())
			return
		case "--setup-voice":
            if runtime.GOOS != "windows" || len(os.Args)!=2 {os.Exit(1)}
            exe,e:=os.Executable();if e!=nil||!strings.EqualFold(exe,filepath.Join(installDir(),"HNL-CAD-MCP.exe")){os.Exit(1)}
            consoleUTF8();if e=setupVoiceCLI(installDir());e!=nil{fmt.Fprintln(os.Stderr,e);os.Exit(1)};return
        case "--setup-preflight", "--setup-uninstall-check":
			os.Exit(setupPreflight(os.Args[1] == "--setup-preflight"))
		case "--version":
			fmt.Println(version)
			return
		case "--configure-mcp":
			if runtime.GOOS != "windows" || len(os.Args) != 3 {
				os.Exit(1)
			}
			mask, e := strconv.Atoi(os.Args[2])
			if e != nil {
				os.Exit(1)
			}
			if e = checkInstallProcesses(); e != nil {
				fmt.Fprintln(os.Stderr, e)
				os.Exit(1)
			}
			home, e := os.UserHomeDir()
			if e != nil {
				os.Exit(1)
			}
			codex := os.Getenv("CODEX_HOME")
			if codex == "" {
				codex = filepath.Join(home, ".codex")
			}
			exe, e := os.Executable()
			if e != nil || !strings.EqualFold(exe, filepath.Join(installDir(), "HNL-CAD-MCP.exe")) {
				os.Exit(1)
			}
			if e = configureMCPClients(mask, os.Stdout, os.Getenv("APPDATA"), home, codex, exe); e != nil {
				fmt.Fprintln(os.Stderr, e)
				var opt optionalConfigError
				if errors.As(e, &opt) {
					os.Exit(2)
				}
				os.Exit(1)
			}
			return
		case "--install-selected":
			consoleUTF8()
			if len(os.Args) != 3 {
				os.Exit(1)
			}
			mask, e := strconv.Atoi(os.Args[2])
			if e != nil {
				os.Exit(1)
			}
			if e = installSelected(mask); e != nil {
				fmt.Fprintln(os.Stderr, e)
				var opt optionalConfigError
				if errors.As(e, &opt) {
					os.Exit(2)
				}
				os.Exit(1)
			}
			return
		case "--install":
			if err := install(); err != nil {
				fmt.Fprintln(os.Stderr, err)
				os.Exit(1)
			}
			return
		case "--diagnose":
			v, e := backend("cad_info", M{})
			b, _ := json.MarshalIndent(toolResult(v, e), "", "  ")
			fmt.Println(string(b))
			if e != nil {
				os.Exit(1)
			}
			return
		}
	}
	if runtime.GOOS != "windows" {
		fmt.Println("Windows installer; use --mcp for protocol testing.")
		return
	}
	consoleUTF8()
	if exe, e := os.Executable(); e == nil && strings.EqualFold(exe, filepath.Join(installDir(), "HNL-CAD-MCP.exe")) {
		if e = runUI(); e != nil {
			fmt.Println(e)
		}
		return
	}
	fmt.Println("HNL TOOL - CAD MCP PRO | TEST 0.4.6\n\nCài đặt theo tài khoản Windows hiện tại, không cần Admin.\nBản cài dự phòng: chỉ cài plugin CAD và MCP/AI core.\nKhông sửa bản vẽ hoặc thiết lập bảo mật CAD khi cài.\n\nĐóng AutoCAD và các AI client trước khi cài.\nNhập Y để cài, N để thoát:")
	s, _ := bufio.NewReader(os.Stdin).ReadString('\n')
	if strings.EqualFold(strings.TrimSpace(s), "y") {
		e := installSelected(0)
		var optional optionalConfigError
		if e != nil && !errors.As(e, &optional) {
			fmt.Println("Lỗi:", e)
		} else {
			if e != nil {
				fmt.Println("Cảnh báo cấu hình MCP:", e)
			}
			fmt.Println("\nHoàn tất. Mở lại AutoCAD, gõ HNLCADAI để dùng AI ngay trong CAD.")

		}
	}
	fmt.Println("Nhấn Enter để đóng.")
	bufio.NewReader(os.Stdin).ReadString('\n')
}
