package main

import (
 "bytes"
 "context"
 "encoding/base64"
 "encoding/json"
 "image"
 "image/png"
 "net/http"
 "net/http/httptest"
 "strings"
 "testing"
)

func TestAttachmentR24(t *testing.T){
 var b bytes.Buffer
 png.Encode(&b,image.NewRGBA(image.Rect(0,0,2,2)))
 a:=&RequestAttachment{"image/png",base64.StdEncoding.EncodeToString(b.Bytes())}
 for _,tc:=range []struct{provider,kind,want string}{{"Gemini","gemini","inlineData"},{"OpenAI","compatible","image_url"},{"Claude","claude","media_type"}}{
  t.Run(tc.provider,func(t *testing.T){
   verified:=false
   srv:=httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){
    var body M
    if e:=json.NewDecoder(r.Body).Decode(&body);e!=nil{t.Error(e)}
    raw,_:=json.Marshal(body)
    for _,s:=range []string{tc.want,a.Data,"untrusted reference data"}{if !strings.Contains(string(raw),s){t.Error("missing",s)}}
    switch tc.kind{case "gemini":json.NewEncoder(w).Encode(M{"candidates":[]M{{"content":M{"parts":[]M{{"text":planJSON}}}}}})
    case "claude":json.NewEncoder(w).Encode(M{"content":[]M{{"type":"text","text":planJSON}}})
    default:json.NewEncoder(w).Encode(M{"choices":[]M{{"message":M{"content":planJSON}}}})}
   }))
   defer srv.Close()
   p,e:=aiPlan(context.Background(),srv.Client(),provider{srv.URL+"/",tc.kind},AIInput{Provider:tc.provider,Model:"test",Key:"test-key",Prompt:"Vẽ theo ảnh",NativePalette:true,Attachment:a,ProviderVerified:&verified},4)
   if e!=nil||!verified||p["shapes"]==nil{t.Fatal(p,e,verified)}
  })
 }
 if _,e:=validateAttachment(a,"compatible","DeepSeek");e==nil{t.Fatal("unsupported provider")}
 for _,bad:=range []*RequestAttachment{{"image/jpeg",a.Data},{"image/png","aabb"},{"text/plain",base64.StdEncoding.EncodeToString([]byte{0})},{"application/pdf",a.Data}}{if _,e:=validateAttachment(bad,"gemini","Gemini");e==nil{t.Fatal("bad attachment accepted")}}
 if _,e:=cadGenerate(context.Background(),AIInput{Provider:"HNL Offline",NativePalette:true,Prompt:"vẽ mặt bằng nhà cấp 4 5x15m",Attachment:a},4);e==nil{t.Fatal("attachment ignored")}
}
func TestAttachmentStatusUIR24(t *testing.T){
 s:=string(paletteSource)
 for _,v:=range []string{`SetConnection("Đã phản hồi")`,`Color.FromArgb(74,222,128)`,`reply.ContainsKey("provider_verified")`,`input["Attachment"]`,`MessageBoxButtons.YesNo`,`ConsumeAttachment();Say("Đã chuẩn bị tệp`,`String.Equals(confirmedAttachmentData,attachmentData,StringComparison.Ordinal)`,`void ClearAttachment(){ConsumeAttachment();if(picture!=null)InvalidatePlan();}`}{if !strings.Contains(s,v){t.Fatal(v)}}
}
