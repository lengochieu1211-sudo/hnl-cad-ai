package main

import (
	"context"
	"encoding/base64"
	"io"
	"net/http"
	"strings"
	"testing"
)

type outboundCredentialTransport func(*http.Request) (*http.Response, error)

func (f outboundCredentialTransport) RoundTrip(r *http.Request) (*http.Response, error) {
	return f(r)
}

func TestAIOutboundCredentialGuard(t *testing.T) {
	const key = "fixture-outbound-secret-314159"
	txt := func(s string) *RequestAttachment {
		return &RequestAttachment{Mime: "text/plain", Data: base64.StdEncoding.EncodeToString([]byte(s))}
	}
	for _, tc := range []struct {
		name, kind, providerName, key, prompt string
		native bool
		attachment *RequestAttachment
		selection []SelectionEntity
		reject bool
	}{
		{"OpenAI prompt", "compatible", "OpenAI", key, "Vẽ " + key, false, nil, nil, true},
		{"Claude prompt", "claude", "Claude", key, "Vẽ " + key, true, nil, nil, true},
		{"Gemini prompt quoted key", "gemini", "Gemini", "  \""+key+"\"  ", "Vẽ " + key, true, nil, nil, true},
		{"Ollama prompt with supplied key", "ollama", "Ollama", key, "Vẽ " + key, true, nil, nil, true},
		{"OpenAI TXT", "compatible", "OpenAI", key, "Vẽ theo tài liệu", true, txt("Dữ liệu: "+key), nil, true},
		{"Gemini TXT", "gemini", "Gemini", key, "Vẽ theo tài liệu", true, txt("Dữ liệu: "+key), nil, true},
		{"selection after expansion", "compatible", "OpenAI", "ABCDEF12", "Phân tích vùng chọn", true, nil, []SelectionEntity{{"line","ABCDEF12",[]float64{0,0,0,10,10,0}}}, true},
		{"ordinary OpenAI prompt", "compatible", "OpenAI", key, "Vẽ hình mẫu", false, nil, nil, false},
		{"ordinary Claude prompt", "claude", "Claude", key, "Vẽ hình mẫu", true, nil, nil, false},
		{"ordinary Gemini TXT", "gemini", "Gemini", key, "Vẽ theo tài liệu", true, txt("Hình tròn bán kính 5"), nil, false},
		{"ordinary keyless Ollama", "ollama", "Ollama", "", "Vẽ hình mẫu", true, nil, nil, false},
	} {
		t.Run(tc.name, func(t *testing.T) {
			calls := 0
			secret := normalizeKey(tc.key)
			client := &http.Client{Transport: outboundCredentialTransport(func(req *http.Request) (*http.Response, error) {
				calls++
				raw, err := io.ReadAll(req.Body)
				if err != nil { t.Fatal(err) }
				if secret != "" && strings.Contains(string(raw), secret) { t.Error("fixture credential present in request body") }
				switch tc.kind {
				case "compatible":
					if req.Header.Get("Authorization") != "Bearer "+secret { t.Error("missing auth header") }
				case "claude":
					if req.Header.Get("x-api-key") != secret { t.Error("missing auth header") }
				case "gemini":
					if req.Header.Get("x-goog-api-key") != secret { t.Error("missing auth header") }
				case "ollama":
					if req.Header.Get("Authorization") != "" { t.Error("unexpected auth header") }
				}
				const plan = `{\"shapes\":[{\"kind\":\"circle\",\"center\":[0,0],\"radius\":5}]}`
				reply := ""
				switch tc.kind {
				case "compatible": reply = `{"choices":[{"message":{"content":"`+plan+`"}}]}`
				case "claude": reply = `{"content":[{"type":"text","text":"`+plan+`"}]}`
				case "gemini": reply = `{"candidates":[{"content":{"parts":[{"text":"`+plan+`"}]}}]}`
				case "ollama": reply = `{"message":{"content":"`+plan+`"}}`
				}
				return &http.Response{StatusCode: http.StatusOK, Body: io.NopCloser(strings.NewReader(reply)), Header: make(http.Header)}, nil
			})}
			verified := false
			result, err := aiPlan(context.Background(), client, provider{"https://fixture.invalid/models/",tc.kind}, AIInput{
				Provider: tc.providerName, Model: "fixture-model", Key: tc.key, Prompt: tc.prompt,
				NativePalette: tc.native, Attachment: tc.attachment, Selection: tc.selection,
				ProviderVerified: &verified,
			}, 4)
			if tc.reject {
				if calls != 0 || err == nil || result != nil || verified { t.Fatal("credential-containing request was not blocked before transport") }
				if strings.Contains(err.Error(), secret) || !strings.Contains(err.Error(), "Chưa gửi yêu cầu tới AI") { t.Fatal("unsafe or incorrect diagnostic") }
			} else if calls != 1 || err != nil || !verified || result["shapes"] == nil {
				t.Fatal("ordinary request failed", err)
			}
		})
	}
}
