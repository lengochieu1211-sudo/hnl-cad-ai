package main
import ("testing";"context";"encoding/json";"net/http";"net/http/httptest";"strings")
func TestArchitecturalQualityR47(t *testing.T){
 if !architecturalDrawingIntent("Vẽ phòng trọ 3x4m")||architecturalDrawingIntent("Vẽ hình tròn")||architecturalDrawingIntent("Phân tích mặt bằng"){t.Fatal("scope")}
 sparse:=M{"shapes":[]any{M{"kind":"rectangle"}}};if architecturalQualityIssue("Vẽ phòng trọ",sparse)==""{t.Fatal("sparse accepted")}
 var shapes []any;for i:=0;i<8;i++{shapes=append(shapes,M{"kind":"line"})}
 shapes=append(shapes,M{"kind":"dim"},M{"kind":"text","position":xy(0,0),"height":100.0,"text":"MẶT BẰNG"},M{"kind":"text","position":xy(0,0),"height":100.0,"text":"WC"})
 if architecturalQualityIssue("Vẽ mặt bằng",M{"shapes":shapes})==""{t.Fatal("overlap missed")}
 shapes[len(shapes)-1].(M)["position"]=xy(2000,1000)
 if architecturalQualityIssue("Vẽ mặt bằng",M{"shapes":shapes})!=""{t.Fatal("clear layout rejected")}
 if architecturalQualityIssue("Vẽ mặt bằng và mặt cắt",M{"shapes":shapes})==""{t.Fatal("view missing")}
}

func TestArchitecturalRefineWireR47(t *testing.T){
 for _,tc:=range []struct{name,prompt string; retry,improve bool}{{"repair","Vẽ phòng trọ 3x4m",true,true},{"still sparse","Vẽ phòng trọ 3x4m",true,false},{"simple","Vẽ hình chữ nhật",false,false}}{
  t.Run(tc.name,func(t *testing.T){
   calls:=0
   srv:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){
    calls++
    var input M;if e:=json.NewDecoder(r.Body).Decode(&input);e!=nil{t.Error(e)}
    b,_:=json.Marshal(input)
    if calls==2 && (!strings.Contains(string(b),"Rà soát bản đề xuất trước")||!strings.Contains(string(b),"WC góc cuối")||!strings.Contains(string(b),"Vẽ phòng trọ 3x4m")){t.Error("missing original request/analysis in retry")}
    shapes:=[]any{M{"kind":"rectangle","start":xy(0,0),"end":xy(3000,4000)}}
    if calls==2&&tc.improve{for i:=1;i<8;i++{x:=float64(i)*200;shapes=append(shapes,M{"kind":"line","start":xy(x,0),"end":xy(x,4000)})};shapes=append(shapes,M{"kind":"dim","start":xy(0,0),"end":xy(3000,0),"position":xy(1500,-500)},M{"kind":"text","position":xy(1000,2000),"height":100.0,"text":"WC"})}
    plan,_:=json.Marshal(M{"shapes":shapes,"summary":"WC góc cuối"})
    json.NewEncoder(w).Encode(M{"choices":[]M{{"message":M{"content":string(plan)}}}})
   }))
   defer srv.Close()
   p,e:=aiPlan(context.Background(),srv.Client(),provider{srv.URL,"compatible"},AIInput{Model:"test",Key:"test-key",Prompt:tc.prompt,NativePalette:true},4)
   expected:=1;if tc.retry{expected=2}
   if e!=nil||calls!=expected{t.Fatal(p,e,calls)}
   if (tc.improve||!tc.retry)!=(p["shapes"]!=nil){t.Fatal("unexpected result",p)}
  })
 }
}

func TestArchitecturalWrappedLabelR96(t *testing.T) {
 var shapes []any
 for i:=0;i<8;i++{shapes=append(shapes,M{"kind":"line"})}
 shapes=append(shapes,M{"kind":"dim"},M{"kind":"mtext","position":xy(0,0),"height":100.0,"width":100.0,"text":"abcdefghij\nabcdefghij"},M{"kind":"text","position":xy(0,-1300),"height":100.0,"text":"WC"})
 if architecturalQualityIssue("Vẽ phòng trọ",M{"shapes":shapes})==""{t.Fatal("wrapped second line overlap missed")}
 shapes[len(shapes)-1].(M)["position"]=xy(1000,-1300)
 if architecturalQualityIssue("Vẽ phòng trọ",M{"shapes":shapes})!=""{t.Fatal("separate labels rejected")}
}
