package main
import "testing"
func TestArchitecturalQualityR47(t *testing.T){
 if !architecturalDrawingIntent("Vẽ phòng trọ 3x4m")||architecturalDrawingIntent("Vẽ hình tròn")||architecturalDrawingIntent("Phân tích mặt bằng"){t.Fatal("scope")}
 sparse:=M{"shapes":[]any{M{"kind":"rectangle"}}};if architecturalQualityIssue("Vẽ phòng trọ",sparse)==""{t.Fatal("sparse accepted")}
 var shapes []any;for i:=0;i<8;i++{shapes=append(shapes,M{"kind":"line"})}
 shapes=append(shapes,M{"kind":"dim"},M{"kind":"text","position":xy(0,0),"height":100.0,"text":"MẶT BẰNG"},M{"kind":"text","position":xy(0,0),"height":100.0,"text":"WC"})
 if architecturalQualityIssue("Vẽ mặt bằng",M{"shapes":shapes})==""{t.Fatal("overlap missed")}
 shapes[len(shapes)-1].(M)["position"]=xy(2000,1000)
 if architecturalQualityIssue("Vẽ mặt bằng",M{"shapes":shapes})!=""{t.Fatal("clear layout rejected")}
 if architecturalQualityIssue("Vẽ mặt bằng và mặt cắt",M{"shapes":shapes})==""{t.Fatal("view missing")}
}
