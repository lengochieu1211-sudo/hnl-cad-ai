package main

import (
 "os"
 "strings"
 "testing"
)

func TestUniversalHostMatrixR105(t *testing.T) {
 expected:=[]string{"R19.0","R19.1","R20.0","R20.1","R21.0","R22.0","R23.0","R23.1","R24.0","R24.1","R24.2","R24.3","R25.0","R25.1","R26.0"}
 runtime:=[]string{"net40","net40","net45","net45","net46","net46","net47","net47","net48","net48","net48","net48","update-dependent","update-dependent","net10"}
 if len(universalHosts)!=15{t.Fatal("15 target years required")}
 for i,s:=range expected {
  t.Run(s,func(t *testing.T){
   h,ok:=universalHostForSeries(s)
   if !ok||h.Year!=2013+i||h.Runtime!=runtime[i]{t.Fatal(h,ok)}
   if h.Configured!=(h.Year==2023||h.Year==2024){t.Fatal("unverified native configuration claim",h)}
   wave:="first";if h.Year<2021{wave="legacy"};if h.Wave!=wave{t.Fatal(h)}
  })
 }
 for _,s:=range []string{"","R18.2","R26.1","R27.0","2023","R24.2x","r24.2"," R24.2"}{
  if _,ok:=universalHostForSeries(s);ok{t.Fatal("unknown series accepted",s)}
 }
}

func TestUniversalRuntimeUpdateR105(t *testing.T){
 for _,c:=range []struct{name,series string;major,minor int;want string;ok bool}{
  {"2025 base","R25.0",0,0,"net8",true},
  {"2025 before transition","R25.0",1,3,"net8",true},
  {"2025 transition","R25.0",1,4,"net10",true},
  {"2026 base","R25.1",0,0,"net8",true},
  {"2026 before transition","R25.1",1,1,"net8",true},
  {"2026 transition","R25.1",1,2,"net10",true},
  {"2027","R26.0",0,0,"net10",true},
  {"unknown update branch","R25.1",2,0,"",false},
  {"unknown base patch","R25.0",0,3,"",false},
  {"missing update","R25.0",-1,-1,"",false},
  {"negative minor","R25.1",1,-1,"",false},
  {"unknown series","R27.0",0,0,"",false},
 }{t.Run(c.name,func(t *testing.T){v,ok:=universalRuntimeForUpdate(c.series,c.major,c.minor);if v!=c.want||ok!=c.ok{t.Fatal(v,ok)}})}
}

func TestUniversalPlanningScopeR105(t *testing.T){
 for _,f:=range []string{"README.md","COMPATIBILITY_UNIVERSAL.md"}{
  b,e:=os.ReadFile(f);if e!=nil{t.Fatal(e)}
  for _,v:=range []string{"2013–2027","2021–2027","2023","not certified compatible versions"}{
   if !strings.Contains(string(b),v){t.Fatal(f,v)}
  }
 }
}
