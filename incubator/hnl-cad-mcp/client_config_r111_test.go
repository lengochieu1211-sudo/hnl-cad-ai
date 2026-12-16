package main

import (
 "bytes"
 "encoding/json"
 "os"
 "path/filepath"
 "strings"
 "testing"
)

func TestClientJSONPreserveInvalidR111(t *testing.T){
 cases:=[]struct{name string; data []byte}{
  {"root duplicate",[]byte("{\"mcpServers\":{},\"mcpServers\":{}}")},
  {"decoded duplicate",[]byte("{\"mcpServers\":{},\"\\u006dcpServers\":{}}")},
  {"nested duplicate",[]byte("{\"other\":[{\"x\":1,\"x\":2}]}")},
  {"duplicate existing server",[]byte("{\"mcpServers\":{\"hnl_cad\":{},\"hnl_cad\":{}}}")},
  {"bad utf8",[]byte{'{','"','x','"',':','"',255,'"','}'}},
  {"unpaired escaped surrogate",[]byte("{\"x\":\"\\ud800\"}")},
  {"replacement character",[]byte("{\"x\":\"\ufffd\"}")},
  {"nonobject",[]byte("[]")},
  {"extra document",[]byte("{} {}")},
  {"depth",[]byte("{\"x\":"+strings.Repeat("[",65)+"0"+strings.Repeat("]",65)+"}")},
  {"size",bytes.Repeat([]byte(" "),clientConfigLimit+1)},
 }
 for _,c:=range cases{t.Run(c.name,func(t *testing.T){
  root:=t.TempDir();path:=filepath.Join(root,"config.json");exe:=filepath.Join(root,"fixture.exe")
  if err:=os.WriteFile(path,c.data,0600);err!=nil{t.Fatal(err)}
  if err:=jsonConfig(path,exe);err==nil{t.Fatal("ambiguous config accepted")}
  if status:=desktopConfigStatus(path,exe);!strings.Contains(status,"không hợp lệ"){t.Fatal("wrong status",status)}
  actual,err:=os.ReadFile(path);if err!=nil||!bytes.Equal(actual,c.data){t.Fatal("existing settings changed",err)}
  files,err:=os.ReadDir(root);if err!=nil||len(files)!=1{t.Fatal("unexpected backup or temporary file",err)}
 })}
}

func TestClientJSONPreserveValidR111(t *testing.T){
 root:=t.TempDir();path:=filepath.Join(root,"config.json");exe:=filepath.Join(root,"fixture.exe")
 original:=append([]byte{0xef,0xbb,0xbf},[]byte("{\"number\":1234567890123456789,\"name\":\"Trần thạch cao 🏠\",\"items\":[null,true,[],{}],\"mcpServers\":{\"other\":{\"command\":\"other.exe\"}}}")...)
 if err:=os.WriteFile(path,original,0600);err!=nil{t.Fatal(err)}
 if err:=jsonConfig(path,exe);err!=nil{t.Fatal(err)}
 actual,err:=readClientJSON(path);if err!=nil{t.Fatal(err)}
 if actual["number"]!=json.Number("1234567890123456789")||actual["name"]!="Trần thạch cao 🏠"{t.Fatal("existing fields changed")}
 if !strings.Contains(desktopConfigStatus(path,exe),"đúng cấu hình"){t.Fatal("diagnostic mismatch")}
 if err:=jsonConfig(path,exe);err!=nil{t.Fatal(err)}
 backups,err:=filepath.Glob(path+".hnl-backup-*");if err!=nil||len(backups)!=1{t.Fatal("idempotence/backup",err)}
 b,err:=os.ReadFile(backups[0]);if err!=nil||!bytes.Equal(b,original){t.Fatal("backup changed",err)}
}

func TestClientJSONDirectoryR111(t *testing.T){
 dir:=t.TempDir()
 if err:=jsonConfig(dir,filepath.Join(dir,"fixture.exe"));err==nil{t.Fatal("directory accepted")}
}
