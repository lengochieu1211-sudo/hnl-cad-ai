package main

import (
	"os"
	"strings"
	"testing"
)

// Source parity for independently pinned model assets. Never download or run
// the Voice executable for this test; Windows fixture exercises the helpers.
func TestVoiceRuntimeModelPinParity(t *testing.T) {
	raw, err := os.ReadFile("LocalVoice.cs")
	if err != nil { t.Fatal(err) }
	src := string(raw)
	for _, a := range voiceAssets[2:] {
		t.Run(a.name, func(t *testing.T) {
			if !strings.Contains(src, "\""+a.sha+"\"") { t.Fatal("runtime model pin differs from provisioning") }
		})
	}
	if !strings.Contains(src, "VerifyPinnedVoiceFiles(root,files);") ||
		!strings.Contains(src, "BoundedHash(path,VoiceFileLimit,cancel)") ||
		!strings.Contains(src, "ReadVoiceManifest(manifest,cancel)") {
		t.Fatal("runtime verification contract missing")
	}
}
