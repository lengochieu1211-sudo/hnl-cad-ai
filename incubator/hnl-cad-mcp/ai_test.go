package main

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"
)

const planJSON = `{"shapes":[{"kind":"rectangle","start":[0,0],"end":[6000,8000]},{"kind":"circle","center":[3000,4000],"radius":500}]}`

func TestProviderAdapters(t *testing.T) {
	for _, kind := range []string{"ollama", "compatible", "claude"} {
		t.Run(kind, func(t *testing.T) {
			srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				if r.Method != "POST" {
					t.Error("method")
				}
				var body M
				if json.NewDecoder(r.Body).Decode(&body) != nil || body["model"] != "test-model" {
					t.Error("body")
				}
				var reply M
				switch kind {
				case "ollama":
					if r.Header.Get("Authorization") != "" || body["format"] != "json" {
						t.Error("local headers")
					}
					reply = M{"message": M{"content": planJSON}}
				case "compatible":
					if r.Header.Get("Authorization") != "Bearer test-key" {
						t.Error("auth")
					}
					reply = M{"choices": []M{{"message": M{"content": planJSON}}}}
				case "claude":
					if r.Header.Get("x-api-key") != "test-key" || body["system"] == nil {
						t.Error("auth/system")
					}
					reply = M{"content": []M{{"type": "text", "text": planJSON}}}
				}
				json.NewEncoder(w).Encode(reply)
			}))
			defer srv.Close()
			p, e := aiPlan(context.Background(), srv.Client(), provider{srv.URL, kind}, AIInput{Model: "test-model", Key: "test-key", Prompt: "Vẽ phòng 6000 x 8000"}, 4)
			if e != nil || len(p["shapes"].([]any)) != 2 {
				t.Fatalf("%v %v", p, e)
			}
		})
	}
}
func TestRejectAIOutput(t *testing.T) {
	for _, raw := range []string{`{"shapes":[{"kind":"lisp","code":"(command)"}]}`, `{"drawing":"another.dwg","shapes":[]}`, `{"shapes":[{"kind":"circle","center":[0,0],"radius":0}]}`, `not json`, `{"shapes":null}`, `{"message":"x","shapes":[]}`} {
		t.Run(raw, func(t *testing.T) {
			srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				json.NewEncoder(w).Encode(M{"message": M{"content": raw}})
			}))
			defer srv.Close()
			_, e := aiPlan(context.Background(), srv.Client(), provider{srv.URL, "ollama"}, AIInput{Model: "test", Prompt: "vẽ"}, 4)
			if e == nil {
				t.Fatal("invalid AI accepted")
			}
		})
	}
}
func TestUIFlow(t *testing.T) {
	drawing := "a.dwg"
	units := 4.0
	draws := 0
	s := &uiSession{call: func(name string, a M) (any, error) {
		if name == "cad_ui_context" {
			return M{"drawing": drawing, "insunits": units, "current_layer": "0", "model_entities": 0.0, "dbmod": 0.0, "tilemode": 1.0}, nil
		}
		draws++
		snapshot, ok := a["expected_ui_context"].(uiCADContext)
		if a["drawing"] != drawing || a["expected_units"] != units || !ok || snapshot.Drawing != drawing || snapshot.Units != units || snapshot.Layer != "0" {
			t.Error("unexpected target")
		}
		return M{"created": 2}, nil
	}, generate: func(context.Context, AIInput, any) (M, error) { return decode(planJSON), nil }}
	h := s.handler("127.0.0.1:12345", "secret")
	req := func(path, body, origin, key string) (int, M) {
		r := httptest.NewRequest("POST", "http://127.0.0.1:12345"+path, strings.NewReader(body))
		r.Header.Set("Content-Type", "application/json")
		r.Header.Set("Origin", origin)
		r.Header.Set("X-HNL-Token", key)
		w := httptest.NewRecorder()
		h.ServeHTTP(w, r)
		var m M
		json.Unmarshal(w.Body.Bytes(), &m)
		return w.Code, m
	}
	post := func(path, body string) M { _, m := req(path, body, "http://127.0.0.1:12345", "secret"); return m }
	plan := func() string {
		m := post("/plan", `{"Provider":"Ollama"}`)
		if m["ok"] != true {
			t.Fatal(m)
		}
		return m["result"].(map[string]any)["id"].(string)
	}
	apply := func(id string) M { return post("/apply", `{"ID":"`+id+`"}`) }
	if c, _ := req("/plan", "{}", "https://evil.test", "secret"); c != 403 {
		t.Fatal("origin bypass")
	}
	if c, _ := req("/plan", "{}", "http://127.0.0.1:12345", "bad"); c != 403 {
		t.Fatal("token bypass")
	}
	id := plan()
	if draws != 0 {
		t.Fatal("preview drew")
	}
	if apply(id)["ok"] != true || draws != 1 {
		t.Fatal("apply failed")
	}
	if apply(id)["ok"] != false || draws != 1 {
		t.Fatal("replay")
	}
	id = plan()
	drawing = "b.dwg"
	if apply(id)["ok"] != false || draws != 1 {
		t.Fatal("DWG changed")
	}
	id = plan()
	units = 6
	if apply(id)["ok"] != false || draws != 1 {
		t.Fatal("units changed")
	}
}

func TestGeminiHTTP400RetryPolicy(t *testing.T) {
	for _, tc := range []struct {
		name, body, category string
		retry                bool
	}{
		{"key", `{"error":{"status":"INVALID_ARGUMENT","message":"secret-key-fixture","details":[{"reason":"API_KEY_INVALID"}]}}`, "API_KEY_INVALID", false},
		{"unknown", `{"error":{"status":"INVALID_ARGUMENT","message":"secret-key-fixture"}}`, "INVALID_ARGUMENT", false},
		{"mime", `{"error":{"status":"INVALID_ARGUMENT","message":"responseMimeType application/json is not supported"}}`, "", true},
	} {
		t.Run(tc.name, func(t *testing.T) {
			calls := 0
			srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				calls++
				var body M
				if err := json.NewDecoder(r.Body).Decode(&body); err != nil {
					t.Error(err)
				}
				if r.Header.Get("x-goog-api-key") != "test-key" || body["systemInstruction"] == nil {
					t.Error("request contract")
				}
				if calls == 1 {
					if body["generationConfig"] == nil {
						t.Error("missing initial JSON mode")
					}
					w.WriteHeader(400)
					w.Write([]byte(tc.body))
					return
				}
				if body["generationConfig"] != nil {
					t.Error("fallback still sets JSON mode")
				}
				json.NewEncoder(w).Encode(M{"candidates": []M{{"content": M{"parts": []M{{"text": planJSON}}}}}})
			}))
			defer srv.Close()
			p, e := aiPlan(context.Background(), srv.Client(), provider{srv.URL + "/models/", "gemini"}, AIInput{Model: "gemini-test", Key: ` "test-key" `, Prompt: "Vẽ phòng"}, 4)
			if tc.retry {
				if e != nil || calls != 2 || len(p["shapes"].([]any)) != 2 {
					t.Fatalf("%v %v %d", p, e, calls)
				}
			} else if e == nil || calls != 1 || !strings.Contains(e.Error(), tc.category) || strings.Contains(e.Error(), "secret-key-fixture") {
				t.Fatalf("diagnostic %v, calls %d", e, calls)
			}
		})
	}
}
func TestGeminiFallbackRejectsUnsafePlan(t *testing.T) {
	calls := 0
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		calls++
		if calls == 1 {
			w.WriteHeader(400)
			w.Write([]byte(`{"error":{"message":"responseMimeType is unsupported"}}`))
			return
		}
		json.NewEncoder(w).Encode(M{"candidates": []M{{"content": M{"parts": []M{{"text": `{"shapes":[{"kind":"lisp","code":"bad"}]}`}}}}}})
	}))
	defer srv.Close()
	if _, e := aiPlan(context.Background(), srv.Client(), provider{srv.URL + "/models/", "gemini"}, AIInput{Model: "gemini-test", Key: "test", Prompt: "Vẽ"}, 4); e == nil || calls != 2 {
		t.Fatalf("%v %d", e, calls)
	}
}

func TestPlannerSchemaExcludesDrawingIdentity(t *testing.T) {
	p := plannerPrompt(4)
	if strings.Contains(p, `"drawing"`) || !strings.Contains(p, `"shapes"`) || !strings.Contains(p, `"message"`) {
		t.Fatal("wrong planner schema")
	}
}
func TestNormalizeAIPlanMetadata(t *testing.T) {
	for _, tc := range []struct {
		raw     string
		ok      bool
		message bool
	}{
		{`{"shapes":[{"kind":"circle","center":[0,0],"radius":5}],"explanation":"Hình tròn","summary":"Một hình"}`, true, false},
		{`{"explanation":"Cần kích thước\nChọn tầng trước"}`, true, true},
		{`{"message":"Bước 1\nBước 2"}`, true, true},
		{`{"shapes":[{"kind":"circle","center":[0,0],"radius":5}],"commands":"bad"}`, false, false},
		{`{"drawing":"other.dwg","shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`, false, false},
		{`{"shapes":[{"kind":"circle","center":[0,0],"radius":0}],"summary":"ok"}`, false, false},
		{`{"shapes":[{"kind":"circle","center":[0,0],"radius":5}],"explanation":{"code":"x"}}`, false, false},
		{`{"shapes":[{"kind":"circle","center":[0,0],"radius":5}],"message":"Need dimensions"}`, false, false},
		{`{"private-key-fixture":"bad"}`, false, false},
	} {
		t.Run(tc.raw, func(t *testing.T) {
			var p M
			if e := json.Unmarshal([]byte(tc.raw), &p); e != nil {
				t.Fatal(e)
			}
			result, e := normalizeAIPlan(p, "test-key")
			if (e == nil) != tc.ok {
				t.Fatalf("%v %v", result, e)
			}
			if e != nil && strings.Contains(e.Error(), "private-key-fixture") {
				t.Fatal("leak")
			}
			if tc.ok {
				if tc.message && !str(result["message"], 4000) {
					t.Fatal(result)
				}
				if !tc.message && !only(result, "shapes", "layer") {
					t.Fatal(result)
				}
			}
		})
	}
}

func TestAIRequestDeadline(t *testing.T) {
 s:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){select{case <-r.Context().Done():case <-time.After(200*time.Millisecond):}}))
 defer s.Close()
 ctx,cancel:=context.WithTimeout(context.Background(),20*time.Millisecond);defer cancel()
 _,e:=aiPlan(ctx,s.Client(),provider{s.URL,"ollama"},AIInput{Model:"test",Prompt:"Vẽ",NativePalette:true},4)
 if e==nil||!strings.Contains(e.Error(),"quá thời gian"){t.Fatal(e)}
}
