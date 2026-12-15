package main

import (
 "bytes"
 "context"
 "crypto/sha256"
 "fmt"
 "net/http"
 "net/http/httptest"
 "os"
 "path/filepath"
 "strings"
 "testing"
)

func TestVoiceRetryR57(t *testing.T){
 body:="valid pinned payload"
 for _,tc:=range []struct{name string; statuses []int;payload string;wantCalls int;ok bool}{
  {"temporary",[]int{503,429,200},body,3,true},
  {"permanent",[]int{404},body,1,false},
  {"exhausted",[]int{503,503,503},body,3,false},
  {"hash mismatch",[]int{200},"incorrect",1,false},
 }{t.Run(tc.name,func(t *testing.T){
  calls:=0
  server:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){i:=calls;calls++;if i>=len(tc.statuses){t.Errorf("unexpected request");w.WriteHeader(500);return};w.WriteHeader(tc.statuses[i]);fmt.Fprint(w,tc.payload)}));defer server.Close()
  a:=voiceAsset{"fixture",server.URL+"?token=TEST_PRIVATE",fmt.Sprintf("%x",sha256.Sum256([]byte(body))),1024}
  out:=filepath.Join(t.TempDir(),"asset");var log bytes.Buffer
  err:=fetchVoiceWithRetry(context.Background(),server.Client(),a,out,&log,0)
  if (err==nil)!=tc.ok||calls!=tc.wantCalls{t.Fatalf("error=%v calls=%d",err,calls)}
  if strings.Contains(log.String(),"TEST_PRIVATE"){t.Fatal("URL leaked")}
  data,e:=os.ReadFile(out)
  if tc.ok{if e!=nil||string(data)!=body{t.Fatal("payload")}}else if !os.IsNotExist(e){t.Fatal("partial file left")}
 })}
}
func TestVoiceRetryPreservesExistingR57(t *testing.T){
 server:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){fmt.Fprint(w,"new")}));defer server.Close()
 out:=filepath.Join(t.TempDir(),"asset");if e:=os.WriteFile(out,[]byte("existing"),0600);e!=nil{t.Fatal(e)}
 a:=voiceAsset{"fixture",server.URL,fmt.Sprintf("%x",sha256.Sum256([]byte("new"))),100}
 var log bytes.Buffer
 if e:=fetchVoiceWithRetry(context.Background(),server.Client(),a,out,&log,0);e==nil{t.Fatal("existing file accepted")}
 b,e:=os.ReadFile(out);if e!=nil||string(b)!="existing"{t.Fatal("existing file changed")}
}
