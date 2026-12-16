package main

import "testing"

func TestQueryGroupingR74(t *testing.T) {
 cases:=[]struct{name,json string;ok bool}{
  {"area layer",`{"drawing":"a.dwg","aggregate":"area","group_by":"layer","expected_units":4}`,true},
  {"count kind",`{"drawing":"a.dwg","aggregate":"count","group_by":"kind","limit":1}`,true},
  {"length filters",`{"drawing":"a.dwg","aggregate":"length","group_by":"layer","where":[{"field":"length","op":"gt","value":500}]}`,true},
  {"missing aggregate",`{"drawing":"a.dwg","group_by":"layer"}`,false},
  {"null group",`{"drawing":"a.dwg","aggregate":"area","group_by":null}`,false},
  {"invalid group",`{"drawing":"a.dwg","aggregate":"area","group_by":"text"}`,false},
  {"array group",`{"drawing":"a.dwg","aggregate":"area","group_by":["layer"]}`,false},
  {"invalid aggregate",`{"drawing":"a.dwg","aggregate":"erase","group_by":"layer"}`,false},
 }
 for _,c:=range cases{t.Run(c.name,func(t *testing.T){if (validateEntityQuery(decode(c.json))==nil)!=c.ok{t.Fatal("validation mismatch")}})}
}
