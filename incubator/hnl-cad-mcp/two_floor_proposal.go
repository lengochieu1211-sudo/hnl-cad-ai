package main

import (
 "fmt"
 "regexp"
 "strconv"
 "strings"
)

// Bounded, explicit schematic preset. Not construction drawings or a structural solver.
// Full match: extra constraints are never silently ignored.
var twoFloorPattern = regexp.MustCompile(`^(?:hãy )?(?:vẽ|mẫu) mặt bằng,? (?:và )?mặt cắt nhà(?: kích thước)? ([0-9]+(?:\.[0-9]+)?)\s*[x×]\s*([0-9]+(?:\.[0-9]+)?)\s*m,? 2 tầng mái thái(?: rõ từng nét,? chi tiết| chi tiết| sơ bộ)?$`)

// A conservative coverage gate for explicit two-storey floor-plan + section requests.
// Titles are a necessary indicator only, not a proof of architectural completeness.
func checkTwoFloorScope(prompt string, result M) (M,error) {
 q:=strings.ToLower(strings.Join(strings.Fields(prompt)," "))
 if !strings.Contains(q,"mặt bằng")||!strings.Contains(q,"mặt cắt")||!(strings.Contains(q,"2 tầng")||strings.Contains(q,"hai tầng")) {return result,nil}
 raw,ok:=result["shapes"].([]any)
 if !ok {return result,nil}
 f1,f2,section:=false,false,false
 geometry:=0
 titles:=map[[2]float64]bool{}
 for _,v:=range raw {
  s,ok:=v.(M);if !ok {continue};if s["kind"]!="text"&&s["kind"]!="mtext" {geometry++;continue}
  title,_:=s["text"].(string);title=strings.ToLower(strings.Join(strings.Fields(title)," "))
  pos,ok:=point(s["position"]);if !ok||titles[pos]{continue}
  if strings.Contains(title,"mặt bằng")&&strings.Contains(title,"tầng 1")&&!strings.Contains(title,"tầng 2")&&!strings.Contains(title,"mặt cắt") {f1=true;titles[pos]=true}
  if strings.Contains(title,"mặt bằng")&&strings.Contains(title,"tầng 2")&&!strings.Contains(title,"tầng 1")&&!strings.Contains(title,"mặt cắt") {f2=true;titles[pos]=true}
  if strings.Contains(title,"mặt cắt")&&!strings.Contains(title,"mặt bằng") {section=true;titles[pos]=true}
 }
 if !f1||!f2||!section||geometry<12 {return M{"message":"AI chưa trả đủ mặt bằng tầng 1, mặt bằng tầng 2 và mặt cắt. HNL đã chặn bản vẽ thiếu phạm vi; hãy lập lại kế hoạch hoặc yêu cầu một phần cụ thể. Không có đối tượng nào được vẽ."},nil}
 return result,nil
}

func twoFloorProposal(prompt string, units int, fresh bool)(M,bool,error){
 if !fresh||len(prompt)>12000||strings.ContainsRune(prompt,0){return nil,false,nil}
 q:=strings.TrimRight(strings.ToLower(strings.Join(strings.Fields(prompt)," "))," .!")
 a:=twoFloorPattern.FindStringSubmatch(q);if a==nil{return nil,false,nil}
 w,_:=strconv.ParseFloat(a[1],64);l,_:=strconv.ParseFloat(a[2],64);w*=1000;l*=1000
 if w<6500||w>8000||l<14000||l>18000{return nil,false,nil}
 if units!=4{return M{"message":"Mẫu nhà 2 tầng mái Thái sử dụng mm. Hãy đặt INSUNITS=4 và lập lại kế hoạch; HNL không tự đổi đơn vị."},true,nil}
 var shapes []any
 line:=func(x,y,X,Y float64){shapes=append(shapes,M{"kind":"line","start":xy(x,y),"end":xy(X,Y)})}
 poly:=func(closed bool, coords ...float64){p:=make([]any,0,len(coords)/2);for i:=0;i<len(coords);i+=2{p=append(p,xy(coords[i],coords[i+1]))};shapes=append(shapes,M{"kind":"polyline","points":p,"closed":closed})}
 label:=func(s string,x,y,h float64){shapes=append(shapes,M{"kind":"text","position":xy(x,y),"height":h,"text":s})}
 door:=func(offset,width,angle float64)M{return M{"offset":offset,"width":width,"hinge":"start","opening":angle}}
 opening:=func(offset,width float64)M{return M{"offset":offset,"width":width}}
 wall:=func(x,y,X,Y,t float64,gaps ...M){s:=M{"kind":"wall","start":xy(x,y),"end":xy(X,Y),"thickness":t};if len(gaps)>0{a:=make([]any,len(gaps));for i,g:=range gaps{a[i]=g};s["openings"]=a};shapes=append(shapes,s)}
 // Identical floor footprints; front is y=0. Two stair flights and landing align.
 for floor:=1;floor<=2;floor++{
  ox:=float64(floor-1)*(w+2400)
  X:=func(x float64)float64{return ox+x}
  front:=4000.0;rear:=l-4200;stairX:=w-2300;roomX:=stairX-1100
  if floor==1{wall(X(0),100,X(w),100,200,opening(700,1500),door(w-2400,1100,90))
   line(X(700),100,X(2200),100)
  }else{wall(X(0),100,X(w),100,200,opening(700,1500),opening(w-2400,1500));line(X(700),100,X(2200),100);line(X(w-2400),100,X(w-900),100)}
  wall(X(0),l-100,X(w),l-100,200,opening(900,1500));line(X(900),l-100,X(2400),l-100)
  wall(X(100),200,X(100),l-200,200);wall(X(w-100),200,X(w-100),l-200,200)
  // Middle room is entered from central passage, stairs on right; rear room from passage.
  if floor==1{wall(X(200),front,X(roomX),front,100)}else{wall(X(200),front,X(w-200),front,100,door(roomX-100,900,90))}
  wall(X(roomX),front+50,X(roomX),rear-50,100,door(700,900,90))
  wall(X(200),rear,X(w-200),rear,100,door(roomX-100,900,90))
  // Rear WC uses internal partition and door opening; no implied plumbing design.
  wcX:=w-2000;wcY:=l-2200
  wall(X(wcX),wcY,X(w-200),wcY,100,door(400,800,90))
  wall(X(wcX),wcY+50,X(wcX),l-200,100)
  // Schematic U-stair: 2 flights 1000 wide, 8 treads each; risers not structural details.
  sy:=front+500
  poly(true,X(stairX),sy,X(stairX+2100),sy,X(stairX+2100),sy+3000,X(stairX),sy+3000)
  line(X(stairX+1050),sy,X(stairX+1050),sy+2000)
  line(X(stairX),sy+2000,X(stairX+2100),sy+2000)
  for flight:=0;flight<2;flight++{
   x:=stairX+float64(flight)*1100
   coords:=[]float64{}
   for i:=1;i<=7;i++{y:=sy+float64(i)*250;if i%2==1{coords=append(coords,X(x),y,X(x+1000),y)}else{coords=append(coords,X(x+1000),y,X(x),y)}}
   poly(false,coords...)
  }
  label(fmt.Sprintf("MẶT BẰNG TẦNG %d",floor),X(0),-1300,270)
  // Schematic dimension marks, not associative AutoCAD DIM entities.
  poly(false,X(0),-450,X(0),-700,X(0),-575,X(w),-575,X(w),-700,X(w),-450)
  label(fmt.Sprintf("%.0f",w),X(w/2-350),-510,180)
  poly(false,X(-450),0,X(-700),0,X(-575),0,X(-575),l,X(-700),l,X(-450),l)
  label(fmt.Sprintf("%.0f",l),X(-1800),l/2,180)
  if floor==1{line(X(-180),2400,X(w+180),2400);label("A-A",X(-520),2600,180)}
  if floor==1{label("PHÒNG KHÁCH",X(400),1800,210);label("PHÒNG NGỦ",X(400),front+1600,210);label("BẾP + ĂN",X(400),rear+1500,210)}else{label("PHÒNG NGỦ 2",X(400),1800,210);label("PHÒNG NGỦ 3",X(400),front+1600,210);label("SINH HOẠT CHUNG",X(400),rear+1500,210)}
  label("WC",X(wcX+200),wcY+800,180);label("THANG",X(stairX+100),sy+3150,180)
 }
 // Transverse schematic section A-A through front room. Floor levels and roof pitch
 // are design assumptions, not verified structural or headroom calculations.
 ox:=2*(w+2400);h:=3300.0;roof:=w/2*0.7
 poly(true,ox,0,ox+w,0,ox+w,150,ox,150)
 poly(true,ox,h-150,ox+w,h-150,ox+w,h,ox,h)
 poly(true,ox,2*h-150,ox+w,2*h-150,ox+w,2*h,ox,2*h)
 for f:=0;f<2;f++{bottom:=float64(f)*h;if f==0{bottom=150};top:=float64(f+1)*h-150;poly(true,ox,bottom,ox+200,bottom,ox+200,top,ox,top);poly(true,ox+w-200,bottom,ox+w,bottom,ox+w,top,ox+w-200,top)}
 poly(false,ox-600,2*h-420,ox+w/2,2*h+roof,ox+w+600,2*h-420)
 poly(false,ox-600,2*h-570,ox+w/2,2*h+roof-150,ox+w+600,2*h-570)
 line(ox-800,0,ox+w+800,0)
 label("MẶT CẮT A-A SƠ BỘ",ox,-1300,270)
 label("±0.000",ox+300,300,180);label("+3.300",ox+300,h+150,180);label("+6.600",ox+300,2*h+100,180)
 label("MÁI THÁI - TIẾT DIỆN DỐC",ox+500,2*h+roof+250,200)
 label("SƠ ĐỒ CAO ĐỘ - CHƯA THỂ HIỆN THANG CẮT",ox, -650,170)
 result,err:=expandNativePlan(M{"shapes":shapes});if err!=nil{return nil,true,err}
 result["summary"]=fmt.Sprintf("Mẫu sơ bộ HNL cục bộ (không gọi AI): %.0f x %.0f mm, đủ mặt bằng tầng 1, tầng 2 và mặt cắt ngang sơ đồ cao độ mái dốc. Tường bao 200, ngăn 100, cao tầng giả định 3300 mm, thang chữ U sơ đồ; cửa sổ ký hiệu đơn giản phía trước/sau. Đã ghi kích thước bao bằng nét/chữ; chưa có mặt cắt qua thang chi tiết, DIM thật, nội thất, kết cấu, cấu tạo mái hay hồ sơ thi công. Kiểm tra hiện trạng và công năng trước khi xác nhận.",w,l)
 return result,true,nil
}
