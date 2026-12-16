package main

import "testing"

func TestQueryDetailsR76(t *testing.T) {
 cases:=[]struct{name,json string;ok bool}{
 {"text",`{"drawing":"a.dwg","details":"text","handles":["A1"]}`,true},
 {"att",`{"drawing":"a.dwg","details":"attributes","handles":["A1","B2"]}`,true},
 {"missing handles",`{"drawing":"a.dwg","details":"text"}`,false},
 {"single legacy handle",`{"drawing":"a.dwg","details":"text","handle":"A1"}`,false},
 {"aggregate",`{"drawing":"a.dwg","details":"text","handles":["A1"],"aggregate":"count"}`,false},
 {"unknown",`{"drawing":"a.dwg","details":"field","handles":["A1"]}`,false},
 {"null",`{"drawing":"a.dwg","details":null,"handles":["A1"]}`,false},
 {"over limit",`{"drawing":"a.dwg","details":"text","handles":["1","2","3","4","5","6","7","8","9","A","B","C","D","E","F","10","11","12","13","14","15"]}`,false},
 }
 for _,c:=range cases{t.Run(c.name,func(t *testing.T){if (validateEntityQuery(decode(c.json))==nil)!=c.ok{t.Fatal("validation mismatch")}})}
}
