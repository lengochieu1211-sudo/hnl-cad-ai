package main

import (
 "context"
 "encoding/json"
 "net/http"
 "net/http/httptest"
 "strings"
 "testing"
)

func TestAIPlanRejectsAmbiguousJSON(t *testing.T) {
 for _,tc:=range []struct{name,raw string;ok bool}{
  {"duplicate root",`{"shapes":[],"shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`,false},
  {"duplicate geometry",`{"shapes":[{"kind":"circle","center":[0,0],"radius":0,"radius":5}]}`,false},
  {"escaped duplicate",`{"shapes":[{"kind":"circle","center":[0,0],"radius":0,"radi\u0075s":5}]}`,false},
  {"duplicate kind",`{"shapes":[{"kind":"text","kind":"circle","center":[0,0],"radius":5}]}`,false},
  {"broken surrogate",`{"message":"\uD800"}`,false},
  {"trailing object",`{"message":"OK"} {}`,false},
  {"oversized",`{"message":"`+strings.Repeat("x",clientConfigLimit)+`"}`,false},
  {"valid decimal",`{"shapes":[{"kind":"circle","center":[1.25,2.5],"radius":5.5}]}`,true},
  {"valid Vietnamese",`{"message":"Đã phân tích vùng trần"}`,true},
  {"valid fenced", "```json\n"+planJSON+"\n```",true},
 } {
  t.Run(tc.name,func(t *testing.T){
   srv:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){
    json.NewEncoder(w).Encode(M{"message":M{"content":tc.raw}})
   }))
   defer srv.Close()
   verified:=false
   result,err:=aiPlan(context.Background(),srv.Client(),provider{srv.URL,"ollama"},AIInput{Model:"test",Prompt:"Vẽ",ProviderVerified:&verified},4)
   if tc.ok {
    if err!=nil||result==nil||!verified{t.Fatal("valid plan rejected",err)}
   } else {
    if err==nil||result!=nil||verified{t.Fatal("ambiguous plan accepted")}
    if strings.Contains(err.Error(),tc.raw){t.Fatal("raw response leaked")}
   }
  })
 }
}
