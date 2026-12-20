package main

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
)

func TestProviderPlanEnvelope(t *testing.T) {
	plan := `{"message":"Đã phân tích"}`
	quoted, _ := json.Marshal(plan)
	q := string(quoted)
	ollama := `{"message":{"content":` + q + `}}`
	compatible := `{"choices":[{"message":{"content":` + q + `}}]}`
	claude := `{"content":[{"type":"thinking","thinking":"internal"},{"type":"text","text":` + q + `}]}`
	gemini := `{"candidates":[{"content":{"parts":[{"text":"internal","thought":true},{"text":` + q + `,"thought":false}]}}]}`
	for _, tc := range []struct {
		name, kind, raw string
		ok              bool
	}{
		{"Ollama", "ollama", ollama, true},
		{"compatible", "compatible", compatible, true},
		{"Claude", "claude", claude, true},
		{"Gemini", "gemini", gemini, true},
		{"duplicate root", "ollama", `{"message":null,"message":{"content":` + q + `}}`, false},
		{"duplicate escaped key", "ollama", `{"message":{"content":null,"cont\u0065nt":` + q + `}}`, false},
		{"duplicate nested", "compatible", `{"choices":[{"message":{"content":null,"content":` + q + `}}]}`, false},
		{"case alias only", "ollama", `{"Message":{"content":` + q + `}}`, false},
		{"case alias ignored", "ollama", `{"message":{"content":` + q + `,"Content":"wrong"}}`, true},
		{"Ollama wrong adapter", "ollama", compatible, false},
		{"compatible wrong adapter", "compatible", ollama, false},
		{"Gemini wrong adapter", "gemini", compatible, false},
		{"Claude wrong adapter", "claude", compatible, false},
		{"Gemini ambiguous thought case", "gemini", `{"candidates":[{"content":{"parts":[{"text":` + q + `,"Thought":true}]}}]}`, false},
		{"Gemini wrong thought type", "gemini", `{"candidates":[{"content":{"parts":[{"text":` + q + `,"thought":"false"}]}}]}`, false},
		{"Claude malformed text", "claude", `{"content":[{"type":"text","text":null}]}`, false},
		{"malformed Unicode metadata", "ollama", `{"message":{"content":` + q + `},"metadata":"\uD800"}`, false},
		{"trailing JSON", "ollama", ollama + " {}", false},
		{"large valid envelope", "ollama", `{"message":{"content":` + q + `},"metadata":"` + strings.Repeat("x", 1<<20) + `"}`, true},
		{"oversized envelope", "ollama", `{"message":{"content":` + q + `},"metadata":"` + strings.Repeat("x", 2<<20) + `"}`, false},
	} {
		t.Run(tc.name, func(t *testing.T) {
			srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				_, _ = w.Write([]byte(tc.raw))
			}))
			defer srv.Close()
			endpoint := srv.URL
			if tc.kind == "gemini" {
				endpoint += "/models/"
			}
			verified := false
			result, err := aiPlan(context.Background(), srv.Client(), provider{endpoint, tc.kind},
				AIInput{Model: "test-model", Key: "synthetic-key", Prompt: "Phân tích", ProviderVerified: &verified}, 4)
			if tc.ok {
				if err != nil || !verified || result["message"] != "Đã phân tích" {
					t.Fatal("valid envelope rejected", err)
				}
			} else if err == nil || result != nil || verified {
				t.Fatal("invalid envelope accepted")
			}
		})
	}
}
