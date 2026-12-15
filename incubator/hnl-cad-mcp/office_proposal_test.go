package main

import(
 "context"
 "strings"
 "testing"
)

func TestOfficeR28Stages(t *testing.T){
 for _,stage:=range []string{"mặt bằng","trần","hai mặt bằng"}{
  t.Run(stage,func(t *testing.T){
   p,e:=cadGenerate(context.Background(),AIInput{Provider:"HNL Offline",NativePalette:true,Prompt:"Mẫu văn phòng 25×40m - "+stage},4)
   if e!=nil{t.Fatal(e)}
   ss,ok:=p["shapes"].([]any);if !ok||len(ss)<25||len(ss)>512{t.Fatal(p)}
   ids:=map[string]int{}
   grids,dims:=0,0
   for _,v:=range ss{
    s:=v.(M)
    if s["role"]=="ceiling_grid"{grids++}
    if s["kind"]=="dim"{dims++}
    if s["kind"]=="mtext"{q,_:=s["text"].(string);if len(q)>=3{ids[q[:3]]++}}
   }
   n:=1;if stage=="hai mặt bằng"{n=2}
   for _,r:=range officeRooms(){if ids[r.id]!=n{t.Fatal(r.id,ids)}}
   if ids["P11"]!=n||dims!=2*n{t.Fatal(ids,dims)}
   if stage=="mặt bằng"&&grids!=0||stage!="mặt bằng"&&grids<50{t.Fatal(grids)}
   if !strings.Contains(p["summary"].(string),"Chưa thiết kế"){t.Fatal(p)}
  })
 }
}
func TestOfficeR28Bounds(t *testing.T){
 rooms:=officeRooms()
 for i,r:=range rooms{
  l,b,h,top:=officeBounds(r)
  if l>=h||b>=top||l<200||h>24800||b<200||top>39800{t.Fatal(r)}
  for _,s:=range rooms[:i]{L,B,H,T:=officeBounds(s);if l<H&&L<h&&b<T&&B<top{t.Fatal(r,s)}}
 }
 for _,q:=range []string{"Mẫu văn phòng 25x40m - trần, thêm MEP","Mẫu văn phòng 25x40m - mặt bằng; thêm tầng"}{
  if _,ok,_:=officeProposal(q,4,true);ok{t.Fatal("ignored constraints",q)}
 }
 if p,ok,e:=officeProposal("Mẫu văn phòng 25x40m - trần",6,true);!ok||e!=nil||p["message"]==nil{t.Fatal(p,ok,e)}
 if _,ok,_:=officeProposal("Mẫu văn phòng 25x40m - trần",4,false);ok{t.Fatal("stale context")}
}
