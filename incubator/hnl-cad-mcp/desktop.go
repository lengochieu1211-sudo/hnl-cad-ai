package main

import(
 "bytes"
 "encoding/json"
 "errors"
 "fmt"
 "io"
 "os"
 "os/exec"
 "path/filepath"
 "runtime"
 "strings"
)

// Do not read tokens, browser sessions, client logs or arbitrary profile paths.
func desktopConfigStatus(path, exe string) string {
 if !filepath.IsAbs(path)||!filepath.IsAbs(exe){return "không xác định thư mục"}
 f,e:=os.Open(path);if os.IsNotExist(e){return "chưa có cấu hình"};if e!=nil{return "không đọc được cấu hình"};defer f.Close()
 st,e:=f.Stat();if e!=nil||!st.Mode().IsRegular()||st.Size()>1048576{return "cấu hình không hợp lệ hoặc quá lớn"}
 b,e:=io.ReadAll(io.LimitReader(f,1048577));if e!=nil||len(b)>1048576{return "cấu hình không hợp lệ hoặc quá lớn"}
 var root M;if json.Unmarshal(bytes.TrimPrefix(b,[]byte{0xef,0xbb,0xbf}),&root)!=nil||root==nil{return "JSON không hợp lệ"}
 raw,has:=root["mcpServers"];if !has{return "chưa có hnl_cad"};servers,ok:=raw.(M);if !ok||servers==nil{return "mcpServers không hợp lệ"}
 old,has:=servers["hnl_cad"];if !has{return "chưa có hnl_cad"}
 want,_:=json.Marshal(M{"command":exe,"args":[]string{"--mcp"}});actual,e:=json.Marshal(old)
 if e!=nil||!bytes.Equal(want,actual){return "hnl_cad khác cấu hình chuẩn; giữ nguyên"}
 return "đúng cấu hình hnl_cad; chưa xác minh client"
}
func desktopStatus() string {
 if runtime.GOOS!="windows"{return "MCP Desktop: cần Windows. ChatGPT / Claude client chưa được kiểm tra."}
 app:=installDir();exe:=filepath.Join(app,"HNL-CAD-MCP.exe")
 if !filepath.IsAbs(app){return "MCP Desktop: không xác định thư mục cài. ChatGPT / Claude chưa được kiểm tra."}
 claude:="không xác định thư mục";if a:=os.Getenv("APPDATA");filepath.IsAbs(a){claude=desktopConfigStatus(filepath.Join(a,"Claude","claude_desktop_config.json"),exe)}
 plugin:="chưa có gói";if st,e:=os.Stat(filepath.Join(app,"Desktop","HNL-ChatGPT-Desktop-TEST.zip"));e==nil&&st.Mode().IsRegular(){plugin="có gói TEST; cần kích hoạt được hỗ trợ"}
 return fmt.Sprintf("Claude Desktop: %s.\nChatGPT Desktop: %s.\nMCP: cad_info, cad_layers, cad_draw, cad_measure_layer, cad_query_entities.\nCodex local: cấu hình tùy chọn riêng.\nChưa xác minh ứng dụng AI thực tế. Mở kết nối để xem cách thử.",claude,plugin)
}

// Bundled plugin entry point only forwards stdio to the current installed
// engine. Uninstalling the engine disables forwarding; no independent CAD host,
// shell, arbitrary path, public listener or credentials.
func forwardDesktopMCP() error {
 if runtime.GOOS!="windows"{return errors.New("HNL Desktop MCP requires Windows")}
 base:=os.Getenv("LOCALAPPDATA");if !filepath.IsAbs(base){return errors.New("HNL installation path unavailable")}
 dest:=filepath.Join(installDir(),"HNL-CAD-MCP.exe")
 here,e:=os.Executable();if e!=nil{return errors.New("Cannot identify launcher")}
 if strings.EqualFold(filepath.Clean(here),filepath.Clean(dest)){return errors.New("Use --mcp on installed engine")}
 st,e:=os.Stat(dest);if e!=nil||!st.Mode().IsRegular(){return errors.New("Install HNL CAD MCP Pro FULL first")}
 own,e:=os.Stat(here);if e!=nil||os.SameFile(own,st){return errors.New("Invalid desktop launcher")}
 cmd:=exec.Command(dest,"--mcp");cmd.Stdin=os.Stdin;cmd.Stdout=os.Stdout;cmd.Stderr=os.Stderr
 return cmd.Run()
}
