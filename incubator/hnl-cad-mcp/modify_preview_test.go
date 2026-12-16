package main

import "testing"

func TestModifyPreviewR75(t *testing.T) {
 cases:=[]struct{name,json string;ok bool}{
 {"valid",`{"drawing":"a.dwg","expected_units":4,"target_layer":"VACH","targets":[{"handle":"A1","expected_layer":"TRAN"}]}`,true},
 {"missing units",`{"drawing":"a.dwg","target_layer":"VACH","targets":[{"handle":"A1","expected_layer":"TRAN"}]}`,false},
 {"fractional units",`{"drawing":"a.dwg","expected_units":4.5,"target_layer":"VACH","targets":[{"handle":"A1","expected_layer":"TRAN"}]}`,false},
 {"wildcard",`{"drawing":"a.dwg","expected_units":4,"target_layer":"*","targets":[{"handle":"A1","expected_layer":"TRAN"}]}`,false},
 {"xref layer",`{"drawing":"a.dwg","expected_units":4,"target_layer":"xref|A","targets":[{"handle":"A1","expected_layer":"TRAN"}]}`,false},
 {"duplicate",`{"drawing":"a.dwg","expected_units":4,"target_layer":"VACH","targets":[{"handle":"A1","expected_layer":"TRAN"},{"handle":"a1","expected_layer":"TRAN"}]}`,false},
 {"leading zero",`{"drawing":"a.dwg","expected_units":4,"target_layer":"VACH","targets":[{"handle":"0A1","expected_layer":"TRAN"}]}`,false},
 {"missing old layer",`{"drawing":"a.dwg","expected_units":4,"target_layer":"VACH","targets":[{"handle":"A1"}]}`,false},
 {"empty targets",`{"drawing":"a.dwg","expected_units":4,"target_layer":"VACH","targets":[]}`,false},
 {"apply forbidden",`{"drawing":"a.dwg","expected_units":4,"target_layer":"VACH","targets":[{"handle":"A1","expected_layer":"TRAN"}],"apply":true}`,false},
 }
 for _,c:=range cases{t.Run(c.name,func(t *testing.T){if (validate("cad_preview_modify",decode(c.json))==nil)!=c.ok{t.Fatal("validation mismatch")}})}
 if modifyPreviewTool()["annotations"].(M)["readOnlyHint"]!=true{t.Fatal("not read only")}
 if validate("cad_apply_modify",M{})==nil{t.Fatal("unexpected write tool")}
}
