package main

import (
 "encoding/json"
 "math"
 "reflect"
 "strings"
 "testing"
)
func gridTestRecipe(t *testing.T,raw string) M {
 t.Helper();var s M;if e:=json.Unmarshal([]byte(raw),&s);e!=nil{t.Fatal(e)};return s
}
func TestPolygonGridR31Rectangle(t *testing.T){
 s:=gridTestRecipe(t,`{"kind":"ceiling_polygon_grid","boundary":[[0,0],[2500,0],[2500,3100],[0,3100]],"module_x":600,"module_y":600}`)
 got,e:=polygonGrid(s);if e!=nil{t.Fatal(e)}
 want,e:=balancedGrid(M{"kind":"ceiling_grid","start":xy(0,0),"end":xy(2500,3100),"module_x":600.0,"module_y":600.0})
 if e!=nil||!reflect.DeepEqual(got,want){t.Fatal(got,want,e)}
}
func TestPolygonGridR31Clipping(t *testing.T){
 for _,tc:=range []struct{name,outer,holes string}{
  {"L","[[0,0],[6000,0],[6000,3000],[3000,3000],[3000,6000],[0,6000]]","[]"},
  {"U","[[0,0],[6000,0],[6000,6000],[4000,6000],[4000,2000],[2000,2000],[2000,6000],[0,6000]]","[]"},
  {"hole","[[0,0],[6000,0],[6000,6000],[0,6000]]","[[[1800,1800],[4200,1800],[4200,4200],[1800,4200]]]"},
  {"two holes","[[0,0],[6000,0],[6000,6000],[0,6000]]","[[[500,500],[1000,500],[1000,1000],[500,1000]],[[3000,3000],[4500,3000],[4000,4000]]]"},
  {"sloped","[[0,0],[6000,0],[3000,6000]]","[]"},
  {"reverse","[[0,6000],[6000,6000],[6000,0],[0,0]]","[[[1800,4200],[4200,4200],[4200,1800],[1800,1800]]]"},
 }{t.Run(tc.name,func(t *testing.T){
  s:=gridTestRecipe(t,`{"kind":"ceiling_polygon_grid","boundary":`+tc.outer+`,"holes":`+tc.holes+`,"module_x":600,"module_y":600}`)
  got,e:=polygonGrid(s);if e!=nil||len(got)<5{t.Fatal(got,e)}
  r,_:=readGridRing(s["boundary"]);rings:=[]gridRing{r}
  for _,h:=range s["holes"].([]any){r,_:=readGridRing(h);rings=append(rings,r)}
  for _,g:=range got[len(rings):]{
   a,_:=point(g["start"]);b,_:=point(g["end"])
   if gridDist(a,b)<=gridTolerance||a[0]!=b[0]&&a[1]!=b[1]{t.Fatal(g)}
   for i:=1;i<20;i++{f:=float64(i)/20;p:=gridPoint{a[0]+f*(b[0]-a[0]),a[1]+f*(b[1]-a[1])}
    if gridLocation(rings[0],p,gridTolerance)<0{t.Fatal("outside",g,p)}
    for _,h:=range rings[1:]{if gridLocation(h,p,gridTolerance)>0{t.Fatal("hole crossed",g,p)}}
   }
  }
  if tc.name=="hole"{
   var length float64
   for _,g:=range got[2:]{a,_:=point(g["start"]);b,_:=point(g["end"]);if a[0]==3000&&b[0]==3000{length+=gridDist(a,b)};if a[0]==1800&&b[0]==1800&&a[1]>=1800&&b[1]<=4200{t.Fatal("hole boundary duplicate")}}
   if math.Abs(length-3600)>1e-8{t.Fatal("center length",length)}
  }
 })}
}
func TestPolygonGridR31Reject(t *testing.T){
 for _,tc:=range []struct{outer,holes,module string}{
  {"[[0,0],[6000,6000],[0,6000],[6000,0]]","[]","600"},
  {"[[0,0],[6000,0],[6000,6000],[0,6000],[0,0]]","[]","600"},
  {"[[0,0],[6000,0],[3000,0],[6000,6000],[0,6000]]","[]","600"},
  {"[[0,0],[6000,0],[6000,6000],[0,6000]]","[[[0,100],[200,100],[200,200],[0,200]]]","600"},
  {"[[0,0],[6000,0],[6000,6000],[0,6000]]","[[[100,100],[4000,100],[4000,4000],[100,4000]],[[200,200],[300,200],[300,300],[200,300]]]","600"},
  {"[[0,0],[6000,0],[6000,6000],[0,6000]]","[[[100,100],[3000,100],[3000,3000],[100,3000]],[[2000,2000],[4000,2000],[4000,4000],[2000,4000]]]","600"},
  {"[[0,0],[6000,0],[6000,6000],[0,6000]]","[[[7000,100],[8000,100],[8000,200],[7000,200]]]","600"},
  {"[[0,0],[6000,0],[6000,6000],[0,6000]]","[]","0"},
  {"[[0,0],[6000,0],[6000,6000],[0,6000]]","[]","10"},
 }{t.Run(tc.outer+tc.holes+tc.module,func(t *testing.T){s:=gridTestRecipe(t,`{"kind":"ceiling_polygon_grid","boundary":`+tc.outer+`,"holes":`+tc.holes+`,"module_x":`+tc.module+`,"module_y":600}`);if _,e:=polygonGrid(s);e==nil{t.Fatal("invalid accepted",s)}})}
}
func TestPolygonGridR31BudgetAndOffset(t *testing.T){
 s:=gridTestRecipe(t,`{"kind":"ceiling_polygon_grid","boundary":[[0,0],[300000,0],[300000,300000],[0,300000]],"module_x":600,"module_y":600}`)
 if _,e:=polygonGrid(s);e==nil{t.Fatal("budget")}
 s=gridTestRecipe(t,`{"kind":"ceiling_polygon_grid","boundary":[[999990000,999990000],[999996000,999990000],[999996000,999996000],[999990000,999996000]],"module_x":600,"module_y":600}`)
 got,e:=polygonGrid(s);if e!=nil||len(got)!=19{t.Fatal(got,e)}
}
func TestPolygonGridR31Routes(t *testing.T){
 q:="Vẽ lưới trần nổi đa giác (0,0) (6000,0) (6000,6000) (0,6000) lỗ (1800,1800) (4200,1800) (4200,4200) (1800,4200) ô 600x600"
 p,e:=nativeOfflinePlan(q);if e!=nil{t.Fatal(e)}
 for _,g:=range p["shapes"].([]any){if g.(M)["role"]!="ceiling_grid"{t.Fatal(g)}}
 if _,e:=nativeOfflinePlan(q+" thêm cửa");e==nil{t.Fatal("extra accepted")}
 if _,e:=offlinePlan(q);e==nil{t.Fatal("legacy widened")}
 if strings.Contains(plannerPrompt(4), "ceiling_polygon_grid")||!strings.Contains(plannerPrompt(4,true),"ceiling_polygon_grid"){t.Fatal("schema isolation")}
}
