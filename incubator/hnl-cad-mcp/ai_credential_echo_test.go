package main

import (
 "context"
 "encoding/json"
 "net/http"
 "net/http/httptest"
 "strings"
 "testing"
)

const echoKeyFixture = "fixture-auth-0123456789"

func TestAIPlanCredentialEcho(t *testing.T) {
 for _, tc := range []struct{name,raw string; native,ok bool}{
  {"text", `{"shapes":[{"kind":"text","position":[0,0],"height":2,"text":"`+echoKeyFixture+`"}]}`, true,false},
  {"mtext", `{"shapes":[{"kind":"mtext","position":[0,0],"height":2,"width":100,"text":"mẫu `+echoKeyFixture+`"}]}`, true,false},
  {"layer native", `{"layer":"`+echoKeyFixture+`","shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`, true,false},
  {"layer legacy", `{"layer":"`+echoKeyFixture+`","shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`, false,false},
  {"message masked", `{"message":"Đã kiểm tra `+echoKeyFixture+`"}`, true,true},
  {"summary masked", `{"summary":"Đã kiểm tra `+echoKeyFixture+`","shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`, true,true},
  {"valid geometry", `{"shapes":[{"kind":"circle","center":[0,0],"radius":5}]}`, true,true},
 } {
  t.Run(tc.name,func(t *testing.T){
   srv:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){
    json.NewEncoder(w).Encode(M{"choices":[]M{{"message":M{"content":tc.raw}}}})
   }))
   defer srv.Close()
   verified:=false
   result,err:=aiPlan(context.Background(),srv.Client(),provider{srv.URL,"compatible"},AIInput{Model:"fixture-model",Key:echoKeyFixture,Prompt:"Tạo hình tròn",NativePalette:tc.native,ProviderVerified:&verified},4)
   if tc.ok {
    if err!=nil||result==nil||!verified{t.Fatal("valid response rejected",err)}
    raw,_:=json.Marshal(result)
    if strings.Contains(string(raw),echoKeyFixture){t.Fatal("credential escaped masking")}
   } else {
    if err==nil||result!=nil||verified{t.Fatal("credential echo accepted")}
    if strings.Contains(err.Error(),echoKeyFixture){t.Fatal("credential escaped into error")}
    if !strings.Contains(err.Error(),"chứa thông tin xác thực"){t.Fatal("wrong rejection",err)}
   }
  })
 }
}

func TestModelCatalogCredentialEcho(t *testing.T) {
 for _,tc:=range []struct{kind,raw,want string}{
  {"compatible",`{"data":[{"id":"model-ok"},{"id":"model-`+echoKeyFixture+`"}]}`,"model-ok"},
  {"claude",`{"data":[{"id":"claude-ok"},{"id":"`+echoKeyFixture+`"}]}`,"claude-ok"},
  {"gemini",`{"models":[{"name":"models/gemini-ok","supportedGenerationMethods":["generateContent"]},{"name":"models/gemini-`+echoKeyFixture+`","supportedGenerationMethods":["generateContent"]}]}`,"gemini-ok"},
  {"ollama",`{"models":[{"name":"local:3b"}]}`,"local:3b"},
 }{
  t.Run(tc.kind,func(t *testing.T){
   srv:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){w.Write([]byte(tc.raw))}))
   defer srv.Close()
   ids,err:=listModels(context.Background(),srv.Client(),modelSpec{srv.URL,tc.kind},echoKeyFixture)
   if err!=nil||strings.Join(ids,",")!=tc.want{t.Fatal("unexpected model catalogue",err)}
  })
 }
}
