package main

import (
 "strings"
 "math"
)

// Scope this additional quality gate to explicit new architectural drawing requests.
func architecturalDrawingIntent(prompt string) bool {
 q:=strings.ToLower(strings.Join(strings.Fields(prompt)," "))
 if !strings.Contains(q,"vẽ") {return false}
 for _,s:=range []string{"phòng trọ","mặt bằng","mặt đứng","mặt cắt","nhà cấp 4","nhà ở","văn phòng","căn hộ"} {if strings.Contains(q,s){return true}}
 return false
}

func architecturalQualityIssue(prompt string,result M)string{
 raw,ok:=result["shapes"].([]any);if !ok{return ""}
 var boxes [][4]float64
 geom,dims,labels:=0,0,0
 // Exact same LINE in either direction is not a new architectural feature.
 // The plan has already been validated by the native geometry gate.
 seenLines:=make(map[[4]float64]struct{})
 var titles strings.Builder
 for _,item:=range raw{
  s,ok:=item.(M);if !ok{continue}
  switch s["kind"]{
  case "dim":dims++
  case "text","mtext":
   labels++; t,_:=s["text"].(string);titles.WriteByte(' ');titles.WriteString(strings.ToLower(t))
   p,ok:=point(s["position"]);h,hOK:=num(s["height"]);if !ok||!hOK||h<=0{continue}
   width,rows:=h,0.0
   wrap:=0.0
   if s["kind"]=="mtext"{if w,valid:=num(s["width"]);valid&&w>0{wrap=w}}
   for _,l:=range strings.Split(t,"\n"){
    lineWidth:=math.Max(h,float64(len([]rune(l)))*h*.68)
    width=math.Max(width,lineWidth)
    if wrap>0{rows+=math.Max(1,math.Ceil(lineWidth/wrap))}else{rows++}
   }
   height:=rows*h*1.3
   if s["kind"]=="mtext"{if wrap>0{width=math.Min(width,wrap)};boxes=append(boxes,[4]float64{p[0],p[1]-height,p[0]+width,p[1]})}else{boxes=append(boxes,[4]float64{p[0],p[1],p[0]+width,p[1]+height})}
  case "line":
   a,aOK:=point(s["start"]); b,bOK:=point(s["end"])
   if aOK&&bOK {
    if a[0]>b[0]||(a[0]==b[0]&&a[1]>b[1]) {a,b=b,a}
    key:=[4]float64{a[0],a[1],b[0],b[1]}
    if _,duplicate:=seenLines[key];duplicate{return "Có đường thẳng trùng hoàn toàn; cần loại bỏ hình học trùng trước khi xem trước."}
    seenLines[key]=struct{}{}
   }
   geom++
  default:geom++
  }
 }
 if geom<8||dims<1||labels<1{return "Hình học kiến trúc quá ít hoặc thiếu DIM/chú thích."}
 q:=strings.ToLower(prompt)
 for _,v:=range []string{"mặt bằng","mặt cắt","mặt đứng"}{if strings.Contains(q,v)&&!strings.Contains(titles.String(),v){return "Thiếu tiêu đề hình chiếu "+v+" đã yêu cầu."}}
 for i,a:=range boxes{for _,b:=range boxes[:i]{if a[0]<b[2]&&a[2]>b[0]&&a[1]<b[3]&&a[3]>b[1]{return "Chú thích có khả năng chồng lấn."}}}
 return ""
}
