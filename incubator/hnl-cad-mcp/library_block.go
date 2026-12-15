package main
import("encoding/json";"errors";"fmt";"math";"os";"path/filepath";"regexp";"strconv";"strings";"io")
func libraryIDs()[]string{return []string{"toilet1","toilet2","toilet3","lavabo1","lavabo2","lavabo3","breakline","frame_a1"}}
func libraryID(id string)bool{for _,v:=range libraryIDs(){if v==id{return true}};return false}
func libraryFile()string{exe,e:=os.Executable();if e!=nil{return ""};return filepath.Join(filepath.Dir(exe),"library-r42","catalog.json")}
func libraryAvailable()bool{_,e:=loadLibrary(libraryFile());return e==nil}
func loadLibrary(file string)(map[string][][][]float64,error){
 f,e:=os.Open(file);if e!=nil{return nil,errors.New("Chưa cài thư viện mẫu HNL R42; dùng bộ cài đầy đủ riêng.")}
 defer f.Close();b,e:=io.ReadAll(io.LimitReader(f,262145));if e!=nil||len(b)>262144{return nil,errors.New("Thư viện mẫu vượt giới hạn.")}
 var lib map[string][][][]float64;if json.Unmarshal(b,&lib)!=nil||len(lib)!=len(libraryIDs()){return nil,errors.New("Danh mục thư viện không hợp lệ.")}
 for _,id:=range libraryIDs(){paths:=lib[id];n:=0;if len(paths)<1||len(paths)>160{return nil,errors.New("Thiếu block mẫu "+id)}
 for _,p:=range paths{n+=len(p);if len(p)<2||len(p)>500||n>5000{return nil,errors.New("Block mẫu vượt ngân sách.")};for i,v:=range p{if len(v)!=2{return nil,errors.New("Điểm mẫu lỗi")};for _,x:=range v{if math.IsNaN(x)||math.IsInf(x,0)||math.Abs(x)>10000{return nil,errors.New("Tọa độ mẫu lỗi")}};if i>0&&v[0]==p[i-1][0]&&v[1]==p[i-1][1]{return nil,errors.New("Điểm mẫu trùng liên tiếp")}}}}
 return lib,nil
}
func libraryRecipe(s M)(M,error){lib,e:=loadLibrary(libraryFile());if e!=nil{return nil,e};return libraryPlacement(s,lib)}
func libraryPlacement(s M,lib map[string][][][]float64)(M,error){
 id,b:=s["id"].(string);p,c:=point(s["position"]);r,d:=num(s["rotation"]);k,e:=num(s["scale"])
 if !b||!c||!d||!e||!libraryID(id)||r<0||r>=360||(k!=1&&k!=0.001)||!only(s,"kind","id","position","rotation","scale"){return nil,errors.New("Tham số block mẫu không hợp lệ.")}
 paths:=lib[id];if len(paths)==0{return nil,errors.New("Thiếu block mẫu.")}
 a:=r*math.Pi/180;for _,path:=range paths{for _,v:=range path{x:=p[0]+k*(v[0]*math.Cos(a)-v[1]*math.Sin(a));y:=p[1]+k*(v[0]*math.Sin(a)+v[1]*math.Cos(a));if math.Abs(x)>1e9||math.Abs(y)>1e9{return nil,errors.New("Block vượt biên.")}}}
 return M{"kind":"library_block","id":id,"position":xy(p[0],p[1]),"rotation":r,"scale":k,"paths":paths},nil
}
var libCommand=regexp.MustCompile(`^(?:chèn block (toilet[123]|lavabo[123]|breakline|frame_a1)|vẽ (bồn cầu|lavabo)) tại \(([+-]?[0-9]+(?:\.[0-9]+)?), *([+-]?[0-9]+(?:\.[0-9]+)?)\)(?: góc ([0-9]+(?:\.[0-9]+)?))?$`)
func libraryOffline(prompt string,units int)(M,bool,error){
 q:=strings.Join(strings.Fields(strings.ToLower(prompt))," ");m:=libCommand.FindStringSubmatch(q);if m==nil{return nil,false,nil}
 if units!=4&&units!=6{return nil,true,errors.New("Block mẫu cần đơn vị mm hoặc m.")}
 id:=m[1];if id==""{id="toilet1";if m[2]=="lavabo"{id="lavabo2"}}
 x,_:=strconv.ParseFloat(m[3],64);y,_:=strconv.ParseFloat(m[4],64);r:=0.;if m[5]!=""{r,_=strconv.ParseFloat(m[5],64)};k:=1.;if units==6{k=.001}
 p,e:=expandNativePlan(M{"shapes":[]any{M{"kind":"library_block","id":id,"position":xy(x,y),"rotation":r,"scale":k}}});if e==nil{p["summary"]=fmt.Sprintf("Dùng block mẫu %s từ thư viện HNL; hình học tĩnh, kiểm tra vị trí trước khi vẽ.",id)};return p,true,e
}

// Deterministic schematic fixture locations, only in existing known-size presets.
func sampleAt(id string,x,y,angle float64)M{return M{"kind":"library_block","id":id,"position":xy(x,y),"rotation":angle,"scale":1.0}}
func houseWCFixtures(left,right,top float64)[]any{return []any{sampleAt("toilet1",right-450,top-80,90),sampleAt("lavabo2",left+350,top-80,0)}}
func officeWCFixtures(right,bottom float64)[]any{return []any{sampleAt("toilet1",right-100,bottom+600,0),sampleAt("lavabo2",right-100,bottom+1500,270)}}
