package main
import("testing";"strings";"bytes";"encoding/json")
func TestMeasureLayerR49(t *testing.T){
 for _,tc:=range []struct{s string;ok bool}{
 {"{\"drawing\":\"test.dwg\",\"layer\":\"trần thạch cao khung nổi\",\"measure\":\"area\",\"hatch_only\":true}",true},
 {"{\"drawing\":\"test.dwg\",\"layer\":\"XA\",\"measure\":\"length\"}",true},
 {"{\"drawing\":\"test.dwg\",\"layer\":\"XA\",\"measure\":\"count\"}",true},
 {"{\"layer\":\"XA\",\"measure\":\"area\"}",false},
 {"{\"drawing\":\"test.dwg\",\"layer\":\"*\",\"measure\":\"area\"}",false},
 {"{\"drawing\":\"test.dwg\",\"layer\":\"XA\",\"measure\":\"length\",\"hatch_only\":true}",false},
 {"{\"drawing\":\"test.dwg\",\"layer\":\"XA\",\"measure\":\"area\",\"hatch_only\":\"true\"}",false},
 {"{\"drawing\":\"test.dwg\",\"layer\":\"XA\",\"measure\":\"erase\"}",false},
 {"{\"drawing\":\"test.dwg\",\"layer\":\"XA\",\"measure\":\"area\",\"code\":\"bad\"}",false},
 }{if (validate("cad_measure_layer",decode(tc.s))==nil)!=tc.ok{t.Fatal(tc.s)}}
 tools:=toolsList();if len(tools)!=4||tools[2]["name"]!="cad_draw"||tools[3]["name"]!="cad_measure_layer"||tools[3]["annotations"].(M)["readOnlyHint"]!=true{t.Fatal("tool schema/order")}
 var out bytes.Buffer;calls:=0
 serve(strings.NewReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"cad_measure_layer\",\"arguments\":{\"drawing\":\"test.dwg\",\"layer\":\"XA\",\"measure\":\"area\"}}}\n"),&out,func(name string,a M)(any,error){calls++;if name!="cad_measure_layer"||a["layer"]!="XA"{t.Fatal(name,a)};return M{"total":12},nil})
 if calls!=1||!json.Valid(out.Bytes())||!strings.Contains(out.String(),"total")||!strings.Contains(out.String(),"\"isError\":false"){t.Fatal(out.String())}
 s:=string(bridge);i:=strings.Index(s,"'cad_measure_layer' {");j:=strings.Index(s,"'cad_draw' {");if i<0||j<=i||strings.Contains(s[i:j],"CheckWrite"){t.Fatal("read tool write coupling")}
}
