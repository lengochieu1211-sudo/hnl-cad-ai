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
