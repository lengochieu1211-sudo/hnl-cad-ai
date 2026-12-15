package main

import (
 "fmt"
 "strings"
)

// R28: bounded local schematic, not a general solver. The same room IDs
// and clear bounds drive both views. Coordinates are millimetres.
type officeRoom struct {
 id, name string
 left bool
 y0,y1 float64
 exposed bool
}

func officeRooms() []officeRoom {
 return []officeRoom{
  {"P01","LỄ TÂN",true,200,7000,false},
  {"P02","GIÁM ĐỐC",true,7000,14000,false},
  {"P03","HỌP LỚN",true,14000,23000,true},
  {"P04","HỌP NHỎ 1",true,23000,30000,true},
  {"P05","HỌP NHỎ 2",true,30000,36000,true},
  {"P06","KỸ THUẬT",true,36000,39800,true},
  {"P07","LÀM VIỆC CHUNG",false,200,26000,true},
  {"P08","PANTRY",false,26000,33000,false},
  {"P09","WC NAM",false,33000,36500,false},
  {"P10","WC NỮ",false,36500,39800,false},
 }
}

func officeBounds(r officeRoom)(l,b,h,t float64){
 l,h=14060,24800
 if r.left {l,h=200,10940}
 b,t=r.y0,r.y1
 if b!=200{b+=60}
 if t!=39800{t-=60}
 return
}

// Exact commands only: arbitrary additions are not silently discarded.
func officeProposal(prompt string,units int,fresh bool)(M,bool,error){
 if !fresh || len(prompt)>12000 || strings.ContainsRune(prompt,0){return nil,false,nil}
 q:=strings.TrimRight(strings.ToLower(strings.Join(strings.Fields(prompt)," "))," .!")
 q=strings.ReplaceAll(q,"25×40m","25x40m")
 const prefix="mẫu văn phòng 25x40m - "
 if !strings.HasPrefix(q,prefix){return nil,false,nil}
 stage:=strings.TrimPrefix(q,prefix)
 if stage!="mặt bằng"&&stage!="trần"&&stage!="hai mặt bằng"{return nil,false,nil}
 if units!=4{return M{"message":"Mẫu R28 dùng DWG mm (INSUNITS=4). Không tự thay đổi đơn vị."},true,nil}
 var shapes []any
 rect:=func(x,y,X,Y float64){shapes=append(shapes,M{"kind":"rectangle","start":xy(x,y),"end":xy(X,Y)})}
 label:=func(s string,x,y,w float64){shapes=append(shapes,M{"kind":"mtext","position":xy(x,y),"height":250.0,"width":w,"text":s})}
 wall:=func(x,y,X,Y,t float64,gaps ...M){
  m:=M{"kind":"wall","start":xy(x,y),"end":xy(X,Y),"thickness":t}
  if len(gaps)>0 { a:=make([]any,len(gaps));for i,g:=range gaps{a[i]=g};m["openings"]=a }
  shapes=append(shapes,m)
 }
 door:=func(offset,width,angle float64)M{return M{"offset":offset,"width":width,"hinge":"start","opening":angle}}
 dim:=func(x,y,X,Y,px,py float64){shapes=append(shapes,M{"kind":"dim","start":xy(x,y),"end":xy(X,Y),"position":xy(px,py)})}
 rooms:=officeRooms()
 libraryUsed:=stage!="trần"&&libraryAvailable()
 if stage!="trần" {
  wall(0,100,25000,100,200,door(11750,1500,90))
  wall(0,39900,25000,39900,200)
  wall(100,200,100,39800,200)
  wall(24900,200,24900,39800,200)
  for _,left:=range []bool{true,false}{
   x,angle:=14000.0,-90.0
   if left{x,angle=11000,90}
   gaps:=[]M{}
   for _,r:=range rooms{if r.left!=left{continue}
    width:=900.0;if r.id=="P07"||r.id=="P03"{width=1200}
    gaps=append(gaps,door((r.y0+r.y1-width)/2-200,width,angle))
    if r.y1!=39800{
     if left{wall(200,r.y1,10940,r.y1,120)}else{wall(14060,r.y1,24800,r.y1,120)}
    }
    l,b,h,t:=officeBounds(r)
    label(fmt.Sprintf("%s - %s\n%.1f m²",r.id,r.name,(h-l)*(t-b)/1e6),l+450,(b+t)/2+750,h-l-900)
    if libraryUsed&&(r.id=="P09"||r.id=="P10"){shapes=append(shapes,officeWCFixtures(h,b)...)}
   }
   wall(x,200,x,39800,120,gaps...)
  }
  label("P11 - HÀNH LANG",11400,19500,2200)
  label("A01 - MẶT BẰNG KIẾN TRÚC SƠ BỘ",0,-1500,24000)
  dim(0,0,25000,0,12500,-700)
  dim(0,0,0,40000,-700,20000)
 }
 if stage!="mặt bằng"{
  ox:=0.0;if stage=="hai mặt bằng"{ox=35000}
  rect(ox,0,ox+25000,40000)
  ceiling:=func(id,name string,l,b,h,t float64,exposed bool){
   note:="TRẦN CHÌM - CHƯA BỐ TRÍ KHUNG"
   if exposed{
    note="TRẦN NỔI 600x600"
    shapes=append(shapes,M{"kind":"ceiling_grid","start":xy(ox+l,b),"end":xy(ox+h,t),"module_x":600.0,"module_y":600.0})
   }else{rect(ox+l,b,ox+h,t)}
   label(id+" - "+name+"\n"+note,ox+l+350,(b+t)/2+750,h-l-700)
  }
  for _,r:=range rooms{l,b,h,t:=officeBounds(r);ceiling(r.id,r.name,l,b,h,t,r.exposed)}
  ceiling("P11","HÀNH LANG",11060,200,13940,39800,false)
  label("C01 - PHÂN VÙNG TRẦN SƠ BỘ",ox,-1500,24000)
  dim(ox,0,ox+25000,0,ox+12500,-700)
  dim(ox,0,ox,40000,ox-700,20000)
 }
 plan,e:=expandNativePlan(M{"shapes":shapes})
 if e!=nil{return nil,true,e}
 plan["summary"]="R28 mẫu cục bộ sơ bộ (không gọi AI), văn phòng 25 x 40 m, diện tích bao 1000 m²; 10 phòng + P11 hành lang, tường bao 200, vách 120 mm giả định. Hai mặt bằng dùng chung mã phòng; khi chọn hai mặt bằng, bản trần dịch +35000 mm theo X. Trần nổi cân biên, trần chìm chỉ phân vùng. Chưa thiết kế khung xương, MEP, ty treo, mặt cắt, chi tiết, thống kê vật tư hoặc lối thoát nạn; không phải hồ sơ thi công. Dùng DWG trống, kiểm tra phương án trước khi xác nhận."
 if libraryUsed{plan["summary"]=plan["summary"].(string)+" A01 có 4 block thiết bị vệ sinh mẫu (2 mỗi WC), chưa phải bố trí đầy đủ, chưa thiết kế vách ngăn hoặc cấp thoát nước."}
 return plan,true,nil
}
