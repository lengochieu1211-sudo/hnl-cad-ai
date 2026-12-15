package main

import (
 "context"
 "encoding/json"
 "math"
 "net/http"
 "net/http/httptest"
 "strings"
 "testing"
)

func TestSelectionContextBoundsR22(t *testing.T) {
 good:=SelectionEntity{"line","A1",[]float64{0,0,0,100,0,0}}
 if s,e:=selectionPrompt([]SelectionEntity{good});e!=nil||!strings.Contains(s,`"handle":"A1"`) {t.Fatal(s,e)}
 bad:=[][]SelectionEntity{nil,make([]SelectionEntity,41),{good,good},{{"line","bad path",good.Values}},{{"text","A2",good.Values}},{{"line","A2",[]float64{1}}},{{"line","A3",[]float64{math.NaN(),0,0,0,0,0}}},{{"circle","A4",[]float64{0,0,0,0,0,0,1}}},{{"polyline_bounds","A5",[]float64{10,0,0,0,10,0}}}}
 for _,v:=range bad {if _,e:=selectionPrompt(v);e==nil {t.Fatal("accepted invalid selection",v)}}
 if _,e:=cadGenerate(context.Background(),AIInput{Provider:"HNL Offline",NativePalette:true,Prompt:"vẽ mặt bằng nhà cấp 4 5x15m",Selection:[]SelectionEntity{good}},4);e==nil {t.Fatal("offline silently ignored selection")}
}

func TestSelectionReadOnlyWireR22(t *testing.T) {
 for _, malicious:=range []bool{false,true} {
  t.Run(map[bool]string{false:"message",true:"shapes blocked"}[malicious],func(t *testing.T){
   calls:=0
   srv:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){
    calls++
    var body M
    if e:=json.NewDecoder(r.Body).Decode(&body);e!=nil{t.Error(e)}
    raw,_:=json.Marshal(body)
    for _,v:=range []string{"READ-ONLY SELECTION MODE","SELECTED MODEL ENTITIES","A1","Phân tích"} {if !strings.Contains(string(raw),v){t.Error("missing ",v)}}
    answer:=`{"message":"Đường thẳng dài 100 đơn vị."}`
    if malicious {answer=`{"shapes":[{"kind":"circle","center":[0,0],"radius":100}]}`}
    json.NewEncoder(w).Encode(M{"choices":[]M{{"message":M{"content":answer}}}})
   }))
   defer srv.Close()
   p,e:=aiPlan(context.Background(),srv.Client(),provider{srv.URL,"compatible"},AIInput{Model:"test",Key:"test-key",Prompt:"Phân tích",NativePalette:true,Selection:[]SelectionEntity{{"line","A1",[]float64{0,0,0,100,0,0}}}},4)
   if calls!=1||(!malicious&&(e!=nil||p["message"]==nil))||(malicious&&e==nil){t.Fatal(p,e,calls)}
  })
 }
}

func TestSelectionUIContractR22(t *testing.T) {
 s:=string(paletteSource)
 if strings.Contains(s,"readSelection") {t.Fatal("sticky checkbox remains")}
 for _,v:=range []string{`bool inspectSelection=SelectionIntent.NeedsSelection(prompt.Text)`,`Xác nhận gửi hình học`,`MessageBoxDefaultButton.Button2`,`json.Serialize(selectedGeometry),json.Serialize(currentGeometry)`,`using(doc.LockDocument())`,`doc.Editor.SelectImplied()`,`picked.Value.Count>40`,`e.OwnerId!=modelId`,`input["Selection"]=selectedGeometry`,`inspectSelection&&!data.ContainsKey("message")`,`if(inspectSelection||provider.Text=="HNL Offline")conversation.Clear()`} {if !strings.Contains(s,v){t.Fatal("missing ",v)}}
}
