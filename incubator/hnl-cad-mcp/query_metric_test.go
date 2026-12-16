package main

import "testing"

func TestMetricTakeoffR77(t *testing.T) {
 cases:=[]struct{name,json string;ok bool}{
 {"mm area",`{"drawing":"a.dwg","expected_units":4,"where":[{"field":"area_m2","op":"gt","value":10}],"aggregate":"area","group_by":"layer"}`,true},
 {"cm length",`{"drawing":"a.dwg","expected_units":5,"where":[{"field":"length_m","op":"between","value":1,"upper":2.5}]}`,true},
 {"feet area",`{"drawing":"a.dwg","expected_units":2,"where":[{"field":"area_m2","op":"gte","value":0}]}`,true},
 {"metres length",`{"drawing":"a.dwg","expected_units":6,"where":[{"field":"length_m","op":"eq","value":3}]}`,true},
 {"no units",`{"drawing":"a.dwg","where":[{"field":"area_m2","op":"gt","value":1}]}`,false},
 {"unitless",`{"drawing":"a.dwg","expected_units":0,"where":[{"field":"area_m2","op":"gt","value":1}]}`,false},
 {"unsupported units",`{"drawing":"a.dwg","expected_units":3,"where":[{"field":"length_m","op":"gt","value":1}]}`,false},
 {"negative threshold",`{"drawing":"a.dwg","expected_units":4,"where":[{"field":"area_m2","op":"gt","value":-1}]}`,false},
 {"invalid range",`{"drawing":"a.dwg","expected_units":4,"where":[{"field":"length_m","op":"between","value":2,"upper":1}]}`,false},
 {"native unitless remains valid",`{"drawing":"a.dwg","expected_units":0,"where":[{"field":"area","op":"gt","value":100}]}`,true},
 }
 for _,c:=range cases{t.Run(c.name,func(t *testing.T){if (validateEntityQuery(decode(c.json))==nil)!=c.ok{t.Fatal("validation mismatch")}})}
}
