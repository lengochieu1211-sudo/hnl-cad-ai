package main

import (
 "bytes"
 "encoding/base64"
 "errors"
 "image"
 _ "image/jpeg"
 _ "image/png"
 "strings"
 "unicode/utf8"
)

// One attachment per request; never contains a path or filename.
type RequestAttachment struct {
 Mime string `json:"mime"`
 Data string `json:"data"`
}

func validateAttachment(a *RequestAttachment,kind,providerName string)([]byte,error){
 if a==nil||len(a.Data)==0||len(a.Data)>base64.StdEncoding.EncodedLen(1048576)||strings.ContainsAny(a.Data,"\r\n"){return nil,errors.New("Tệp đính kèm vượt giới hạn hoặc không hợp lệ")}
 b,e:=base64.StdEncoding.Strict().DecodeString(a.Data);if e!=nil||len(b)==0||len(b)>1048576{return nil,errors.New("Tệp đính kèm không hợp lệ")}
 if a.Mime=="text/plain"{
  if len(b)>16384||!utf8.Valid(b)||bytes.IndexByte(b,0)>=0{return nil,errors.New("TXT phải là UTF-8, tối đa 16 KB")}
  return b,nil
 }
 if !(kind=="gemini"&&providerName=="Gemini"||kind=="compatible"&&providerName=="OpenAI"||kind=="claude"&&providerName=="Claude"){return nil,errors.New("Ảnh chỉ hỗ trợ Gemini, OpenAI hoặc Claude với model có vision")}
 if a.Mime!="image/png"&&a.Mime!="image/jpeg"{return nil,errors.New("Chỉ hỗ trợ PNG/JPG và TXT")}
 config,format,e:=image.DecodeConfig(bytes.NewReader(b))
 if e!=nil||a.Mime!="image/"+format||config.Width<1||config.Height<1||config.Width>4096||config.Height>4096||int64(config.Width)*int64(config.Height)>12000000{return nil,errors.New("Ảnh sai định dạng hoặc kích thước vượt giới hạn 4096 px / 12 MP")}
 return b,nil
}
