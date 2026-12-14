package main

import (
	"bytes"
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func decode(s string) M {
	var m M
	if err := json.Unmarshal([]byte(s), &m); err != nil {
		panic(err)
	}
	return m
}
func TestGeometry(t *testing.T) {
	for _, tc := range []struct {
		label, s string
		ok       bool
	}{
		{"line", `{"drawing":"a.dwg","shapes":[{"kind":"line","start":[0,0],"end":[2,3]}]}`, true},
		{"circle", `{"drawing":"a.dwg","shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`, true},
		{"rect", `{"drawing":"a.dwg","shapes":[{"kind":"rectangle","start":[0,0],"end":[6,8]}]}`, true},
		{"poly", `{"drawing":"a.dwg","shapes":[{"kind":"polyline","points":[[0,0],[2,3],[3,1]],"closed":true}]}`, true},
		{"text", `{"drawing":"a.dwg","shapes":[{"kind":"text","text":"Phòng 1","position":[0,0],"height":2.5}]}`, true},
		{"empty", `{"drawing":"a.dwg","shapes":[]}`, false},
		{"no doc", `{"shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`, false},
		{"zero radius", `{"drawing":"a.dwg","shapes":[{"kind":"circle","center":[0,0],"radius":0}]}`, false},
		{"zero line", `{"drawing":"a.dwg","shapes":[{"kind":"line","start":[0,0],"end":[0,0]}]}`, false},
		{"flat rect", `{"drawing":"a.dwg","shapes":[{"kind":"rectangle","start":[0,0],"end":[0,8]}]}`, false},
		{"code injection", `{"drawing":"a.dwg","shapes":[{"kind":"lisp","code":"(command)"}]}`, false},
		{"extra key", `{"drawing":"a.dwg","shapes":[{"kind":"circle","center":[0,0],"radius":5,"code":"bad"}]}`, false},
		{"bad point", `{"drawing":"a.dwg","shapes":[{"kind":"circle","center":[0,0,1],"radius":5}]}`, false},
		{"huge coord", `{"drawing":"a.dwg","shapes":[{"kind":"circle","center":[0,1000000001],"radius":5}]}`, false},
		{"bad poly", `{"drawing":"a.dwg","shapes":[{"kind":"polyline","points":[[0,0],[0,0]],"closed":false}]}`, false},
		{"bad type", `{"drawing":"a.dwg","shapes":[{"kind":[]}]}`, false},
	} {
		t.Run(tc.label, func(t *testing.T) {
			if (validate("cad_draw", decode(tc.s)) == nil) != tc.ok {
				t.Fatal("unexpected validation")
			}
		})
	}
}
func TestProtocol(t *testing.T) {
	in := strings.Join([]string{`{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25"}}`, `{"jsonrpc":"2.0","method":"notifications/initialized"}`, `{"jsonrpc":"2.0","id":2,"method":"tools/list"}`, `{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"cad_info","arguments":{}}}`, `{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"cad_draw","arguments":{}}}`, `{"jsonrpc":"2.0","id":5,"method":"unknown"}`, `not json`}, "\n")
	var out bytes.Buffer
	calls := 0
	serve(strings.NewReader(in), &out, func(name string, a M) (any, error) { calls++; return M{"drawing": "mock.dwg"}, nil })
	lines := strings.Split(strings.TrimSpace(out.String()), "\n")
	if len(lines) != 6 || calls != 1 {
		t.Fatal(out.String())
	}
	for _, l := range lines {
		if !json.Valid([]byte(l)) {
			t.Fatal(l)
		}
	}
	if !strings.Contains(lines[0], "2025-11-25") || !strings.Contains(lines[1], "cad_draw") || !strings.Contains(lines[2], "mock.dwg") || !strings.Contains(lines[3], `"isError":true`) || !strings.Contains(lines[4], "-32601") || !strings.Contains(lines[5], "-32700") {
		t.Fatal(out.String())
	}
}
func TestJSONConfig(t *testing.T) {
	p := filepath.Join(t.TempDir(), "settings.json")
	old := []byte(`{"number":1234567890123456789,"mcpServers":{"other":{"command":"other.exe"}}}`)
	os.WriteFile(p, old, 0600)
	if e := jsonConfig(p, `C:\HNL\app.exe`); e != nil {
		t.Fatal(e)
	}
	b, _ := os.ReadFile(p)
	if !strings.Contains(string(b), "1234567890123456789") || !strings.Contains(string(b), "other.exe") {
		t.Fatal(string(b))
	}
	if e := jsonConfig(p, `C:\HNL\app.exe`); e != nil {
		t.Fatal(e)
	}
	if e := jsonConfig(p, "different.exe"); e == nil {
		t.Fatal("conflict not detected")
	}
	files, _ := filepath.Glob(p + ".hnl-backup-*")
	if len(files) != 1 {
		t.Fatal(files)
	}
	backup, _ := os.ReadFile(files[0])
	if !bytes.Equal(old, backup) {
		t.Fatal("backup mismatch")
	}
}
func TestInvalidJSON(t *testing.T) {
	p := filepath.Join(t.TempDir(), "config.json")
	old := []byte(`{"bad":`)
	os.WriteFile(p, old, 0600)
	if jsonConfig(p, "app.exe") == nil {
		t.Fatal("invalid JSON accepted")
	}
	b, _ := os.ReadFile(p)
	if !bytes.Equal(old, b) {
		t.Fatal("changed invalid config")
	}
}
func TestTOML(t *testing.T) {
	p := filepath.Join(t.TempDir(), "config.toml")
	old := []byte("model = \"test\"\n[mcp_servers.other]\ncommand=\"other.exe\"\n")
	os.WriteFile(p, old, 0600)
	if e := tomlConfig(p, `C:\HNL\app.exe`); e != nil {
		t.Fatal(e)
	}
	if e := tomlConfig(p, `C:\HNL\app.exe`); e != nil {
		t.Fatal(e)
	}
	if e := tomlConfig(p, "different.exe"); e == nil {
		t.Fatal("conflict accepted")
	}
	b, _ := os.ReadFile(p)
	if !bytes.HasPrefix(b, old) || strings.Count(string(b), "[mcp_servers.hnl_cad]") != 1 {
		t.Fatal(string(b))
	}
}
