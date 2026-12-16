package main

import "testing"

func TestDrawingInventoryR78(t *testing.T) {
 cases:=[]struct{name,json string;ok bool}{
 {"layouts",`{"drawing":"a.dwg","inventory":"layouts"}`,true},
 {"xrefs page",`{"drawing":"a.dwg","inventory":"xrefs","limit":100,"offset":5000}`,true},
 {"no drawing",`{"inventory":"layouts"}`,false},
 {"no inventory",`{"drawing":"a.dwg"}`,false},
 {"sheet set unsupported",`{"drawing":"a.dwg","inventory":"sheet_set"}`,false},
 {"paths denied",`{"drawing":"a.dwg","inventory":"xrefs","include_paths":true}`,false},
 {"reload denied",`{"drawing":"a.dwg","inventory":"xrefs","reload":true}`,false},
 {"zero limit",`{"drawing":"a.dwg","inventory":"layouts","limit":0}`,false},
 {"excess limit",`{"drawing":"a.dwg","inventory":"layouts","limit":101}`,false},
 {"fractional offset",`{"drawing":"a.dwg","inventory":"layouts","offset":1.5}`,false},
 {"negative offset",`{"drawing":"a.dwg","inventory":"layouts","offset":-1}`,false},
 }
 for _,c:=range cases{t.Run(c.name,func(t *testing.T){if (validate("cad_drawing_inventory",decode(c.json))==nil)!=c.ok{t.Fatal("validation mismatch")}})}
 if drawingInventoryTool()["annotations"].(M)["readOnlyHint"]!=true{t.Fatal("not read only")}
}
