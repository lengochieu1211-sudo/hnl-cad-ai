package main
import("encoding/json";"strings";"testing")
func TestUnicodeMTextR25(t *testing.T){
 var p M
 json.Unmarshal([]byte(`{"shapes":[{"kind":"mtext","position":[0,0],"height":200,"width":3000,"text":"PHÒNG KHÁCH\\nDiện tích 25 m²"}]}`),&p)
 // JSON literal includes an escaped newline; validate true newline separately.
 p["shapes"].([]any)[0].(M)["text"]="PHÒNG KHÁCH\nDiện tích 25 m²"
 got,e:=normalizeAIPlan(p,"",true);if e!=nil||got["shapes"].([]any)[0].(M)["text"]!="PHÒNG KHÁCH\nDiện tích 25 m²"{t.Fatal(got,e)}
 if _,e:=normalizeAIPlan(p,"",false);e==nil{t.Fatal("legacy widened")}
 for _,bad:=range []string{"%<field>%","\x00"," "}{p["shapes"].([]any)[0].(M)["text"]=bad;if _,e:=normalizeAIPlan(p,"",true);e==nil{t.Fatal("invalid text")}}
}
func TestUnicodeBlockUIR25(t *testing.T){
 s:=string(paletteSource)
 for _,v:=range []string{`new System.Windows.Forms.OpenFileDialog`,`FileName="arial.ttf"`,`textEnt.TextStyleId=UnicodeStyle(db,tr)`,`mt.TextStyleId=UnicodeStyle(db,tr)`,`new BlockReference(center,bid){Rotation=a}`,`definitions.TryGetValue(key,out bid)`,`while(table.Has(name))`,`g.DrawString(s.Text`}{if !strings.Contains(s,v){t.Fatal(v)}}
}
