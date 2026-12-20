package main

import (
 "bytes"
 "encoding/json"
 "errors"
 "io"
 "os"
 "strings"
 "unicode/utf8"
)

const clientConfigLimit = 1048576
var errClientConfigSize = errors.New("Existing client config not a regular file or too large; unchanged")
var errClientConfigJSON = errors.New("Existing JSON invalid or ambiguous; unchanged")

// A bounded snapshot binds the validated bytes to the file observed at read
// time. The zero snapshot denotes a missing file only when Lstat returned it.
type clientConfigSnapshot struct {
 raw []byte
 info os.FileInfo
}

var errClientConfigChanged = errors.New("Existing client config changed or could not be verified; unchanged")

func sameClientConfigInfo(a,b os.FileInfo) bool {
 return a!=nil&&b!=nil&&a.Mode().IsRegular()&&b.Mode().IsRegular()&&os.SameFile(a,b)&&a.Size()==b.Size()&&a.ModTime().Equal(b.ModTime())
}

// No existing config content or parser error is returned in diagnostics.
// Direct links and nonregular entries are rejected, and the file is bounded
// before reading. This is not an OS-level lock or protection against all
// concurrent writers, same-user races, hard links or ancestor reparse points.
func readClientConfigSnapshot(path string) (clientConfigSnapshot,error) {
 info,err:=os.Lstat(path)
 if err!=nil{return clientConfigSnapshot{},err}
 if !info.Mode().IsRegular()||info.Size()>clientConfigLimit{return clientConfigSnapshot{},errClientConfigSize}
 f,err:=os.Open(path);if err!=nil{return clientConfigSnapshot{},errClientConfigChanged};defer f.Close()
 current,err:=f.Stat()
 if err!=nil||!sameClientConfigInfo(info,current){return clientConfigSnapshot{},errClientConfigChanged}
 raw,err:=io.ReadAll(io.LimitReader(f,clientConfigLimit+1))
 if err!=nil||len(raw)>clientConfigLimit{return clientConfigSnapshot{},errClientConfigSize}
 after,err:=f.Stat()
 if err!=nil||!sameClientConfigInfo(info,after)||int64(len(raw))!=info.Size(){return clientConfigSnapshot{},errClientConfigChanged}
 final,err:=os.Lstat(path)
 if err!=nil||!sameClientConfigInfo(info,final){return clientConfigSnapshot{},errClientConfigChanged}
 return clientConfigSnapshot{raw:raw,info:info},nil
}

func readClientJSON(path string) (M,error) {
 snapshot,err:=readClientConfigSnapshot(path)
 if err!=nil{return nil,err}
 return decodeClientJSON(snapshot.raw)
}

// The standard JSON decoder accepts duplicate keys and replaces malformed
// Unicode. Refuse ambiguous input before rewriting any existing settings.
func decodeClientJSON(raw []byte) (M,error) {
 return decodeBoundedJSONObject(raw,clientConfigLimit)
}

func decodeBoundedJSONObject(raw []byte,limit int) (M,error) {
 if len(raw)>limit{return nil,errClientConfigSize}
 raw=bytes.TrimPrefix(raw,[]byte{0xef,0xbb,0xbf})
 if !utf8.Valid(raw){return nil,errClientConfigJSON}
 d:=json.NewDecoder(bytes.NewReader(raw));d.UseNumber()
 budget:=200000
 v,err:=clientConfigValue(d,0,&budget)
 if err!=nil{return nil,errClientConfigJSON}
 root,ok:=v.(M)
 if !ok||root==nil{return nil,errClientConfigJSON}
 if _,err=d.Token();err!=io.EOF{return nil,errClientConfigJSON}
 return root,nil
}

// Conservatively refuse U+FFFD even when deliberately present: the decoder
// cannot distinguish it from replacement of an invalid escaped surrogate.
func clientConfigString(s string) bool{return !strings.ContainsRune(s,utf8.RuneError)}

func clientConfigValue(d *json.Decoder,depth int,budget *int)(any,error){
 if depth>64||*budget<=0{return nil,errClientConfigJSON}
 *budget = *budget - 1
 token,err:=d.Token();if err!=nil{return nil,errClientConfigJSON}
 switch t:=token.(type){
 case json.Delim:
  switch t{
  case '{':
   m:=M{}
   for d.More(){
    key,err:=d.Token();if err!=nil{return nil,errClientConfigJSON}
    k,ok:=key.(string);if !ok||!clientConfigString(k){return nil,errClientConfigJSON}
    if _,exists:=m[k];exists{return nil,errClientConfigJSON}
    value,err:=clientConfigValue(d,depth+1,budget);if err!=nil{return nil,err}
    m[k]=value
   }
   end,err:=d.Token();if err!=nil||end!=json.Delim('}'){return nil,errClientConfigJSON}
   return m,nil
  case '[':
   items:=[]any{}
   for d.More(){
    value,err:=clientConfigValue(d,depth+1,budget);if err!=nil{return nil,err}
    items=append(items,value)
   }
   end,err:=d.Token();if err!=nil||end!=json.Delim(']'){return nil,errClientConfigJSON}
   return items,nil
  default:return nil,errClientConfigJSON
  }
 case string:
  if !clientConfigString(t){return nil,errClientConfigJSON}
  return t,nil
 case nil,bool,json.Number:return t,nil
 default:return nil,errClientConfigJSON
 }
}
