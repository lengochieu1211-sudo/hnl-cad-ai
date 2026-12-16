$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$base=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/ModifyApproval.cs'),[Text.Encoding]::UTF8)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/AdvisoryLayerHandoff.cs'),[Text.Encoding]::UTF8)
$src=$src -replace '(?m)^using System(?:\.Collections\.Generic)?;\r?\n',''
$test=@'
namespace Hnl.CadMcp {
 public static class HandoffR100Fixture {
  static void Check(bool b,string n){if(!b)throw new Exception(n);Console.WriteLine("PASS "+n);}
  static ModifySnapshot S(){return new ModifySnapshot("local-db",7,4,true);}
  static ModifyRow R(string h="A1",string k="Line",string b="TRAN",string a="VACH"){return new ModifyRow(h,k,b,a);}
  static ModifyApproval.Ticket Begin(ModifyApproval g,ModifyRow[] remote,ModifyRow[] local,string drawing="fixture.dwg",int units=4){return AdvisoryLayerHandoff.Begin(g,drawing,units,remote,"fixture.dwg",S(),local);}
  public static void Run(){
   var g=new ModifyApproval();var rows=new[]{R(),R("A2")};
   var t=Begin(g,rows,new[]{rows[1],rows[0]});
   Check(t!=null&&t.Rows()[0].Handle=="A2","R100 exact local ordering");
   bool opened=false;Check(!g.Apply(t,false,()=>{opened=true;return null;})&&!opened,"R100 advisory never authorizes transaction");
   Check(Begin(g,rows,rows,"other.dwg")==null,"R100 wrong drawing");
   Check(Begin(g,rows,rows,units:6)==null,"R100 wrong units");
   Check(Begin(g,rows,new[]{R()})==null,"R100 missing local row");
   Check(Begin(g,rows,new[]{R(),R("A3")})==null,"R100 substituted handle");
   Check(Begin(g,rows,new[]{R(k:"Circle"),R("A2")})==null,"R100 changed kind");
   Check(Begin(g,rows,new[]{R(b:"OTHER"),R("A2")})==null,"R100 changed current layer");
   Check(Begin(g,rows,new[]{R(a:"OTHER"),R("A2")})==null,"R100 changed target layer");
   Check(Begin(g,new[]{R(),R()},rows)==null,"R100 duplicate remote");
   Check(Begin(g,rows,new[]{R(),R()})==null,"R100 duplicate local");
   Check(Begin(g,new[]{R("0A")},new[]{R("0A")})==null,"R100 invalid local canonical handle");
   t=Begin(g,rows,rows);
   Check(t!=null&&Begin(g,rows,new[]{R()})==null&&!g.Apply(t,true,()=>{opened=true;return null;})&&!opened,"R100 mismatch invalidates pending approval");
   Check(Begin(g,new[]{R(a:"TRAN")},new[]{R(a:"TRAN")})==null,"R100 no change denied");
  }
 }
}
'@
Add-Type -TypeDefinition ($base+$src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll'
[Hnl.CadMcp.HandoffR100Fixture]::Run()
$proj=[IO.File]::ReadAllText((Join-Path $PWD 'native/Hnl.CadMcp.Palette.csproj'))
if($proj.Contains('AdvisoryLayerHandoff.cs')){throw 'R100 fixture must remain isolated'}
Write-Host 'R100 isolated handoff only; no CAD, MCP apply or native execution'
