package main
import("testing";"bytes";"strings";"encoding/json")
func TestEntityQueryR50(t *testing.T){
 for _,tc:=range []struct{s string;ok bool}{
 {`{"drawing":"a.dwg","layer":"TRẦN","kind":"AcDbHatch","limit":50,"offset":0}`,true},
 {`{"drawing":"a.dwg","handle":"1aF","text_contains":"TC01"}`,true},
 {`{"drawing":"a.dwg","block_name":"CUA"}`,true},
 {`{"drawing":"a.dwg"}`,true},
 {`{"drawing":"a.dwg","handle":"nothex"}`,false},
 {`{"drawing":"a.dwg","limit":101}`,false},
 {`{"drawing":"a.dwg","offset":1.5}`,false},
 {`{"drawing":"a.dwg","layer":"*"}`,false},
 {`{"drawing":"a.dwg","code":"bad"}`,false},
 {`{"layer":"A"}`,false},
 }{if (validate("cad_query_entities",decode(tc.s))==nil)!=tc.ok{t.Fatal(tc.s)}}
 ts:=toolsList();if len(ts)!=7||ts[4]["name"]!="cad_query_entities"||ts[4]["annotations"].(M)["readOnlyHint"]!=true{t.Fatal("tool contract")}
 var out bytes.Buffer;calls:=0
 serve(strings.NewReader(`{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"cad_query_entities","arguments":{"drawing":"a.dwg","handle":"A1"}}}`),&out,func(name string,a M)(any,error){calls++;return M{"matched":1},nil})
 if calls!=1||!json.Valid(out.Bytes())||!strings.Contains(out.String(),"\"isError\":false"){t.Fatal(out.String())}
}

func TestExactHandleIdentityR102(t *testing.T){
 for _,c:=range []struct{h string;ok bool}{{"A1",true},{"b2",true},{"FFFFFFFFFFFFFFFF",true},{"0",false},{"00A1",false},{"0a",false},{"",false},{"A 1",false},{"FFFFFFFFFFFFFFFFF",false},{"G1",false}} {
  t.Run(c.h,func(t *testing.T){
   if validExactHandle(c.h)!=c.ok{t.Fatal("canonical helper")}
   for _,args:=range []M{{"drawing":"a.dwg","handle":c.h},{"drawing":"a.dwg","handles":[]any{c.h}},{"drawing":"a.dwg","handles":[]any{c.h},"details":"text"}}{
    if (validateEntityQuery(args)==nil)!=c.ok{t.Fatal("query validation")}
   }
   a:=M{"drawing":"a.dwg","expected_units":4.0,"target_layer":"VACH","targets":[]any{M{"handle":c.h,"expected_layer":"TRAN"}}}
   if (validateModifyPreview(a)==nil)!=c.ok{t.Fatal("preview validation")}
  })
 }
 if validateEntityQuery(M{"drawing":"a.dwg","handles":[]any{"A1","a1"}})==nil{t.Fatal("duplicate case alias")}
}
