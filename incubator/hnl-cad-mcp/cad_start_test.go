package main

import (
	"encoding/xml"
	"strings"
	"testing"
)

func TestCADCommandOpensBeforeDrawingGate(t *testing.T) {
	s := string(lisp)
	run := s[strings.Index(s, "(defun hnlai:run"):]
	input := strings.Index(run, "(setq in (hnlai:input id))")
	gate := strings.Index(run, "(hnlai:context-check)")
	if input < 0 || gate <= input || strings.Contains(run, "Save a test DWG first") || strings.Contains(run, "DWGTITLED") {
		t.Fatal("opening dialog must not require saved DWG or drawing context")
	}
	demo := strings.Index(run, "(setq plan (hnlai:demo))")
	worker := strings.Index(run, "(hnlai:worker req in)")
	if demo < 0 || worker <= demo {
		t.Fatal("native demo must precede worker branch")
	}
	for _, cmd := range []string{"(defun c:HNLAILEGACY () (hnlai:run))"} {
		if !strings.Contains(run, cmd) {
			t.Fatal("missing command", cmd)
		}
	}
}
func TestCADBundleStartupContract(t *testing.T) {
	var p struct {
		Version string `xml:"AppVersion,attr"`
		Entry   struct {
			Module  string `xml:"ModuleName,attr"`
			Startup string `xml:"LoadOnAutoCADStartup,attr"`
			PerDoc  string `xml:"PerDocument,attr"`
		} `xml:"Components>ComponentEntry"`
	}
	if e := xml.Unmarshal(bundle, &p); e != nil {
		t.Fatal(e)
	}
	if p.Version != "0.4.6" || p.Entry.Module != "./Contents/hnl.lsp" || p.Entry.Startup != "True" || p.Entry.PerDoc != "True" {
		t.Fatalf("bad bundle: %+v", p)
	}
	for _, k := range []string{"hnl_ai : dialog", "hnl_preview : dialog", "key = \"provider\"", "key = \"accept\""} {
		if !strings.Contains(string(cadDialog), k) {
			t.Fatal("missing dialog contract", k)
		}
	}
}
