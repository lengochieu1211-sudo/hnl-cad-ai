package main

import (
 "bufio"
 "fmt"
 "io"
 "path/filepath"
 "sort"
 "strings"
)

// Sources are hints only; the probe must validate actual executable and SDK files.
type cadCandidate struct { Path, Source, SeriesHint string }
type cadMatch struct { Target Target; Dir, Framework, Source string }
type cadProbe func(cadCandidate) (cadMatch,error)

// Registry data comes from the Inno Setup read-only Autodesk product enumeration.
// It is intentionally bounded and never interpreted as a command line.
func parseRegistryCandidates(r io.Reader) ([]cadCandidate,error) {
 s:=bufio.NewScanner(io.LimitReader(r,65537));s.Buffer(make([]byte,1024),8192)
 out:=[]cadCandidate{}
 bytes:=0
 for s.Scan() {
  line:=strings.TrimPrefix(s.Text(),"\uFEFF"); bytes+=len(line)+1
  if bytes>65536 || len(out)>=256 {return nil,fmt.Errorf("registry candidate limit exceeded")}
  if strings.TrimSpace(line)=="" {continue}
  parts:=strings.SplitN(line,"|",3)
  if len(parts)!=3||!strings.HasPrefix(parts[0],"Registry ")||!strings.HasPrefix(parts[1],"R")||strings.TrimSpace(parts[2])=="" {return nil,fmt.Errorf("invalid registry candidate")}
  out=append(out,cadCandidate{strings.TrimSpace(parts[2]),parts[0],parts[1]})
 }
 if e:=s.Err();e!=nil{return nil,e}
 return out,nil
}

// Manual selection is exact; it never silently falls back to some different installed host.
func selectCAD(candidates []cadCandidate,manual string,probe cadProbe) ([]cadMatch,[]string) {
 if manual!="" {candidates=append([]cadCandidate{{manual,"Manual Browse",""}},candidates...)}
 notes:=[]string{}; matches:=map[int]cadMatch{}; conflict:=map[int]bool{}; seen:=map[string]bool{}
 var manualMatch *cadMatch
 for _,c:=range candidates {
  key:=strings.ToLower(filepath.Clean(c.Path)+"|"+c.SeriesHint)
  if seen[key] {continue}; seen[key]=true
  m,e:=probe(c)
  if e!=nil {
   notes=append(notes,fmt.Sprintf("%s | %s: %v",c.Source,c.Path,e))
   continue
  }
  if c.SeriesHint!="" && c.SeriesHint!=m.Target.Series {notes=append(notes,fmt.Sprintf("%s | %s: registry release %s differs from actual %s",c.Source,c.Path,c.SeriesHint,m.Target.Series));continue}
  if existing,ok:=matches[m.Target.Year];ok {
   if existing.Framework!=m.Framework {conflict[m.Target.Year]=true; notes=append(notes,fmt.Sprintf("AutoCAD %d: conflicting runtimes %s / %s; no bundle created for this release",m.Target.Year,existing.Framework,m.Framework))} else if !strings.EqualFold(existing.Dir,m.Dir) {notes=append(notes,fmt.Sprintf("AutoCAD %d: additional valid same-runtime host %s",m.Target.Year,m.Dir))}
  }else{matches[m.Target.Year]=m}
  if c.Source=="Manual Browse" {copy:=m;manualMatch=&copy}
 }
 years:=[]int{}; for y:=range matches {years=append(years,y)};sort.Ints(years)
 out:=[]cadMatch{}
 if manual!="" {if manualMatch!=nil&&!conflict[manualMatch.Target.Year] {out=append(out,*manualMatch)};return out,notes}
 for _,y:=range years {if !conflict[y] {out=append(out,matches[y])}}
 return out,notes
}

type setupOptions struct { manual,candidates,report,originalProfile string }
func parseSetupOptions(args []string)(setupOptions,error){
 var o setupOptions
 if len(args)>8||len(args)%2!=0{return o,fmt.Errorf("invalid installer arguments")}
 seen:=map[string]bool{}
 for i:=0;i<len(args);i+=2{
  key,value:=args[i],args[i+1]
  if seen[key]||len(value)>32767||strings.ContainsAny(value,"\r\n\x00\""){return o,fmt.Errorf("invalid installer path argument")}
  seen[key]=true
  switch key{case "--acad":o.manual=value;case "--candidates":o.candidates=value;case "--original-profile":o.originalProfile=value;case "--inspect-report":o.report=value;default:return o,fmt.Errorf("unsupported installer argument")}
 }
 return o,nil
}

// API series is determined by the three managed assembly manifests, never
// acad.exe internal build FileVersion. Registry/standard folder series is an
// independent consistency check, not an authority for selecting a binary.
var sdkDLLNames=[]string{"AcMgd","AcDbMgd","AcCoreMgd"}
type sdkIdentity struct {Name string; Major,Minor uint32}
func targetFromManagedIdentities(ts []Target,hint string,ids []sdkIdentity)(Target,error){
 if len(ids)!=len(sdkDLLNames){return Target{},fmt.Errorf("missing managed SDK identities")}
 var target Target
 for i,id:=range ids {
  if !strings.EqualFold(id.Name,sdkDLLNames[i]){return Target{},fmt.Errorf("unexpected SDK assembly: %s (expected %s)",id.Name,sdkDLLNames[i])}
  var match Target
  for _,t:=range ts {if seriesMatches(t,id.Major,id.Minor){match=t;break}}
  if match.Year==0 {return Target{},fmt.Errorf("%s managed assembly release R%d.%d unsupported",id.Name,id.Major,id.Minor)}
  if target.Year!=0&&target.Year!=match.Year{return Target{},fmt.Errorf("managed SDK release conflict: %s is %s, expected %s",id.Name,match.Series,target.Series)}
  target=match
 }
 if hint!=""&&target.Series!=hint{return Target{},fmt.Errorf("registry/folder release %s conflicts with managed SDK %s",hint,target.Series)}
 return target,nil
}
