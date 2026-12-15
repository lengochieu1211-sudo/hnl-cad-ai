package main

import (
 "context"
 "reflect"
 "strings"
 "testing"
)

func TestOfficeStageR29(t *testing.T) {
 for _,code:=range []string{"A01","C01"} {
  t.Run(code,func(t *testing.T){
   p,e:=cadGenerate(context.Background(),AIInput{Provider:"HNL Offline",NativePalette:true,Prompt:"Mẫu văn phòng 25×40m - giai đoạn "+code},4)
   if e!=nil||p["office_stage"]!=code{t.Fatal(p,e)}
   name:="mặt bằng";if code=="C01"{name="trần"}
   baseline,_,e:=officeProposal("mẫu văn phòng 25x40m - "+name,4,true)
   if e!=nil{t.Fatal(e)}
   a,b:=p["shapes"].([]any),baseline["shapes"].([]any)
   if len(a)!=len(b){t.Fatal(len(a),len(b))}
   if code=="A01"&&!reflect.DeepEqual(a,b){t.Fatal("A01 changed")}
   if code=="C01"{
    check:=func(v,w any){x,ok:=point(v);y,ok2:=point(w);if !ok||!ok2||x[0]-y[0]!=35000||x[1]!=y[1]{t.Fatal(v,w)}}
    for i,v:=range a{
     s,z:=v.(M),b[i].(M)
     if s["kind"]!=z["kind"]{t.Fatal(s,z)}
     for _,k:=range []string{"start","end","position","center"}{if v,ok:=s[k];ok{check(v,z[k])}}
     if pts,ok:=s["points"].([]any);ok{for j,v:=range pts{check(v,z["points"].([]any)[j])}}
    }
   }
  })
 }
}
func TestOfficeStageR29Gates(t *testing.T) {
 if p,ok,e:=officeStageProposal("Mẫu văn phòng 25x40m - giai đoạn A01",6);!ok||e!=nil||p["message"]==nil||p["office_stage"]!=nil{t.Fatal(p,ok,e)}
 for _,q:=range []string{"Mẫu văn phòng 25x40m - giai đoạn C02","Mẫu văn phòng 25x40m - giai đoạn A01; thêm tầng","Mẫu văn phòng 25x40m - triển khai"}{
  if _,ok,_:=officeStageProposal(q,4);ok{t.Fatal("unexpected stage",q)}
 }
 p,e:=cadGenerate(context.Background(),AIInput{Provider:"HNL Offline",NativePalette:true,Prompt:"Mẫu văn phòng 25x40m - mặt bằng"},4)
 if e!=nil||p["office_stage"]!=nil{t.Fatal(p,e)}
 if _,e:=cadGenerate(context.Background(),AIInput{Provider:"HNL Offline",Prompt:"Mẫu văn phòng 25x40m - giai đoạn A01"},4);e==nil{t.Fatal("legacy widened")}
}
func TestOfficeStageR29NativeContract(t *testing.T){
 for _,s:=range []string{"HNL_CAD_MCP_OFFICE_R29_","DxfCode.SoftPointerId","NextOfficeStage","ReadOfficeStageIds","WriteOfficeStage","officeStage!=NextOfficeStage","expectedOfficeStage","WriteOfficeStage(db,tr,officeStage,ids);","tr.Commit();committed=true","id.IsErased","Hồ sơ sơ bộ A01/C01"}{
  if !strings.Contains(string(paletteSource),s){t.Fatal(s)}
 }
}
