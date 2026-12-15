package main
import("testing";"os";"path/filepath";"encoding/json")
func TestLibraryPlacementR42(t *testing.T){
 lib:=map[string][][][]float64{};for _,id:=range libraryIDs(){lib[id]=[][][]float64{{{0,0},{100,0},{100,20}}}}
 b,_:=json.Marshal(lib);f:=filepath.Join(t.TempDir(),"catalog.json");if e:=os.WriteFile(f,b,0600);e!=nil{t.Fatal(e)};loaded,e:=loadLibrary(f);if e!=nil{t.Fatal(e)}
 s:=M{"kind":"library_block","id":"toilet1","position":xy(100,200),"rotation":90.,"scale":1.};if v,e:=libraryPlacement(s,loaded);e!=nil||v["paths"]==nil{t.Fatal(v,e)}
 for _,bad:=range []M{{"kind":"library_block","id":"bad","position":xy(0,0),"rotation":0.,"scale":1.},{"kind":"library_block","id":"toilet1","position":xy(1e9,0),"rotation":0.,"scale":1.},{"kind":"library_block","id":"toilet1","position":xy(0,0),"rotation":0.,"scale":2.},{"kind":"library_block","id":"toilet1","position":xy(0,0),"rotation":0.,"scale":1.,"paths":[]any{}}}{if _,e:=libraryPlacement(bad,loaded);e==nil{t.Fatal("accepted",bad)}}
 if _,match,_:=libraryOffline("vẽ bồn cầu tại (10,20) rồi xóa",4);match{t.Fatal("mixed intent")}
 if _,match,e:=libraryOffline("vẽ bồn cầu tại (10,20)",0);!match||e==nil{t.Fatal("unknown units")}
}

func TestLibraryPresetFixturesR42(t *testing.T){
 h:=houseWCFixtures(3300,4800,14800);o:=officeWCFixtures(24800,33060)
 if len(h)!=2||len(o)!=2{t.Fatal("fixture count")}
 for _,s:=range append(h,o...){m:=s.(M);if m["kind"]!="library_block"||!libraryID(m["id"].(string)){t.Fatal(m)};if m["scale"]!=1.0{t.Fatal("wrong scale")}}
 if h[0].(M)["rotation"]!=90.0||o[1].(M)["rotation"]!=270.0{t.Fatal("fixture rear-wall orientation")}
}
