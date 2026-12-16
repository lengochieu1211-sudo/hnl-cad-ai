package main

import("context";"math";"strings";"testing")

func TestDraftingGridR26(t *testing.T){
 p,e:=nativeOfflinePlan("Vẽ lưới trần nổi từ (0,0) đến (25000,40000) ô 600x600")
 if e!=nil{t.Fatal(e)};s:=p["shapes"].([]any)
 if len(s)!=108{t.Fatal("count",len(s))}
 xs,_:=gridAxis(0,25000,600);ys,_:=gridAxis(0,40000,600)
 if xs[0]!=500||25000-xs[len(xs)-1]!=500||ys[0]!=500||40000-ys[len(ys)-1]!=500{t.Fatal(xs[0],ys[0])}
 for _,v:=range s{if v.(M)["role"]!="ceiling_grid"{t.Fatal(v)}}
 x,_:=gridAxis(0,1200,600);if len(x)!=1||x[0]!=600{t.Fatal(x)}
 if _,e:=gridAxis(0,1000,0);e==nil{t.Fatal("zero module")}
 if _,e:=gridAxis(0,1e9,1);e==nil{t.Fatal("budget")}
}
func TestNativeDimR26(t *testing.T){
 d:=M{"kind":"dim","start":xy(0,0),"end":xy(7000,0),"position":xy(3500,-600)}
 if !validNativeDim(d){t.Fatal(d)}
 p,e:=expandNativePlan(M{"shapes":[]any{d}});if e!=nil||p["shapes"]==nil{t.Fatal(p,e)}
 if e:=validate("cad_draw",M{"drawing":"x.dwg","shapes":[]any{d}});e==nil{t.Fatal("legacy widened")}
 d["position"]=xy(3500,0);if validNativeDim(d){t.Fatal("collinear")}
 d["position"]=xy(math.NaN(),0);if validNativeDim(d){t.Fatal("nan")}
}
func TestOfficePackageGuardR26(t *testing.T){
 q:="Thiết kế văn phòng 25x40m. Vẽ mặt bằng trần và vách, khung xương, MEP sprinkler, thống kê, bóc tách và 10 chi tiết."
 p,e:=cadGenerate(context.Background(),AIInput{Provider:"Gemini",NativePalette:true,Prompt:q},4)
 if e!=nil||p["message"]==nil||p["shapes"]!=nil{t.Fatal(p,e)}
 if complexCeilingPackage("Vẽ mặt bằng chia tấm trần nổi 600x600"){t.Fatal("single stage blocked")}
}
func TestDraftingUIR26(t *testing.T){for _,v:=range []string{`vp.CustomScale=unit/scale`,`vp.Locked=true`,`lm.CreateLayout(name)`,`AutoDimensionRecipe.Build(shapes,dimsOn,normalize||layoutOn?printHeight:0,layoutOn)`,`AutoDimensionRecipe.Build(shapes,autoDims.Checked,reviewDimHeight,makeLayout.Checked)`,`if(!enabled)return result;`,`if(kind=="dim")return result;`,`style.Dimtxsty=UnicodeStyle`,`PrintScale.PreviewLabelHeight`,`PrintScale.DimensionHeight`,`PrintScale.AnnotationClashes`,`raw.Count>512`}{if !strings.Contains(string(paletteSource),v){t.Fatal(v)}}}

func TestHouseNativeDimsR26(t *testing.T){
 p,ok,e:=twoFloorProposal("Vẽ mặt bằng, mặt cắt nhà kích thước 7x15m, 2 tầng mái thái rõ từng nét, chi tiết",4,true)
 if e!=nil||!ok{t.Fatal(ok,e)}
 widths,lengths:=0,0
 for _,v:=range p["shapes"].([]any){s:=v.(M);if s["kind"]!="dim"{continue};a,_:=point(s["start"]);b,_:=point(s["end"]);m:=math.Hypot(b[0]-a[0],b[1]-a[1]);if m==7000{widths++}else if m==15000{lengths++}else{t.Fatal(m)}}
 if widths!=2||lengths!=2{t.Fatal(widths,lengths)}
}
