package main

import (
	"bytes"
	"encoding/json"
	"math"
	"strings"
	"testing"
)

func TestNativeWallDoorArc(t *testing.T) {
	p, e := nativeOfflinePlan("Vẽ tường từ (0,0) đến (6000,0) dày 200; Vẽ cửa bản lề (1000,0) rộng 900 góc 0 mở -90; Vẽ cung tròn tâm (0,0) bán kính 500 góc 350 quét 20")
	if e != nil {
		t.Fatal(e)
	}
	s := p["shapes"].([]any)
	if len(s) != 4 {
		t.Fatal(s)
	}
	wall := s[0].(M)
	pts := wall["points"].([]any)
	a, _ := point(pts[0])
	b, _ := point(pts[2])
	if wall["role"] != "wall" || a != [2]float64{0, 100} || b != [2]float64{6000, -100} {
		t.Fatal(wall)
	}
	leaf := s[1].(M)
	end, _ := point(leaf["end"])
	if math.Abs(end[0]-1000) > 1e-8 || math.Abs(end[1]+900) > 1e-8 || leaf["role"] != "door" {
		t.Fatal(leaf)
	}
	arc := s[2].(M)
	if arc["start_angle"] != 270.0 || arc["sweep"] != 90.0 || arc["radius"] != 900.0 {
		t.Fatal(arc)
	}
}
func TestNativeRejectsInvalid(t *testing.T) {
	for _, raw := range []string{
		`{"shapes":[{"kind":"wall","start":[0,0],"end":[0,0],"thickness":200}]}`,
		`{"shapes":[{"kind":"wall","start":[0,0],"end":[100,0],"thickness":-2}]}`,
		`{"shapes":[{"kind":"door","hinge":[0,0],"width":900,"closed_angle":0,"opening":0}]}`,
		`{"shapes":[{"kind":"arc","center":[999999999,0],"radius":500,"start_angle":0,"sweep":90}]}`,
		`{"shapes":[{"kind":"arc","center":[0,0],"radius":500,"start_angle":0,"sweep":360}]}`,
		`{"shapes":[{"kind":"arc","center":[0,0],"radius":500,"start_angle":0,"sweep":90,"code":"bad"}]}`,
		`{"shapes":[{"kind":"line","start":[0,0],"end":[1,0],"role":"wall"}]}`,
	} {
		t.Run(raw, func(t *testing.T) {
			var p M
			json.Unmarshal([]byte(raw), &p)
			if _, e := normalizeAIPlan(p, "", true); e == nil {
				t.Fatal("invalid accepted")
			}
		})
	}
	if _, e := nativeOfflinePlan(strings.Repeat("Vẽ cửa bản lề (0,0) rộng 900 góc 0 mở 90;", 51)); e == nil {
		t.Fatal("expanded limit")
	}
}
func TestNativeProtocolIsolation(t *testing.T) {
	raw := `{"shapes":[{"kind":"arc","center":[0,0],"radius":500,"start_angle":0,"sweep":90}]}`
	var p M
	json.Unmarshal([]byte(raw), &p)
	if _, e := normalizeAIPlan(p, ""); e == nil {
		t.Fatal("legacy widened")
	}
	if _, e := normalizeAIPlan(p, "", true); e != nil {
		t.Fatal(e)
	}
	if strings.Contains(plannerPrompt(4), `"wall"`) || !strings.Contains(plannerPrompt(4, true), `"wall"`) {
		t.Fatal("schema route")
	}
	var b bytes.Buffer
	if e := paletteCLI(strings.NewReader(`{"Action":"plan","Provider":"HNL Offline","Units":4,"Prompt":"Vẽ tường từ (0,0) đến (6000,0) dày 200"}`), &b); e != nil {
		t.Fatal(e)
	}
	var out M
	if e := json.Unmarshal(b.Bytes(), &out); e != nil || out["ok"] != true {
		t.Fatal(b.String())
	}
	if !strings.Contains(b.String(), `"role":"wall"`) {
		t.Fatal(b.String())
	}
}
func TestNativeGeometryUIContract(t *testing.T) {
	s := string(paletteSource)
	for _, v := range []string{"new Arc(P3", "HNL-AI-WALL", "HNL-AI-DOOR", "g.DrawArc(circlePen", "path.AddArc(0,0,d,d,180,90)", "path.CloseFigure()"} {
		if !strings.Contains(s, v) {
			t.Fatal(v)
		}
	}
}

func TestWallOpeningOffline(t *testing.T){
 p,e:=nativeOfflinePlan("Vẽ tường từ (0,0) đến (6000,0) dày 200 cửa cách đầu 1000 rộng 900 bản lề đầu mở 90")
 if e!=nil{t.Fatal(e)}
 ss:=p["shapes"].([]any);if len(ss)!=4{t.Fatal(ss)}
 left:=ss[0].(M);right:=ss[3].(M)
 q,_:=point(left["points"].([]any)[1]);r,_:=point(right["points"].([]any)[0])
 if q!=[2]float64{1000,100}||r!=[2]float64{1900,100}{t.Fatal(left,right)}
 leaf:=ss[1].(M);end,_:=point(leaf["end"])
 if math.Abs(end[0]-1000)>1e-8||math.Abs(end[1]-900)>1e-8||leaf["role"]!="door"||ss[2].(M)["role"]!="door"{t.Fatal(ss)}
}
func TestWallOpeningsRotatedAndSorted(t *testing.T){
 p,e:=nativeOfflinePlan("Vẽ tường từ (0,0) đến (0,6000) dày 200 cửa cách đầu 1000 rộng 900 bản lề cuối mở -90")
 if e!=nil{t.Fatal(e)}
 s:=p["shapes"].([]any);leaf:=s[1].(M);end,_:=point(leaf["end"]);h,_:=point(leaf["start"])
 if h!=[2]float64{0,1900}||math.Abs(end[0]+900)>1e-8||math.Abs(end[1]-1900)>1e-8{t.Fatal(leaf)}
 var m M;json.Unmarshal([]byte(`{"shapes":[{"kind":"wall","start":[0,0],"end":[6000,0],"thickness":200,"openings":[{"offset":3000,"width":800},{"offset":1000,"width":900}]}]}`),&m)
 p,e=expandNativePlan(m);if e!=nil||len(p["shapes"].([]any))!=3{t.Fatal(p,e)}
 middle:=p["shapes"].([]any)[1].(M)["points"].([]any);a,_:=point(middle[0]);b,_:=point(middle[1]);if a[0]!=1900||b[0]!=3000{t.Fatal(middle)}
}
func TestWallOpeningRejects(t *testing.T){
 for _,g:=range []string{
  `[{"offset":0,"width":900}]`,
  `[{"offset":5500,"width":900}]`,
  `[{"offset":1000,"width":900},{"offset":1500,"width":900}]`,
  `[{"offset":1000,"width":900,"hinge":"start"}]`,
  `[{"offset":1000,"width":900,"hinge":"end","opening":0}]`,
  `[{"offset":1000,"width":900,"code":"bad"}]`,
  `null`,
 }{t.Run(g,func(t *testing.T){var m M;json.Unmarshal([]byte(`{"shapes":[{"kind":"wall","start":[0,0],"end":[6000,0],"thickness":200,"openings":`+g+`}]}`),&m);if _,e:=expandNativePlan(m);e==nil{t.Fatal("invalid opening accepted")}})}
}
