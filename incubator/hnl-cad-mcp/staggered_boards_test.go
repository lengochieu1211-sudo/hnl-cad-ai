package main

import(
 "math"
 "reflect"
 "strings"
 "testing"
)

func TestStaggeredBoardR32Rectangle(t *testing.T){
 s:=gridTestRecipe(t,`{"kind":"ceiling_board_stagger","boundary":[[0,0],[6000,0],[6000,4800],[0,4800]],"module_x":2400,"module_y":1200}`)
 got,e:=polygonGrid(s);if e!=nil{t.Fatal(e)}
 if len(got)!=14{t.Fatal("expected outline + 3 horizontal + 10 vertical",len(got))}
 rows:=[][]float64{{},{},{},{}}
 h:=0
 for _,g:=range got[1:]{
  a,_:=point(g["start"]);b,_:=point(g["end"])
  if a[1]==b[1]{h++;if a[0]!=0||b[0]!=6000{t.Fatal(g)};continue}
  if a[0]!=b[0]||b[1]-a[1]!=1200{t.Fatal(g)}
  row:=int(a[1]/1200);rows[row]=append(rows[row],a[0])
 }
 want:=[][]float64{{1800,4200},{600,3000,5400},{1800,4200},{600,3000,5400}}
 if h!=3||!reflect.DeepEqual(rows,want){t.Fatal(rows,h)}
}
func TestStaggeredBoardR32Clipping(t *testing.T){
 for _,tc:=range []struct{name,outer,holes string}{
  {"L",`[[0,0],[6000,0],[6000,3000],[3000,3000],[3000,6000],[0,6000]]`,`[]`},
  {"U",`[[0,0],[6000,0],[6000,6000],[4200,6000],[4200,2400],[1800,2400],[1800,6000],[0,6000]]`,`[]`},
  {"hole",`[[0,0],[6000,0],[6000,4800],[0,4800]]`,`[[[2400,1800],[3600,1800],[3600,3000],[2400,3000]]]`},
  {"slope",`[[0,0],[6000,0],[4800,4800],[1000,4200]]`,`[]`},
 }{t.Run(tc.name,func(t *testing.T){
  s:=gridTestRecipe(t,`{"kind":"ceiling_board_stagger","boundary":`+tc.outer+`,"holes":`+tc.holes+`,"module_x":2400,"module_y":1200}`)
  got,e:=polygonGrid(s);if e!=nil{t.Fatal(e)}
  r,_:=readGridRing(s["boundary"]);rings:=[]gridRing{r}
  for _,h:=range s["holes"].([]any){r,_:=readGridRing(h);rings=append(rings,r)}
  seen:=map[[4]float64]bool{}
  for _,g:=range got[len(rings):]{
   a,_:=point(g["start"]);b,_:=point(g["end"])
   key:=[4]float64{a[0],a[1],b[0],b[1]};if seen[key]||gridDist(a,b)<=gridTolerance{t.Fatal("duplicate/zero",g)};seen[key]=true
   if a[0]!=b[0]&&a[1]!=b[1]{t.Fatal("not orthogonal",g)}
   if a[0]==b[0]&&b[1]-a[1]>1200+gridTolerance{t.Fatal("cross-row",g)}
   for i:=1;i<100;i++{
    f:=float64(i)/100;p:=gridPoint{a[0]+f*(b[0]-a[0]),a[1]+f*(b[1]-a[1])}
    if gridLocation(rings[0],p,gridTolerance)<0{t.Fatal("outside",g,p)}
    for _,h:=range rings[1:]{if gridLocation(h,p,gridTolerance)>0{t.Fatal("hole crossed",g,p)}}
   }
  }
  if tc.name=="hole"{
   // x=3000 only in odd rows. The hole removes the top half of row 1.
   found:=false
   for _,g:=range got[2:]{a,_:=point(g["start"]);b,_:=point(g["end"]);if a==[2]float64{3000,1200}&&b==[2]float64{3000,1800}{found=true}}
   if !found{t.Fatal("missing clipped seam")}
  }
 })}
}
func TestStaggeredBoardR32SmallAndReverse(t *testing.T){
 s:=gridTestRecipe(t,`{"kind":"ceiling_board_stagger","boundary":[[0,0],[2000,0],[2000,2400],[0,2400]],"module_x":2400,"module_y":1200}`)
 got,e:=polygonGrid(s);if e!=nil||len(got)!=2{t.Fatal(got,e)}
 a,_:=point(got[1]["start"]);b,_:=point(got[1]["end"]);if a!=[2]float64{0,1200}||b!=[2]float64{2000,1200}{t.Fatal(got)}
 s=gridTestRecipe(t,`{"kind":"ceiling_board_stagger","boundary":[[0,4800],[6000,4800],[6000,0],[0,0]],"module_x":2400,"module_y":1200}`)
 got,e=polygonGrid(s);if e!=nil||len(got)!=14{t.Fatal(got,e)}
 a,_=point(got[4]["start"]);if a!=[2]float64{1800,0}{t.Fatal("world origin phase",a)}
}
func TestStaggeredBoardR32Reject(t *testing.T){
 for _,raw:=range []string{
  `{"kind":"ceiling_board_stagger","boundary":[[0,0],[6000,6000],[6000,0],[0,6000]],"module_x":2400,"module_y":1200}`,
  `{"kind":"ceiling_board_stagger","boundary":[[0,0],[6000,0],[6000,6000],[0,6000]],"holes":[[[0,100],[200,100],[200,200],[0,200]]],"module_x":2400,"module_y":1200}`,
  `{"kind":"ceiling_board_stagger","boundary":[[0,0],[300000,0],[300000,300000],[0,300000]],"module_x":2400,"module_y":1200}`,
  `{"kind":"ceiling_board_stagger","boundary":[[0,0],[6000,0],[6000,4800],[0,4800]],"module_x":-2400,"module_y":1200}`,
 }{t.Run(raw,func(t *testing.T){if _,e:=polygonGrid(gridTestRecipe(t,raw));e==nil{t.Fatal("invalid accepted")}})}
}
func TestStaggeredBoardR32Routes(t *testing.T){
 q:="Chia tấm trần chìm đa giác (0,0) (6000,0) (6000,4800) (0,4800) tấm 2400x1200"
 p,e:=nativeOfflinePlan(q);if e!=nil{t.Fatal(e)}
 if len(p["shapes"].([]any))!=14||!strings.Contains(p["summary"].(string),"Chưa có polygon"){t.Fatal(p)}
 for _,g:=range p["shapes"].([]any){if g.(M)["role"]!="ceiling_board"{t.Fatal(g)}}
 for _,q:=range []string{q+" thêm cửa",strings.Replace(q," tấm 2400x1200"," ô 2400x1200",1)}{if _,e:=nativeOfflinePlan(q);e==nil{t.Fatal("invalid syntax accepted")}}
 if _,e:=offlinePlan(q);e==nil{t.Fatal("legacy widened")}
 s:=gridTestRecipe(t,`{"kind":"ceiling_board_stagger","boundary":[[0,0],[6000,0],[6000,4800],[0,4800]],"module_x":2400,"module_y":1200}`)
 plan:=M{"shapes":[]any{s},"summary":"Thử mạch tấm"}
 p,e=normalizeAIPlan(plan,"",true);if e!=nil||!strings.Contains(p["summary"].(string),staggeredBoardNotice){t.Fatal(p,e)}
 if strings.Contains(plannerPrompt(4),"ceiling_board_stagger")||!strings.Contains(plannerPrompt(4,true),"ceiling_board_stagger"){t.Fatal("schema isolation")}
 if !strings.Contains(string(paletteSource),"HNL-AI-CEILING-BOARD"){t.Fatal("native layer mapping")}
}
func TestStaggeredBoardR32Translated(t *testing.T){
 s:=gridTestRecipe(t,`{"kind":"ceiling_board_stagger","boundary":[[999990000,999990000],[999996000,999990000],[999996000,999994800],[999990000,999994800]],"module_x":2400,"module_y":1200}`)
 got,e:=polygonGrid(s);if e!=nil||len(got)!=14{t.Fatal(got,e)}
 a,_:=point(got[4]["start"]);if math.Abs(a[0]-999991800)>gridTolerance||math.Abs(a[1]-999990000)>gridTolerance{t.Fatal(a)}
}
