package main

import (
 "errors"
 "math"
 "regexp"
 "sort"
 "strconv"
 "strings"
)

// R31: straight-edge simple WCS polygon, optional disjoint interior holes.
// All predicates run in a local coordinate frame for numerical stability.
type gridPoint = [2]float64
type gridRing []gridPoint
const gridTolerance = 1e-6 // native drawing units; reject near-degenerate edges
func gridDist(a,b gridPoint) float64 { return math.Hypot(b[0]-a[0],b[1]-a[1]) }
func gridSide(a,b,p gridPoint) float64 { return ((b[0]-a[0])*(p[1]-a[1])-(b[1]-a[1])*(p[0]-a[0]))/gridDist(a,b) }
func gridOn(a,b,p gridPoint,eps float64) bool {
 return math.Abs(gridSide(a,b,p))<=eps && p[0]>=math.Min(a[0],b[0])-eps && p[0]<=math.Max(a[0],b[0])+eps && p[1]>=math.Min(a[1],b[1])-eps && p[1]<=math.Max(a[1],b[1])+eps
}
func gridTouch(a,b,c,d gridPoint,eps float64) bool {
 if gridOn(a,b,c,eps)||gridOn(a,b,d,eps)||gridOn(c,d,a,eps)||gridOn(c,d,b,eps){return true}
 x,y,z,w:=gridSide(a,b,c),gridSide(a,b,d),gridSide(c,d,a),gridSide(c,d,b)
 return ((x>eps&&y< -eps)||(y>eps&&x< -eps))&&((z>eps&&w< -eps)||(w>eps&&z< -eps))
}
// -1 outside, 0 on boundary, 1 inside. Winding direction independent.
func gridLocation(r gridRing,p gridPoint,eps float64) int {
 inside:=false
 for i,a:=range r {
  b:=r[(i+1)%len(r)]
  if gridOn(a,b,p,eps){return 0}
  if (a[1]>p[1])!=(b[1]>p[1]) && p[0]<a[0]+(p[1]-a[1])*(b[0]-a[0])/(b[1]-a[1]) {inside=!inside}
 }
 if inside{return 1};return -1
}
func readGridRing(v any)(gridRing,error){
 raw,ok:=v.([]any);if !ok||len(raw)<3||len(raw)>128{return nil,errors.New("Biên cần 3–128 đỉnh, không lặp đỉnh đầu ở cuối")}
 r:=make(gridRing,len(raw))
 for i,v:=range raw{p,ok:=point(v);if !ok{return nil,errors.New("Tọa độ biên không hợp lệ")};r[i]=p}
 return r,nil
}
func checkGridRing(r gridRing,eps float64)error{
 area:=0.0
 for i,a:=range r{
  b:=r[(i+1)%len(r)]
  if gridDist(a,b)<=eps{return errors.New("Đỉnh trùng hoặc cạnh quá ngắn")}
  area+=(a[0]-r[0][0])*(b[1]-r[0][1])-(a[1]-r[0][1])*(b[0]-r[0][0])
 }
 for i,a:=range r{
  b,c:=r[(i+1)%len(r)],r[(i+2)%len(r)]
  if gridOn(a,b,c,eps)||gridOn(b,c,a,eps){return errors.New("Cạnh liền kề chồng lấn")}
  for j:=i+1;j<len(r);j++{
   if j==i+1||(i==0&&j==len(r)-1){continue}
   if gridTouch(a,b,r[j],r[(j+1)%len(r)],eps){return errors.New("Biên tự cắt hoặc tự chạm")}
  }
 }
 if math.Abs(area)<=eps*eps*2{return errors.New("Biên không có diện tích")}
 return nil
}
func ringsTouch(a,b gridRing,eps float64)bool{
 for i,p:=range a{for j,q:=range b{if gridTouch(p,a[(i+1)%len(a)],q,b[(j+1)%len(b)],eps){return true}}}
 return false
}
// Break every scanline at all boundary intersections (including collinear
// boundary endpoints); emit only open intervals whose midpoint is in material.
// No tangent zero-length segments and no coincident boundary duplicates.
func gridIntervals(rings []gridRing,axis int,value,eps float64)([][2]float64,error){
 other:=1-axis
 var cuts []float64
 for _,r:=range rings{for i,a:=range r{
  b:=r[(i+1)%len(r)]
  if math.Abs(a[axis]-value)<=eps{cuts=append(cuts,a[other])}
  if math.Abs(b[axis]-value)<=eps{cuts=append(cuts,b[other])}
  if (a[axis]<value&&b[axis]>value)||(b[axis]<value&&a[axis]>value){
   cuts=append(cuts,a[other]+(value-a[axis])/(b[axis]-a[axis])*(b[other]-a[other]))
  }
 }}
 sort.Float64s(cuts)
 unique:=cuts[:0]
 for _,x:=range cuts{if len(unique)==0||x-unique[len(unique)-1]>eps{unique=append(unique,x)}}
 var out [][2]float64
 for i:=1;i<len(unique);i++{
  a,b:=unique[i-1],unique[i];if b-a<=2*eps{continue}
  var p gridPoint;p[axis]=value;p[other]=a+(b-a)/2
  if gridLocation(rings[0],p,eps)!=1{continue}
  valid:=true
  for _,r:=range rings[1:]{if gridLocation(r,p,eps)!= -1{valid=false;break}}
  if valid{
   // Merge intervals separated solely by a tangent point, but do not bridge a hole.
   if len(out)>0&&out[len(out)-1][1]==a{out[len(out)-1][1]=b}else{out=append(out,[2]float64{a,b})}
  }
 }
 return out,nil
}
func polygonGrid(s M)([]M,error){
 if !only(s,"kind","boundary","holes","module_x","module_y"){return nil,errors.New("Trường lưới đa giác không hỗ trợ")}
 outer,e:=readGridRing(s["boundary"]);if e!=nil{return nil,e}
 mx,ok:=num(s["module_x"]);my,ok2:=num(s["module_y"])
 if !ok||!ok2||mx<=0||my<=0{return nil,errors.New("Kích thước ô không hợp lệ")}
 rings:=[]gridRing{outer};total:=len(outer)
 if v,exists:=s["holes"];exists{
  holes,ok:=v.([]any);if !ok||len(holes)>8{return nil,errors.New("Tối đa 8 lỗ mở")}
  for _,h:=range holes{r,e:=readGridRing(h);if e!=nil{return nil,e};total+=len(r);if total>512{return nil,errors.New("Tối đa 512 đỉnh tổng cộng")};rings=append(rings,r)}
 }
 origin:=outer[0]
 lo,hi:=gridPoint{0,0},gridPoint{0,0}
 for j,r:=range rings{for i,p:=range r{r[i]=gridPoint{p[0]-origin[0],p[1]-origin[1]};if j==0{for k:=0;k<2;k++{lo[k]=math.Min(lo[k],r[i][k]);hi[k]=math.Max(hi[k],r[i][k])}}}}
 eps:=math.Max(gridTolerance,math.Max(hi[0]-lo[0],hi[1]-lo[1])*1e-12)
 if mx<=2*eps||my<=2*eps{return nil,errors.New("Ô lưới quá nhỏ so với dung sai")}
 for j,r:=range rings{
  if e:=checkGridRing(r,eps);e!=nil{return nil,e}
  if j==0{continue}
  if gridLocation(outer,r[0],eps)!=1||ringsTouch(outer,r,eps){return nil,errors.New("Lỗ phải nằm hoàn toàn trong biên, không chạm biên")}
  for _,prior:=range rings[1:j]{if ringsTouch(prior,r,eps)||gridLocation(prior,r[0],eps)!= -1||gridLocation(r,prior[0],eps)!= -1{return nil,errors.New("Lỗ mở chồng lấn, lồng nhau hoặc tiếp xúc")}}
 }
 xs,e:=gridAxis(lo[0],hi[0],mx);if e!=nil{return nil,e}
 ys,e:=gridAxis(lo[1],hi[1],my);if e!=nil{return nil,e}
 world:=func(p gridPoint)[]any{return xy(p[0]+origin[0],p[1]+origin[1])}
 out:=make([]M,0)
 for _,r:=range rings{pts:=make([]any,len(r));for i,p:=range r{pts[i]=world(p)};out=append(out,M{"kind":"polyline","points":pts,"closed":true})}
 if s["kind"]=="ceiling_board_stagger"{return staggeredSeams(rings,origin,lo,hi,xs,ys,mx,eps,out)}
 for axis,values:=range [][]float64{xs,ys}{
  for _,v:=range values{
   intervals,e:=gridIntervals(rings,axis,v,eps);if e!=nil{return nil,e}
   for _,iv:=range intervals{
    a,b:=gridPoint{},gridPoint{};a[axis],b[axis]=v,v;a[1-axis],b[1-axis]=iv[0],iv[1]
    if len(out)>=512{return nil,errors.New("Lưới đa giác vượt 512 đối tượng; chia vùng")}
    out=append(out,M{"kind":"line","start":world(a),"end":world(b)})
   }
  }
 }
 return out,nil
}

var polygonPointRule=regexp.MustCompile("^"+offlinePoint)
var polygonModuleRule=regexp.MustCompile("^"+offlineNum+"\\s*[x×]\\s*"+offlineNum+"$")
func parsePolygonGrid(line string)(M,bool,error){
 prefix,delimiter,kind:="lưới trần nổi đa giác "," ô ","ceiling_polygon_grid"
 line=strings.TrimPrefix(line,"vẽ ")
 if strings.HasPrefix(line,"chia tấm trần chìm đa giác "){prefix,delimiter,kind="chia tấm trần chìm đa giác "," tấm ","ceiling_board_stagger"}
 if !strings.HasPrefix(line,prefix){return nil,false,nil}
 body:=strings.TrimPrefix(line,prefix)
 parts:=strings.Split(body,delimiter)
 if len(parts)!=2{return nil,true,errors.New("Cú pháp: Vẽ lưới trần nổi đa giác (x,y) ... lỗ (x,y) ... ô 600x600")}
 modules:=polygonModuleRule.FindStringSubmatch(parts[1]);if modules==nil{return nil,true,errors.New("Kích thước ô không hợp lệ")}
 mx,e:=strconv.ParseFloat(modules[1],64);if e!=nil{return nil,true,e};my,e:=strconv.ParseFloat(modules[2],64);if e!=nil{return nil,true,e}
 var rings []any
 for _,raw:=range strings.Split(parts[0]," lỗ "){
  var pts []any
  rest:=strings.TrimSpace(raw)
  for rest!=""{
   match:=polygonPointRule.FindStringSubmatch(rest);if match==nil{return nil,true,errors.New("Nhập các đỉnh (x,y) theo thứ tự quanh biên")}
   x,e:=strconv.ParseFloat(match[1],64);if e!=nil{return nil,true,e};y,e:=strconv.ParseFloat(match[2],64);if e!=nil{return nil,true,e}
   pts=append(pts,xy(x,y));if len(pts)>128{return nil,true,errors.New("Quá nhiều đỉnh")}
   rest=strings.TrimSpace(rest[len(match[0]):])
  }
  rings=append(rings,pts);if len(rings)>9{return nil,true,errors.New("Tối đa 8 lỗ")}
 }
 return M{"kind":kind,"boundary":rings[0],"holes":rings[1:],"module_x":mx,"module_y":my},true,nil
}
