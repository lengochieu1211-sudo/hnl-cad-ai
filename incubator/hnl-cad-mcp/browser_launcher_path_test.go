package main

import (
	"os"
	"strings"
	"testing"
)

func TestBrowserLauncherSystemPathReview(t *testing.T) {
	ui, err := os.ReadFile("ui.go")
	if err != nil { t.Fatal(err) }
	windows, err := os.ReadFile("bridge_windows.go")
	if err != nil { t.Fatal(err) }
	s := string(windows)
	start := strings.Index(s,"func openLocalBrowser(")
	end := strings.Index(s,"func consoleUTF8()")
	if start<0 || end<=start { t.Fatal("missing Windows browser helper") }
	b := s[start:end]
	for _,want:= range []string{
		"GetSystemDirectoryW",
		"!filepath.IsAbs(dir)",
		`exec.Command(filepath.Join(dir, "rundll32.exe"),`,
		`filepath.Join(dir, "url.dll")+",FileProtocolHandler", url)`,
		"cmd.Start()",
	} {
		if !strings.Contains(b,want) {t.Fatalf("browser launch contract missing: %s",want)}
	}
	if strings.Contains(b,"os.Getenv") || strings.Contains(string(ui),`exec.Command("rundll32.exe"`) {
		t.Fatal("browser launch must not use PATH or environment override")
	}
	if !strings.Contains(string(ui),"openLocalBrowser(url)") {
		t.Fatal("loopback UI no longer calls the controlled helper")
	}
}
