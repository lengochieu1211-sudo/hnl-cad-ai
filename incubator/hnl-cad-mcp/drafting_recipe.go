package main

import (
 "errors"
 "math"
 "strings"
)
func validNativeDim(s M)bool{
 a,b:=point(s["start"]);z,c:=point(s["end"]);p,d:=point(s["position"])
 if !b||!c||!d||a==z||!only(s,"kind","start","end","position"){return false}
 dx,dy:=z[0]-a[0],z[1]-a[1];return math.Abs((p[0]-a[0])*dy-(p[1]-a[1])*dx)/math.Hypot(dx,dy)>1e-8
}
// Center modules: if the remainder would leave narrow edge panels, replace
// one full module with two balanced edge panels of at least half a module.
func gridAxis(lo,hi,module float64)([]float64,error){
 span:=hi-lo
 if math.IsNaN(span)||math.IsInf(span,0)||math.IsNaN(module)||math.IsInf(module,0)||span<=0||module<=0||span/module>510{return nil,errors.New("Kích thước/lưới vượt giới hạn")}
 n:=math.Floor(span/module);rem:=span-n*module
 eps:=math.Max(1e-8,span*1e-12)
 var out []float64
 if rem<=eps{
  for i:=1.;i<n;i++{out=append(out,lo+i*module)}
 }else if n>=1{
  border:=(rem+module)/2
  out=append(out,lo+border)
  for i:=1.;i<n;i++{out=append(out,lo+border+i*module)}
 }
 // Large WCS offsets can round distinct intended seams to the same
 // representable coordinate, or to the boundary. Refuse the whole plan.
 previous:=lo
 for _,x:=range out{
  if !(x>previous&&x<hi){return nil,errors.New("Bước lưới quá nhỏ so với độ chính xác tọa độ; kiểm tra đơn vị hoặc tọa độ bản vẽ")}
  previous=x
 }
 return out,nil
}
func balancedGrid(s M)([]M,error){
 a,b:=point(s["start"]);z,c:=point(s["end"]);mx,d:=num(s["module_x"]);my,e:=num(s["module_y"])
 if !b||!c||!d||!e||!only(s,"kind","start","end","module_x","module_y"){return nil,errors.New("Lưới không hợp lệ")}
 l,r:=math.Min(a[0],z[0]),math.Max(a[0],z[0]);bot,top:=math.Min(a[1],z[1]),math.Max(a[1],z[1])
 xs,err:=gridAxis(l,r,mx);if err!=nil{return nil,err};ys,err:=gridAxis(bot,top,my);if err!=nil{return nil,err}
 if len(xs)+len(ys)+1>512{return nil,errors.New("Lưới vượt 512 đối tượng")}
 out:=[]M{{"kind":"polyline","points":[]any{xy(l,bot),xy(r,bot),xy(r,top),xy(l,top)},"closed":true}}
 for _,x:=range xs{out=append(out,M{"kind":"line","start":xy(x,bot),"end":xy(x,top)})}
 for _,y:=range ys{out=append(out,M{"kind":"line","start":xy(l,y),"end":xy(r,y)})}
 return out,nil
}
// Explicitly requested whole-package tasks are not yet supported by a
// verified multi-stage orchestrator. Single-phase requests remain enabled.
func complexCeilingPackage(q string)bool{
 q=strings.ToLower(strings.Join(strings.Fields(q)," "))
 return strings.Contains(q,"trần")&&strings.Contains(q,"vách")&&strings.Contains(q,"khung xương")&&strings.Contains(q,"mặt bằng")&&(strings.Contains(q,"bóc tách")||strings.Contains(q,"thống kê"))&&(strings.Contains(q,"chi tiết")||strings.Contains(q,"mặt đứng"))&&(strings.Contains(q,"mep")||strings.Contains(q,"sprinkler")||strings.Contains(q,"miệng gió"))
}
const ceilingPackageNotice="Yêu cầu là bộ hồ sơ nhiều giai đoạn. R26 chưa có bộ điều phối tự động toàn bộ, kiểm tra MEP và bóc tách được kiểm chứng; không tạo bản vẽ tượng trưng hoặc báo đã hoàn thành. Phạm vi: 1 kiến trúc/phân khu; 2 trần nổi (chia tấm cân biên); 3 khung trần nổi/chìm và tấm; 4 MEP; 5 vách, mặt đứng, chi tiết; 6 thống kê, audit và Layout. R26 có lưới trần chữ nhật cân biên, DIM thật và Layout tùy chọn. Các giai đoạn cần triển khai riêng; chưa vẽ đối tượng nào. R28 có mẫu sơ bộ dùng chung mã phòng: Mẫu văn phòng 25x40m - hai mặt bằng (hoặc - mặt bằng / - trần). Dùng DWG mm trống. R29 có chế độ tiếp nối A01/C01 lưu tiến độ trong DWG: chọn HNL Offline và nhập Mẫu văn phòng 25x40m - triển khai; xác nhận mỗi bước rồi lập kế hoạch lại. Mẫu không đáp ứng toàn bộ hồ sơ. Ví dụ lưới cục bộ (mm): Vẽ lưới trần nổi từ (0,0) đến (25000,40000) ô 600x600. Đây chỉ là lưới, không phải hồ sơ văn phòng."
