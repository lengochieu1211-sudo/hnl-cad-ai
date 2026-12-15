package main

import (
 "archive/zip"
 "context"
 "crypto/sha256"
 "encoding/hex"
 "fmt"
 "io"
 "net/http"
 "os"
 "path"
 "path/filepath"
 "strings"
 "time"
)

const voicePackDir = "Voice-R52" // same models and adapter as R52; reuse valid installs
const voiceManifest = "manifest.sha256"
const voiceHeader = "HNL-VOICE-R52"
type voiceAsset struct {name,url,sha string; max int64}
const voiceModelBase = "https://huggingface.co/rhasspy/piper-voices/resolve/375a0fe641dea077c2a47b4e9a056d6da521eed3/vi/vi_VN/vais1000/medium/"
var voiceAssets = []voiceAsset{
 {"whisper.zip","https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.3/whisper-bin-x64.zip","d824b1e37599f882b396e73f1ee0bfd5d0529f700314c48311dcbd00b803321d",100<<20},
 {"piper.zip","https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip","f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea",150<<20},
 {"models/ggml-base.bin","https://huggingface.co/ggerganov/whisper.cpp/resolve/fb5ed9369c26eaf08392504d8446da431e0fffb9/ggml-base.bin","60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe",170<<20},
 {"models/vi_VN-vais1000-medium.onnx",voiceModelBase+"vi_VN-vais1000-medium.onnx","ec7c89e2c85f4d1edc24b6120c18aaf1bda614f06b511567eb9c7c0de15e2dab",100<<20},
 {"models/vi_VN-vais1000-medium.onnx.json",voiceModelBase+"vi_VN-vais1000-medium.onnx.json","fafb9da1354ed4b77c31af228ed41fb41cd825c14cffa105454b25e6ae751ee0",1<<20},
 {"models/MODEL_CARD",voiceModelBase+"MODEL_CARD","302db8a930ffc2b1c2181db26deaf8272116eca2b08b8f80da6375b0a994af7b",1<<20},
}

func voicePath(root, rel string)(string,error){
 rel=strings.ReplaceAll(rel,"\\","/")
 if rel==""||strings.ContainsAny(rel,":\x00\r\n\t")||strings.HasPrefix(rel,"/"){return "",fmt.Errorf("đường dẫn Voice không hợp lệ")}
 for _,part:=range strings.Split(rel,"/"){if part==""||part=="."||part==".."||strings.TrimRight(part," .")!=part{return "",fmt.Errorf("đường dẫn Voice không hợp lệ")}}
 if path.Clean(rel)!=rel{return "",fmt.Errorf("đường dẫn Voice không hợp lệ")}
 return filepath.Join(root,filepath.FromSlash(rel)),nil
}
func voiceHash(file string)(string,error){
 f,e:=os.Open(file);if e!=nil{return "",e};defer f.Close()
 h:=sha256.New();n,e:=io.Copy(h,io.LimitReader(f,501<<20));if e!=nil{return "",e};if n>500<<20{return "",fmt.Errorf("tệp Voice quá lớn")};return hex.EncodeToString(h.Sum(nil)),nil
}
func voicePlain(p string)(os.FileInfo,error){
 i,e:=os.Lstat(p);if e!=nil{return nil,e};if i.Mode()&os.ModeSymlink!=0||(!i.IsDir()&&!i.Mode().IsRegular()){return nil,fmt.Errorf("tệp Voice không hợp lệ")};return i,nil
}
// Existing R52 manifest is accepted only after every file is checked; this is
// integrity of a local user-owned installation, not a signature of its origin.
func verifyVoicePack(root string)error{
 i,e:=voicePlain(root);if e!=nil{return e};if !i.IsDir(){return fmt.Errorf("Voice không phải thư mục")}
 m:=filepath.Join(root,voiceManifest);i,e=voicePlain(m);if e!=nil{return e};if !i.Mode().IsRegular()||i.Size()>1<<20{return fmt.Errorf("manifest Voice không hợp lệ")}
 b,e:=os.ReadFile(m);if e!=nil{return e};lines:=strings.Split(strings.ReplaceAll(string(b),"\r\n","\n"),"\n");if len(lines)<2||len(lines)>6001||lines[0]!=voiceHeader{return fmt.Errorf("manifest Voice sai")}
 seen:=map[string]string{}
 for _,line:=range lines[1:]{if line==""{continue};p:=strings.Split(line,"\t");if len(p)!=2||len(p[0])!=64{return fmt.Errorf("manifest Voice sai")}
  f,e:=voicePath(root,p[1]);if e!=nil{return e};k:=strings.ToLower(filepath.ToSlash(f));if _,ok:=seen[k];ok{return fmt.Errorf("trùng tệp Voice")};seen[k]=strings.ToLower(p[0])
 }
 count:=0; e=filepath.WalkDir(root,func(p string,d os.DirEntry,e error)error{if e!=nil{return e};count++;if count>7000{return fmt.Errorf("quá nhiều tệp Voice")};i,e:=voicePlain(p);if e!=nil{return e};if i.IsDir(){return nil};if p==m{return nil}
  k:=strings.ToLower(filepath.ToSlash(p));want,ok:=seen[k];if !ok{return fmt.Errorf("tệp ngoài manifest Voice")};got,e:=voiceHash(p);if e!=nil{return e};if got!=want{return fmt.Errorf("SHA256 Voice không khớp")};delete(seen,k);return nil})
 if e!=nil{return e};if len(seen)!=0{return fmt.Errorf("thiếu tệp Voice")}
 for _,a:=range voiceAssets[2:]{p,_:=voicePath(root,a.name);got,e:=voiceHash(p);if e!=nil||got!=a.sha{return fmt.Errorf("model Voice không đúng phiên bản: %s",a.name)}}
 for _,n:=range []string{"whisper/whisper-cli.exe","piper/piper.exe","VOICE_PACK.md"}{p,_:=voicePath(root,n);i,e:=voicePlain(p);if e!=nil||!i.Mode().IsRegular(){return fmt.Errorf("thiếu thành phần Voice: %s",n)}}
 return nil
}
// Retry only transient transport/HTTP errors. Do not log signed redirect URLs.
func fetchVoiceAttempt(ctx context.Context,c *http.Client,a voiceAsset,out string)(retry bool,err error){
 req,e:=http.NewRequestWithContext(ctx,http.MethodGet,a.url,nil);if e!=nil{return false,fmt.Errorf("yêu cầu Voice không hợp lệ: %s",a.name)}
 r,e:=c.Do(req);if e!=nil{return ctx.Err()==nil,fmt.Errorf("lỗi kết nối Voice: %s (%T)",a.name,e)};defer r.Body.Close()
 if r.StatusCode!=200{return r.StatusCode==408||r.StatusCode==429||r.StatusCode>=500&&r.StatusCode<=599,fmt.Errorf("tải %s: HTTP %d",a.name,r.StatusCode)}
 if r.ContentLength>a.max{return false,fmt.Errorf("tệp Voice quá lớn: %s",a.name)}
 if e=os.MkdirAll(filepath.Dir(out),0700);e!=nil{return false,e}
 f,e:=os.OpenFile(out,os.O_WRONLY|os.O_CREATE|os.O_EXCL,0600);if e!=nil{return false,e}
 // We own this new partial file; never remove a pre-existing file.
 defer func(){if err!=nil{if removeErr:=os.Remove(out);removeErr!=nil{retry=false;err=fmt.Errorf("không dọn được tệp Voice tạm: %w",removeErr)}}}()
 h:=sha256.New()
 n,e:=io.Copy(io.MultiWriter(f,h),io.LimitReader(r.Body,a.max+1));ce:=f.Close()
 if ce!=nil{return false,ce}
 if e!=nil{return ctx.Err()==nil,fmt.Errorf("gián đoạn tải Voice: %s (%T)",a.name,e)}
 if n>a.max||hex.EncodeToString(h.Sum(nil))!=a.sha{return false,fmt.Errorf("SHA256 hoặc kích thước không khớp: %s",a.name)}
 return false,nil
}
func fetchVoiceWithRetry(ctx context.Context,c *http.Client,a voiceAsset,out string,log io.Writer,delay time.Duration)error{
 for attempt:=1;attempt<=3;attempt++{
  if e:=ctx.Err();e!=nil{return e}
  retry,e:=fetchVoiceAttempt(ctx,c,a,out);if e==nil{return nil}
  fmt.Fprintf(log,"Voice %s — lần %d/3: %v\n",a.name,attempt,e)
  if !retry||attempt==3{return e}
  timer:=time.NewTimer(delay*time.Duration(attempt))
  select{case <-ctx.Done():timer.Stop();return ctx.Err();case <-timer.C:}
 }
 return fmt.Errorf("Voice retry exhausted")
}
func extractVoiceEngine(zipPath,dest,exe string)error{
 z,e:=zip.OpenReader(zipPath);if e!=nil{return e};defer z.Close()
 if len(z.File)>6000{return fmt.Errorf("archive Voice quá nhiều tệp")}
 var prefix string; found:=0;var total uint64;seen:=map[string]bool{}
 for _,f:=range z.File{
  n:=strings.TrimSuffix(strings.ReplaceAll(f.Name,"\\","/"),"/");if _,e:=voicePath(dest,n);e!=nil{return e}
  if f.Mode()&os.ModeSymlink!=0||(!f.FileInfo().IsDir()&&!f.Mode().IsRegular()){return fmt.Errorf("archive Voice có liên kết")}
  k:=strings.ToLower(n);if seen[k]{return fmt.Errorf("archive Voice trùng đường dẫn")};seen[k]=true
  if f.UncompressedSize64>500<<20-total{return fmt.Errorf("archive Voice quá lớn")};total+=f.UncompressedSize64
  if !f.FileInfo().IsDir()&&strings.EqualFold(path.Base(n),exe){prefix=path.Dir(n);found++}
 }
 if found!=1{return fmt.Errorf("không tìm thấy engine %s",exe)}
 for _,f:=range z.File{
  n:=strings.TrimSuffix(strings.ReplaceAll(f.Name,"\\","/"),"/");if f.FileInfo().IsDir(){continue};rel:=n
  if prefix!="."{if !strings.HasPrefix(n,prefix+"/"){continue};rel=strings.TrimPrefix(n,prefix+"/")}
  p,e:=voicePath(dest,rel);if e!=nil{return e};if e=os.MkdirAll(filepath.Dir(p),0700);e!=nil{return e}
  in,e:=f.Open();if e!=nil{return e};out,e:=os.OpenFile(p,os.O_WRONLY|os.O_CREATE|os.O_EXCL,0600);if e!=nil{in.Close();return e}
  nread,e:=io.Copy(out,io.LimitReader(in,int64(f.UncompressedSize64)+1));ce:=out.Close();in.Close();if e!=nil{return e};if ce!=nil{return ce};if uint64(nread)!=f.UncompressedSize64{return fmt.Errorf("archive Voice sai kích thước")}
 }
 return nil
}
func writeVoiceManifest(root string)error{
 lines:=[]string{voiceHeader}
 e:=filepath.WalkDir(root,func(p string,d os.DirEntry,e error)error{if e!=nil{return e};if d.IsDir(){return nil};rel,e:=filepath.Rel(root,p);if e!=nil{return e};h,e:=voiceHash(p);if e!=nil{return e};lines=append(lines,h+"\t"+filepath.ToSlash(rel));return nil})
 if e!=nil{return e};return os.WriteFile(filepath.Join(root,voiceManifest),[]byte(strings.Join(lines,"\n")+"\n"),0600)
}
func provisionVoice(app string,log io.Writer)error{
 if !filepath.IsAbs(app){return fmt.Errorf("không xác định được thư mục HNL")}
 dest:=filepath.Join(app,voicePackDir)
 if _,e:=os.Lstat(dest);e==nil{if e=verifyVoicePack(dest);e!=nil{return fmt.Errorf("gói Voice hiện có lỗi, giữ nguyên dữ liệu: %w",e)};fmt.Fprintln(log,"HNL Voice đã có, SHA256 hợp lệ; không tải lại.");return nil}else if !os.IsNotExist(e){return e}
 lock:=filepath.Join(app,"voice-setup.lock");f,e:=os.OpenFile(lock,os.O_WRONLY|os.O_CREATE|os.O_EXCL,0600);if e!=nil{return fmt.Errorf("Voice đang được cài hoặc còn khóa từ lần cài trước: %w",e)};f.Close();defer os.Remove(lock)
 if _,e=os.Lstat(dest);e==nil{return verifyVoicePack(dest)}else if !os.IsNotExist(e){return e}
 stage,e:=os.MkdirTemp(app,"voice-stage-");if e!=nil{return e};defer os.RemoveAll(stage)
 pack:=filepath.Join(stage,"pack");if e=os.Mkdir(pack,0700);e!=nil{return e}
 ctx,cancel:=context.WithTimeout(context.Background(),20*time.Minute);defer cancel()
 client:=&http.Client{Timeout:8*time.Minute,CheckRedirect:func(r *http.Request,via []*http.Request)error{if r.URL.Scheme!="https"||len(via)>10{return fmt.Errorf("redirect Voice không an toàn")};return nil}}
 for j,a:=range voiceAssets{fmt.Fprintf(log,"[%d/%d] %s\n",j+1,len(voiceAssets),a.name);out:=filepath.Join(pack,filepath.FromSlash(a.name));if j<2{out=filepath.Join(stage,a.name)};if e=fetchVoiceWithRetry(ctx,client,a,out,log,2*time.Second);e!=nil{return e};if j<2{names:=[]string{"whisper","piper"};exes:=[]string{"whisper-cli.exe","piper.exe"};if e=extractVoiceEngine(out,filepath.Join(pack,names[j]),exes[j]);e!=nil{return e}}}
 notice,e:=os.ReadFile(filepath.Join(app,"Desktop","VOICE_PACK.md"));if e!=nil{return e};if e=os.WriteFile(filepath.Join(pack,"VOICE_PACK.md"),notice,0600);e!=nil{return e}
 if e=writeVoiceManifest(pack);e!=nil{return e};if e=verifyVoicePack(pack);e!=nil{return e}
 if _,e=os.Lstat(dest);!os.IsNotExist(e){return fmt.Errorf("thư mục Voice đã thay đổi; không ghi đè")}
 if e=os.Rename(pack,dest);e!=nil{return e};fmt.Fprintln(log,"HNL Voice đã cài và kiểm tra SHA256; chưa thử micro/loa.");return nil
}
func setupVoiceCLI(app string)error{
 if !filepath.IsAbs(app){return fmt.Errorf("thư mục HNL không hợp lệ")}
 f,e:=os.OpenFile(filepath.Join(app,"voice-setup.log"),os.O_WRONLY|os.O_CREATE|os.O_APPEND,0600);if e!=nil{return e};defer f.Close()
 out:=io.MultiWriter(os.Stdout,f);fmt.Fprintln(out,time.Now().Format(time.RFC3339),"HNL Voice setup")
 e=provisionVoice(app,out);if e!=nil{fmt.Fprintln(out,"LỖI:",e)};return e
}
