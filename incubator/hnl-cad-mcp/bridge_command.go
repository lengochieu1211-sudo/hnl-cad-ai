package main

import ("bytes";"compress/gzip";"encoding/base64";"encoding/binary";"fmt";"unicode/utf16")

// Only the trusted compile-time embedded script is compressed into this command.
// The validated request remains separate JSON on stdin; no request data is code.
const bridgeLoaderStart="$ErrorActionPreference='Stop';$b=[Convert]::FromBase64String('"
const bridgeLoaderEnd="');$m=New-Object IO.MemoryStream(,$b);$g=New-Object IO.Compression.GZipStream($m,[IO.Compression.CompressionMode]::Decompress);$s=New-Object IO.StreamReader($g,[Text.Encoding]::UTF8);$code=$s.ReadToEnd();$s.Dispose();& ([ScriptBlock]::Create($code))"
func encodedBridgeCommand(script []byte)(string,error){
 var zipped bytes.Buffer
 w,e:=gzip.NewWriterLevel(&zipped,gzip.BestCompression);if e!=nil{return "",e};if _,e:=w.Write(script);e!=nil{return "",e};if e:=w.Close();e!=nil{return "",e}
 code:=bridgeLoaderStart+base64.StdEncoding.EncodeToString(zipped.Bytes())+bridgeLoaderEnd
 u:=utf16.Encode([]rune(code));raw:=make([]byte,len(u)*2)
 for i,v:=range u{binary.LittleEndian.PutUint16(raw[i*2:],v)}
 arg:=base64.StdEncoding.EncodeToString(raw)
 if len(arg)>28000{return "",fmt.Errorf("embedded CAD bridge exceeds safe Windows command length")}
 return arg,nil
}

// Select only one of two trusted embedded scripts; request values remain JSON stdin.
func bridgeForAction(name string) []byte {
 if name=="cad_drawing_inventory" {return inventoryBridge}
 return bridge
}
