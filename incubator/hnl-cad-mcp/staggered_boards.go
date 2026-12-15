package main

import (
 "errors"
 "math"
)

// Board seams only: X is sheet length, Y is row width. Adjacent rows
// differ by half a sheet length. Boundary/holes are validated by polygonGrid.
// Horizontal seams are shared by rows and drawn once; vertical seams stop
// at row boundaries. No sheet procurement or framing claims.
const staggeredBoardNotice = "R32: sơ đồ mạch tấm trần chìm so le 1/2 chiều dài tấm theo X, các hàng theo Y. Cân hàng theo khung bao; có thể còn tấm biên nhỏ ở hàng lệch, góc lõm và lỗ mở. Chưa có polygon từng tấm, khung xương, ty treo, tối ưu cắt tấm hoặc số lượng mua."

func staggeredSeams(rings []gridRing,origin,lo,hi gridPoint,xs,ys []float64,mx,eps float64,out []M)([]M,error){
 world:=func(p gridPoint)[]any{return xy(p[0]+origin[0],p[1]+origin[1])}
 add:=func(a,b gridPoint)error{
  if gridDist(a,b)<=2*eps{return nil}
  if len(out)>=512{return errors.New("Mạch tấm vượt 512 đối tượng; chia vùng trần")}
  out=append(out,M{"kind":"line","start":world(a),"end":world(b)})
  return nil
 }
 for _,y:=range ys{
  iv,e:=gridIntervals(rings,1,y,eps);if e!=nil{return nil,e}
  for _,v:=range iv{if e:=add(gridPoint{v[0],y},gridPoint{v[1],y});e!=nil{return nil,e}}
 }
 // If the bounding width fits one full board, there is no longitudinal
 // seam to stagger. Otherwise derive the alternate phase from centered X.
 if len(xs)==0{return out,nil}
 phase:=[2][]float64{xs,nil}
 // Calculate positions from a fixed origin (not iterative addition).
 start:=xs[0]-mx/2
 if start<=lo[0]+eps{start+=mx}
 for i:=0;i<=510;i++{
  x:=start+float64(i)*mx
  if x>=hi[0]-eps{break}
  if x>lo[0]+eps{phase[1]=append(phase[1],x)}
 }
 // Each vertical scanline is clipped once for its phase; row intersection
 // is then just interval clipping. Bound intermediate work by phase size.
 type scan struct{x float64; intervals [][2]float64}
 var scans [2][]scan
 for parity,positions:=range phase{
  for _,x:=range positions{
   iv,e:=gridIntervals(rings,0,x,eps);if e!=nil{return nil,e}
   scans[parity]=append(scans[parity],scan{x,iv})
  }
 }
 edges:=make([]float64,0,len(ys)+2);edges=append(edges,lo[1]);edges=append(edges,ys...);edges=append(edges,hi[1])
 // Limit work even for extremely fragmented concave polygons with holes.
 work:=0
 for row:=0;row+1<len(edges);row++{
  for _,s:=range scans[row%2]{
   for _,v:=range s.intervals{
    work++;if work>500000{return nil,errors.New("Mạch tấm quá phức tạp; chia vùng trần")}
    a,b:=math.Max(v[0],edges[row]),math.Min(v[1],edges[row+1])
    if b-a<=2*eps{continue}
    if e:=add(gridPoint{s.x,a},gridPoint{s.x,b});e!=nil{return nil,e}
   }
  }
 }
 return out,nil
}
