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

// Shared read-only validation for optional client configuration and status.
// No content or parser error containing existing values is returned to logs.
// Reject direct symbolic links and non-regular files; not a guarantee against
// concurrent writers, same-user filesystem races or ancestor reparse points.
func readClientJSON(path string) (M,error) {
 info,err:=os.Lstat(path)
 if err!=nil{return nil,err}
 if !info.Mode().IsRegular()||info.Size()>clientConfigLimit{return nil,errClientConfigSize}
 f,err:=os.Open(path);if err!=nil{return nil,err};defer f.Close()
 current,err:=f.Stat()
 if err!=nil||!current.Mode().IsRegular()||!os.SameFile(info,current)||current.Size()>clientConfigLimit{return nil,errClientConfigSize}
 raw,err:=io.ReadAll(io.LimitReader(f,clientConfigLimit+1))
 if err!=nil||len(raw)>clientConfigLimit{return nil,errClientConfigSize}
 return decodeClientJSON(raw)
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
