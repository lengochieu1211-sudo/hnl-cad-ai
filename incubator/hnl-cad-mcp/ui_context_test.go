package main

import (
	"context"
	"encoding/json"
	"errors"
	"net/http/httptest"
	"strings"
	"testing"
)

func mockUIContext() M {
	return M{"drawing": "a.dwg", "insunits": 4.0, "current_layer": "0", "model_entities": 10.0, "dbmod": 1.0, "tilemode": 1.0}
}

func TestUIContextGuard(t *testing.T) {
	for _, tc := range []struct {
		name, field string
		value any
	}{
		{"layer", "current_layer", "VACH"},
		{"count", "model_entities", 11.0},
		{"dirty", "dbmod", 5.0},
		{"layout", "tilemode", 0.0},
		{"units", "insunits", 6.0},
		{"drawing", "drawing", "b.dwg"},
		{"missing", "dbmod", nil},
		{"fraction", "model_entities", 10.5},
		{"wrong type", "insunits", "4"},
		{"negative", "model_entities", -1.0},
		{"overflow", "model_entities", 2147483648.0},
	} {
		for _, phase := range []string{"before preview", "before apply"} {
			t.Run(tc.name+"/"+phase, func(t *testing.T) {
				state:=mockUIContext()
				draws:=0
				s:= &uiSession{call:func(name string, a M)(any,error){
					switch name {
					case "cad_ui_context": return state,nil
					case "cad_draw": draws++; return M{"created":2},nil
					default: return nil,errors.New("unexpected tool")
					}
				},generate:func(context.Context,AIInput,any)(M,error){
					if phase=="before preview" { state[tc.field]=tc.value }
					return decode(planJSON),nil
				}}
				h:=s.handler("127.0.0.1:1","test-token")
				post:=func(path,body string) M {
					req:=httptest.NewRequest("POST","http://127.0.0.1:1"+path,strings.NewReader(body))
					req.Header.Set("Origin","http://127.0.0.1:1")
					req.Header.Set("Content-Type","application/json")
					req.Header.Set("X-HNL-Token","test-token")
					w:=httptest.NewRecorder()
					h.ServeHTTP(w,req)
					var m M
					if err:=json.Unmarshal(w.Body.Bytes(),&m);err!=nil {t.Fatal(err)}
					return m
				}
				plan:=post("/plan",`{}`)
				if phase=="before preview" {
					if plan["ok"]!=false || s.plan!=nil || s.id!="" {t.Fatal("stale preview",plan)}
				} else {
					if plan["ok"]!=true {t.Fatal(plan)}
					id:=plan["result"].(M)["id"].(string)
					state[tc.field]=tc.value
					body:=`{"ID":"`+id+`"}`
					if post("/apply",body)["ok"]!=false {t.Fatal("stale apply")}
					state=mockUIContext()
					if post("/apply",body)["ok"]!=false {t.Fatal("stale plan replay")}
				}
				if draws!=0 {t.Fatal("draw invoked for changed context")}
			})
		}
	}
}

func TestUIContextPrivateBridgeContract(t *testing.T) {
	if validate("cad_ui_context",M{})==nil {t.Fatal("private context exposed")}
	if validate("cad_draw",M{"drawing":"a.dwg","shapes":decode(planJSON)["shapes"],"expected_ui_context":mockUIContext()})==nil {t.Fatal("public MCP accepted private context")}
	for _,tool:=range toolsList(){if tool["name"]=="cad_ui_context"{t.Fatal("private context advertised")}}
	b:=string(bridge)
	i:=strings.Index(b,"'cad_draw' {")
	if i<0{t.Fatal("draw branch missing")}
	draw:=b[i:]
	g:=strings.Index(draw,"CheckUIContext $acad $doc $a.expected_ui_context")
	if g<0 || g>strings.Index(draw,"$doc.StartUndoMark()") || strings.Index(draw,"CheckWrite")>g {t.Fatal("context not checked, or write authorization order changed")}
	if !strings.Contains(b,"'cad_ui_context' { $result=ReadUIContext $acad $doc }"){t.Fatal("private snapshot route missing")}
}
