package main
import("bytes";"encoding/json";"os";"path/filepath";"strings";"testing")
func TestDesktopConfigR43(t *testing.T){
 dir:=t.TempDir();p:=filepath.Join(dir,"claude.json");exe:=filepath.Join(dir,"HNL-CAD-MCP.exe")
 if !strings.Contains(desktopConfigStatus(p,exe),"chưa có"){t.Fatal("missing")}
 for _,tc:=range []struct{data,want string}{{"{}","chưa có hnl_cad"},{`{"mcpServers":null}`,"không hợp lệ"},{`{"mcpServers":{"hnl_cad":{"command":"different","env":{"secret":"SYNTHETIC"}}}}`,"khác cấu hình"},{`{"mcpServers":`,"JSON không hợp lệ"}}{
  if e:=os.WriteFile(p,[]byte(tc.data),0600);e!=nil{t.Fatal(e)}
  got:=desktopConfigStatus(p,exe);if !strings.Contains(got,tc.want)||strings.Contains(got,"SYNTHETIC"){t.Fatal(got)}
  b,_:=os.ReadFile(p);if string(b)!=tc.data{t.Fatal("diagnostic modified config")}
 }
 b,_:=json.Marshal(M{"mcpServers":M{"hnl_cad":M{"command":exe,"args":[]string{"--mcp"}}}})
 if e:=os.WriteFile(p,b,0600);e!=nil{t.Fatal(e)}
 if !strings.Contains(desktopConfigStatus(p,exe),"đúng cấu hình"){t.Fatal("configured")}
 if e:=os.WriteFile(p,bytes.Repeat([]byte("x"),1048577),0600);e!=nil{t.Fatal(e)}
 if !strings.Contains(desktopConfigStatus(p,exe),"quá lớn"){t.Fatal("oversize")}
}
func TestDesktopStatusPaletteR43(t *testing.T){
 var out bytes.Buffer;if e:=paletteCLI(strings.NewReader(`{"Action":"desktop_status"}`),&out);e!=nil{t.Fatal(e)}
 var r M;if json.Unmarshal(out.Bytes(),&r)!=nil||r["ok"]!=true||!strings.Contains(r["result"].(string),"ChatGPT"){t.Fatal(out.String())}
}
