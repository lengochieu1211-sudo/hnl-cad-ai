package main

import (
 "context"
 "strings"
 "testing"
)

func TestTwoFloorScopeR23(t *testing.T){
 q:="Vẽ mặt bằng, mặt cắt nhà kích thước 7x15m, 2 tầng mái thái rõ từng nét, chi tiết"
 p,e:=cadGenerate(context.Background(),AIInput{Provider:"Gemini",NativePalette:true,Prompt:q},4)
 if e!=nil||p==nil||p["shapes"]==nil{t.Fatal(p,e)}
 raw:=p["shapes"].([]any)
 if len(raw)<50||len(raw)>100{t.Fatal("entity count",len(raw))}
 for _,s:=range []string{"MẶT BẰNG TẦNG 1","MẶT BẰNG TẦNG 2","MẶT CẮT A-A SƠ BỘ"}{
  found:=false;for _,v:=range raw{if v.(M)["text"]==s{found=true}}
  if !found{t.Fatal("missing",s)}
 }
 if !strings.Contains(p["summary"].(string),"chưa có mặt cắt qua thang chi tiết"){t.Fatal("missing limitations")}
 if out,e:=checkTwoFloorScope(q,p);e!=nil||out["shapes"]==nil{t.Fatal(out,e)}
 if out,e:=checkTwoFloorScope(q,M{"shapes":[]any{M{"kind":"text","text":"MẶT BẰNG TẦNG 1"}}});e!=nil||out["message"]==nil||out["shapes"]!=nil{t.Fatal(out,e)}
 for _,q:=range []string{"Vẽ mặt bằng, mặt cắt nhà kích thước 7x15m, 2 tầng mái thái, 5 phòng ngủ","Vẽ mặt bằng, mặt cắt nhà kích thước 3x15m, 2 tầng mái thái"}{if _,ok,_:=twoFloorProposal(q,4,true);ok{t.Fatal("ignored constraints",q)}}
 if p,ok,e:=twoFloorProposal(q,6,true);e!=nil||!ok||p["shapes"]!=nil{t.Fatal(p,ok,e)}
 if _,ok,_:=twoFloorProposal(q,4,false);ok{t.Fatal("overrode history")}
 if strings.Contains(plannerPrompt(4,true),"produce a coherent first-stage schematic"){t.Fatal("partial policy remains")}
}

func TestTwoFloorScopeBoundsR23(t *testing.T){
 for _,q:=range []string{"Vẽ mặt bằng, mặt cắt nhà 6.5x14m, 2 tầng mái thái","Vẽ mặt bằng và mặt cắt nhà 8x18m 2 tầng mái thái"}{
  p,ok,e:=twoFloorProposal(q,4,true)
  if e!=nil||!ok||len(p["shapes"].([]any))!=100{t.Fatal(q,ok,e)}
 }
 p:=M{"shapes":[]any{M{"kind":"text","position":xy(0,0),"text":"MẶT BẰNG TẦNG 1"},M{"kind":"text","position":xy(10,0),"text":"MẶT BẰNG TẦNG 2"},M{"kind":"text","position":xy(20,0),"text":"MẶT CẮT A-A"}}}
 got,e:=checkTwoFloorScope("Vẽ mặt bằng và mặt cắt nhà 2 tầng",p)
 if e!=nil||got["message"]==nil||got["shapes"]!=nil{t.Fatal(got,e)}
}
