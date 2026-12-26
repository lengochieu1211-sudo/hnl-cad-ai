package main
import (
 "crypto/sha256"
 "fmt"
 "os"
 "path/filepath"
 "strings"
 "testing"
)
func TestRegistryInput(t *testing.T){
 data:="\uFEFFRegistry HKLM64 AcadLocation|R24.2|D:\\Autodesk\\AutoCAD 2023\nRegistry HKCU32 InstallLocation|R25.1|E:\\CAD 2026\n"
 rows,e:=parseRegistryCandidates(strings.NewReader(data))
 if e!=nil||len(rows)!=2||rows[0].Path!="D:\\Autodesk\\AutoCAD 2023"||rows[1].SeriesHint!="R25.1"{t.Fatalf("bad rows: %#v %v",rows,e)}
 for _,bad:=range []string{"wrong|R24.2|D:\\CAD","Registry HKLM64|R24.2|","Registry HKLM64|x|D:\\CAD",strings.Repeat("Registry H|R24.2|D:\\CAD\n",257)} {
  if _,e:=parseRegistryCandidates(strings.NewReader(bad));e==nil{t.Fatalf("accepted invalid registry data")}
 }
}
func TestDetectStandardRegistryManualAndStale(t *testing.T){
 v23:=Target{2023,"R24.2","net48",""};v26:=Target{2026,"R25.1","net8.0-windows","net10.0-windows"}
 rows:=[]cadCandidate{{"old","Registry HKCU32","R24.2"},{"D:/CAD23","Registry HKLM64","R24.2"},{"D:/CAD23","Registry HKCU64","R24.2"},{"C:/CAD26","Standard ProgramFiles","R25.1"}}
 probe:=func(c cadCandidate)(cadMatch,error){switch c.Path{
 case "D:/CAD23":return cadMatch{v23,c.Path,v23.Framework,c.Source},nil
 case "C:/CAD26":return cadMatch{v26,c.Path,v26.Framework,c.Source},nil
 default:return cadMatch{},fmt.Errorf("missing executable")
 }}
 matches,notes:=selectCAD(rows,"",probe);if len(matches)!=2||matches[0].Dir!="D:/CAD23"||len(notes)==0{t.Fatalf("unexpected %v %v",matches,notes)}
 matches,notes=selectCAD(rows,"D:/CAD23",probe);if len(matches)!=1||matches[0].Target.Year!=2023||matches[0].Source!="Manual Browse"{t.Fatalf("manual path did not select only intended host: %v %v",matches,notes)}
 matches,notes=selectCAD(rows,"invalid",probe);if len(matches)!=0||len(notes)==0{t.Fatal("invalid explicit manual path silently fell back")}
 stale:=[]cadCandidate{{"D:/CAD23","Registry HKCU64","R25.1"},{"D:/CAD23","Standard ProgramFiles","R24.2"}}
 matches,_=selectCAD(stale,"",probe);if len(matches)!=1||matches[0].Target.Year!=2023{t.Fatal("stale registry suppressed valid direct host")}
}
func TestMixedRuntimesConflict(t *testing.T){
 v:=Target{2026,"R25.1","net8.0-windows","net10.0-windows"}
 rows:=[]cadCandidate{{"D:/CAD26","Registry HKLM64","R25.1"},{"E:/CAD26","Registry HKCU64","R25.1"}}
 probe:=func(c cadCandidate)(cadMatch,error){f:=v.Framework;if strings.HasPrefix(c.Path,"E:"){f=v.Updated};return cadMatch{v,c.Path,f,c.Source},nil}
 for _,manual:=range []string{"","D:/CAD26"}{
  matches,notes:=selectCAD(rows,manual,probe);if len(matches)!=0||len(notes)==0{t.Fatal("mixed runtime same release must not install")}
 }
}
func TestOwnedBundleGuard(t *testing.T){
 target:=Target{2023,"R24.2","net48",""}
 d:=filepath.Join(t.TempDir(),bundleName(target));if e:=os.MkdirAll(filepath.Dir(dllPath(d)),0755);e!=nil{t.Fatal(e)}
 blob:=[]byte("fixture prior DLL bytes")
 os.WriteFile(dllPath(d),blob,0644)
 os.WriteFile(filepath.Join(d,"PackageContents.xml"),[]byte(manifest(target)),0644)
 info:=fmt.Sprintf("Owner=HNL.LayoutManager.System.TEST.v1\nBuild=PASS\nRuntime=PENDING\nYear=2023\nFramework=net48\nDLL_SHA256=%x\n",sha256.Sum256(blob))
 os.WriteFile(filepath.Join(d,"BUILD_INFO.txt"),[]byte(info),0644)
 fingerprint,e:=existingOwnedBundle(d,target);if e!=nil||len(fingerprint)!=64{t.Fatalf("verified current bundle rejected: %v",e)}
 os.WriteFile(filepath.Join(d,"PackageContents.xml"),[]byte(previousSystemManifest(target)),0644)
 old,e:=existingOwnedBundle(d,target);if e!=nil||len(old)!=64||old==fingerprint{t.Fatalf("exact 247da1f system upgrade manifest rejected: %v",e)}
 os.WriteFile(filepath.Join(d,"PackageContents.xml"),[]byte(strings.Replace(previousSystemManifest(target),"HNL Layout Manager","Unknown other plugin",1)),0644)
 if _,e=existingOwnedBundle(d,target);e==nil{t.Fatal("unknown manifest accepted")}
 os.WriteFile(filepath.Join(d,"PackageContents.xml"),[]byte(previousSystemManifest(target)),0644)
 os.WriteFile(filepath.Join(d,"unknown.dwg"),[]byte("must not move"),0644)
 if _,e=existingOwnedBundle(d,target);e==nil{t.Fatal("unknown files accepted")}
 os.Remove(filepath.Join(d,"unknown.dwg"))
 os.WriteFile(dllPath(d),[]byte("tampered"),0644)
 if _,e=existingOwnedBundle(d,target);e==nil{t.Fatal("altered DLL accepted")}
}
func TestSetupOptions(t *testing.T){
 o,e:=parseSetupOptions([]string{"--acad","D:\\CAD\\acad.exe","--candidates","C:\\Temp\\HNL-Layout-Candidates.txt","--inspect-report","C:\\Temp\\HNL-Layout-Plan-1.txt"})
 if e!=nil||o.manual==""||o.report==""{t.Fatal(e)}
 for _,a:=range [][]string{{"--original-profile","C:/fake"},{"--silent","yes"},{"--acad","x","--acad","y"},{"--acad","a\nb"},{"--acad"}}{if _,e=parseSetupOptions(a);e==nil{t.Fatal("unsupported args accepted")}}
}

func TestObservedExeBuildVersionsDoNotSelectSDK(t *testing.T){
 targets:=[]Target{{2023,"R24.2","net48",""},{2027,"R26.0","net10.0-windows",""}}
 for _,tc:=range []struct{year int;hint string;exeMajor,exeMinor,apiMajor,apiMinor uint32}{
  {2023,"R24.2",30,2,24,2},{2027,"R26.0",32,0,26,0},
 } {
  for _,tgt:=range targets{if seriesMatches(tgt,tc.exeMajor,tc.exeMinor){t.Fatal("fixture no longer reproduces old bug")}}
  ids:=[]sdkIdentity{{"AcMgd",tc.apiMajor,tc.apiMinor},{"AcDbMgd",tc.apiMajor,tc.apiMinor},{"AcCoreMgd",tc.apiMajor,tc.apiMinor}}
  for _,h:=range []string{tc.hint,""}{match,e:=targetFromManagedIdentities(targets,h,ids);if e!=nil||match.Year!=tc.year{t.Fatalf("valid SDK rejected %v %v",match,e)}}
  if _,e:=targetFromManagedIdentities(targets,"R25.1",ids);e==nil{t.Fatal("stale contradictory registry accepted")}
  ids[1].Name="FakeAssembly";if _,e:=targetFromManagedIdentities(targets,tc.hint,ids);e==nil{t.Fatal("renamed non-SDK DLL accepted")}
  ids[1]=sdkIdentity{"AcDbMgd",tc.apiMajor,tc.apiMinor+1};if _,e:=targetFromManagedIdentities(targets,tc.hint,ids);e==nil{t.Fatal("mixed SDK version accepted")}
 }
}

func TestAutomaticSelectsEveryValidatedYear(t *testing.T){
 a:=Target{2023,"R24.2","net48",""}
 b:=Target{2027,"R26.0","net10.0-windows",""}
 candidates:=[]cadCandidate{
  {"C:/Autodesk/AutoCAD 2023","Registry HKLM64 AcadLocation",a.Series},
  {"C:/Autodesk/AutoCAD 2027","Registry HKLM64 AcadLocation",b.Series},
  {"C:/Autodesk/AutoCAD 2023","Standard ProgramFiles",a.Series},
 }
 probe:=func(c cadCandidate)(cadMatch,error){
  v:=a;if c.SeriesHint==b.Series{v=b}
  return cadMatch{v,c.Path,v.Framework,c.Source},nil
 }
 got,_:=selectCAD(candidates,"",probe)
 if len(got)!=2||got[0].Target.Year!=2023||got[1].Target.Year!=2027{t.Fatalf("automatic did not include both unique hosts: %v",got)}
}
