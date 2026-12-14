package main

import (
	"bytes"
	"context"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestCADPlanUTF8AndKey(t *testing.T) {
	in, u, e := readCADInput(strings.NewReader("\ufeffGemini\r\nmodel\r\n4\r\nVẽ hình chữ nhật\r\n"), "secret-key")
	if e != nil || u != 4 || in.Prompt != "Vẽ hình chữ nhật" || in.Key != "secret-key" {
		t.Fatalf("parse failed %v", e)
	}
	for _, raw := range []string{"Ollama\nmodel\n999\nprompt\n", "Ollama\nmodel\n4\nextra\nline\n", string([]byte{0xff})} {
		if _, _, e = readCADInput(strings.NewReader(raw), ""); e == nil {
			t.Fatal("accepted bad input")
		}
	}
}
func TestCADPlanDemoAndProtocol(t *testing.T) {
	p, e := cadGenerate(context.Background(), AIInput{Provider: "Demo"}, 4)
	if e != nil {
		t.Fatal(e)
	}
	v, e := encodeCADPlan(p)
	want := "HNLPLAN1\n\n2\nrectangle\n0\n0\n6000\n8000\ncircle\n3000\n4000\n500\n"
	if e != nil || v != want {
		t.Fatalf("got %q %v", v, e)
	}
	p["execute"] = "(command ...)"
	if _, e = encodeCADPlan(p); e == nil {
		t.Fatal("accepted extra field")
	}
}
func TestCADPlanTextNeverCode(t *testing.T) {
	p := M{"layer": "0", "shapes": []any{M{"kind": "text", "position": []any{1.0, 2.0}, "height": 3.0, "text": "Tiếng Việt (command \"ERASE\")"}, M{"kind": "polyline", "points": []any{[]any{1.0, 2.0}, []any{2.0, 3.0}}, "closed": false}}}
	v, e := encodeCADPlan(p)
	if e != nil || !strings.Contains(v, "text\n1\n2\n3\nTiếng Việt (command \"ERASE\")\npolyline\n2\n0\n1\n2\n2\n3\n") {
		t.Fatalf("bad protocol: %q %v", v, e)
	}
	p["shapes"].([]any)[0].(M)["text"] = "bad\nrecord"
	if _, e = encodeCADPlan(p); e == nil {
		t.Fatal("accepted multiline text")
	}
}
func TestCADPlanCLIFileLifecycle(t *testing.T) {
	t.Setenv("LOCALAPPDATA", t.TempDir())
	dir := filepath.Join(installDir(), "sessions")
	if e := os.MkdirAll(dir, 0700); e != nil {
		t.Fatal(e)
	}
	path := filepath.Join(dir, "HNLX001.REQ")
	if e := os.WriteFile(path, []byte("Demo\noffline-test\n4\n\n"), 0600); e != nil {
		t.Fatal(e)
	}
	if e := cadPlanCLI([]string{path}, bytes.NewBufferString("\r\n")); e != nil {
		t.Fatal(e)
	}
	if _, e := os.Stat(path); !os.IsNotExist(e) {
		t.Fatal("request retained")
	}
	b, e := os.ReadFile(path + ".out")
	if e != nil || !strings.HasPrefix(string(b), "HNLPLAN1\n") {
		t.Fatalf("bad response %q %v", b, e)
	}
	if e = cadPlanCLI([]string{filepath.Join(t.TempDir(), "HNLX001.REQ")}, strings.NewReader("")); e == nil {
		t.Fatal("accepted non-session path")
	}
}
func TestCADDialogEmbedded(t *testing.T) {
	for _, s := range []string{"hnl_ai : dialog", "hnl_preview : dialog", "password_char", "Tao ke hoach / Demo", "Xac nhan ve"} {
		if !bytes.Contains(cadDialog, []byte(s)) {
			t.Fatal("missing " + s)
		}
	}
	if !bytes.Contains(lisp, []byte("(defun c:HNLAI")) {
		t.Fatal("missing native command")
	}
}
