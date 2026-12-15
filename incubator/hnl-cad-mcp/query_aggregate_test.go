package main

import "testing"

func TestQueryAggregateR56(t *testing.T) {
 cases:=[]struct{json string;ok bool}{
  {`{"drawing":"a.dwg","handles":["A1","b2"],"aggregate":"area","expected_units":5}`,true},
  {`{"drawing":"a.dwg","handles":["A1","a1"]}`,false},
  {`{"drawing":"a.dwg","handles":[]}`,false},
  {`{"drawing":"a.dwg","handles":["*"]}`,false},
  {`{"drawing":"a.dwg","handles":[12]}`,false},
  {`{"drawing":"a.dwg","aggregate":"erase"}`,false},
  {`{"drawing":"a.dwg","aggregate":null}`,false},
  {`{"drawing":"a.dwg","aggregate":"count","limit":1}`,true},
 }
 for _,c:=range cases{t.Run(c.json,func(t *testing.T){if (validate("cad_query_entities",decode(c.json))==nil)!=c.ok{t.Fatal("validation mismatch")}})}
 if validate("cad_measure_layer",decode(`{"drawing":"a.dwg","layer":"TRẦN","measure":"area","expected_units":5}`))!=nil{t.Fatal("unit guard rejected")}
 if validate("cad_measure_layer",decode(`{"drawing":"a.dwg","layer":"TRẦN","measure":"area","expected_units":5.5}`))==nil{t.Fatal("fractional units accepted")}
}
