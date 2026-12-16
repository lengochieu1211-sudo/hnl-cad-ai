package main

import (
 "bytes"
 "go/ast"
 "go/parser"
 gotoken "go/token"
 "os"
 "path/filepath"
 "strings"
 "testing"
)

func TestRetiredSelfInstallR109(t *testing.T) {
 root:=t.TempDir()
 for _,key:=range []string{"APPDATA","LOCALAPPDATA","USERPROFILE","HOME","CODEX_HOME"}{t.Setenv(key,root)}
 for mask:=0;mask<=7;mask++{
  t.Run(string(rune('0'+mask)),func(t *testing.T){
   var log bytes.Buffer
   e:=installSelectedFrom(mask,[]byte("synthetic inert fixture"),&log)
   if e==nil||e.Error()!=retiredInstallMessage||log.Len()!=0{t.Fatal("legacy install did not stop immediately")}
   if e=installSelected(mask);e==nil||e.Error()!=retiredInstallMessage{t.Fatal("wrapper did not stop")}
  })
 }
 if e:=install();e==nil||e.Error()!=retiredInstallMessage{t.Fatal("default legacy install did not stop")}
 files,e:=os.ReadDir(root);if e!=nil||len(files)!=0{t.Fatal("legacy install modified fixture directory",e)}
}

func TestNoLegacyCompilerCallR109(t *testing.T){
 files,e:=filepath.Glob("*.go");if e!=nil{t.Fatal(e)}
 for _,path:=range files{
  if strings.HasSuffix(path,"_test.go"){continue}
  f,e:=parser.ParseFile(gotoken.NewFileSet(),path,nil,0);if e!=nil{t.Fatal(e)}
  ast.Inspect(f,func(node ast.Node)bool{
   call,ok:=node.(*ast.CallExpr);if !ok{return true}
   if id,ok:=call.Fun.(*ast.Ident);ok&&id.Name=="compilePalettes"{t.Errorf("retired runtime compiler still called by %s",path)}
   return true
  })
 }
 b,e:=os.ReadFile("main.go");if e!=nil{t.Fatal(e)}
 s:=string(b)
 for _,part:=range []string{`case "--install-selected", "--install":`,`fmt.Fprintln(os.Stderr, retiredInstallMessage)`,`fmt.Fprintln(os.Stderr, "Lệnh HNL không được hỗ trợ.")`,`case "--configure-mcp":`,`if e = configureMCPClients(mask,`,`if e = runUI(); e != nil`}{
  if !strings.Contains(s,part){t.Fatal("entry contract changed",part)}
 }
 for _,part:=range []string{"installSelected(0)","installSelected(mask)","Nhập Y để cài","Bản cài dự phòng:"}{
  if strings.Contains(s,part){t.Fatal("implicit self-install remains",part)}
 }
}
