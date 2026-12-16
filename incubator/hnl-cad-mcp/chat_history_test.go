package main

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
)

func TestChatHistoryAdapters(t *testing.T) {
	for _, kind := range []string{"gemini", "compatible", "claude", "ollama"} {
		t.Run(kind, func(t *testing.T) {
			srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				var body M
				if e := json.NewDecoder(r.Body).Decode(&body); e != nil {
					t.Error(e)
					return
				}
				field := "messages"
				offset := 0
				if kind == "gemini" {
					field = "contents"
				} else if kind != "claude" {
					offset = 1
				}
				msgs, ok := body[field].([]any)
				if !ok || len(msgs) != 3+offset {
					t.Errorf("history missing: %v", body[field])
					return
				}
				a := msgs[offset].(map[string]any)
				b := msgs[offset+1].(map[string]any)
				c := msgs[offset+2].(map[string]any)
				if a["role"] != "user" || c["role"] != "user" {
					t.Error("user roles")
				}
				want := "assistant"
				if kind == "gemini" {
					want = "model"
				}
				if b["role"] != want {
					t.Error("assistant role")
				}
				raw, _ := json.Marshal(msgs[offset:])
				if !strings.Contains(string(raw), "Vẽ nhà") || !strings.Contains(string(raw), "Kích thước?") || !strings.Contains(string(raw), "5 x 20") || strings.Contains(string(raw), "test-secret") {
					t.Error("missing context or secret leak")
				}
				response := M{"message": M{"content": planJSON}}
				if kind == "gemini" {
					response = M{"candidates": []M{{"content": M{"parts": []M{{"text": planJSON}}}}}}
				} else if kind == "compatible" {
					response = M{"choices": []M{{"message": M{"content": planJSON}}}}
				} else if kind == "claude" {
					response = M{"content": []M{{"type": "text", "text": planJSON}}}
				}
				json.NewEncoder(w).Encode(response)
			}))
			defer srv.Close()
			_, e := aiPlan(context.Background(), srv.Client(), provider{srv.URL + "/", kind}, AIInput{Model: "test-model", Key: "test-secret", Prompt: "5 x 20", NativePalette: true, History: []ChatTurn{{"Vẽ nhà test-secret", "Kích thước?"}}}, 4)
			if e != nil {
				t.Fatal(e)
			}
		})
	}
}
func TestHistoryBounds(t *testing.T) {
	for _, h := range [][]ChatTurn{make([]ChatTurn, 6), {{"x", ""}}, {{"x", strings.Repeat("a", 12000)}}, {{"x\x00", "q"}}} {
		if _, e := validatedHistory(h, ""); e == nil {
			t.Fatal("invalid history accepted")
		}
	}
}
func TestChatMemoryContract(t *testing.T) {
	s := string(paletteSource)
	for _, want := range []string{`input["History"]=conversation.Snapshot()`, `conversation.Add(requestText,message)`, `conversation.Clear();InvalidatePlan();status.Clear()`, `conversationDoc,target`, `conversationModel!=model.Text.Trim()`, `queued=pending;pending=null;conversation.Clear()`} {
		if !strings.Contains(s, want) {
			t.Fatal(want)
		}
	}
}

func TestHistoryRawAndRedactedBoundsR97(t *testing.T) {
 key:=strings.Repeat("k",100)
 if _,e:=validatedHistory([]ChatTurn{{strings.Repeat(key,60),strings.Repeat(key,61)}},key);e==nil{t.Fatal("raw budget bypass by redaction")}
 if _,e:=validatedHistory([]ChatTurn{{strings.Repeat("k",1200),"answer"}},"k");e==nil{t.Fatal("redacted expansion exceeds budget")}
 h:=[]ChatTurn{{"Vẽ nhà "+key,"Đề xuất"}}
 out,e:=validatedHistory(h,key)
 if e!=nil||len(out)!=1||strings.Contains(out[0].User,key)||!strings.Contains(out[0].User,"[ẩn key]")||!strings.Contains(h[0].User,key){t.Fatal("redaction or input isolation")}
 if _,e:=validatedHistory([]ChatTurn{{strings.Repeat("a",11999),"b"}},"");e!=nil{t.Fatal("exact budget rejected",e)}
}
