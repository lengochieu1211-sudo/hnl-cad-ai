package main
import("testing";"strings")
func TestPalettePerformanceR79(t *testing.T){
 s:=string(paletteSource)
 for _,v:=range []string{"new Dictionary<string,string>(turn,StringComparer.Ordinal)","seen.Add(name)","seenModels.Add(name)","model.Items.AddRange(visible.ToArray())"}{if !strings.Contains(s,v){t.Fatal("missing",v)}}
 for _,v:=range []string{"Cài lại R58 FULL","Cài đúng R58 FULL","return turns.ToArray();"}{if strings.Contains(s,v){t.Fatal("obsolete contract",v)}}
}
