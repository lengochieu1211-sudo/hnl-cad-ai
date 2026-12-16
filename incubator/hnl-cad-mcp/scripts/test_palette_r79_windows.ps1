$ErrorActionPreference='Stop'
$src=[IO.File]::ReadAllText((Join-Path (Split-Path $PSScriptRoot -Parent) 'Palette.cs'),[Text.Encoding]::UTF8)
$mem=[regex]::Match($src,'(?s)// BEGIN HNL_CHAT_MEMORY\s*(.*?)\s*// END HNL_CHAT_MEMORY')
$filter=[regex]::Match($src,'(?s)(public static class ModelFilter\s*\{.*?)\s*// END HNL_SESSION_FEED')
if(!$mem.Success -or !$filter.Success){throw 'Missing fixture source'}
$code="using System; using System.Collections.Generic; using System.Text; namespace Hnl.CadMcp {`n"+$mem.Groups[1].Value+"`n"+$filter.Groups[1].Value+@'
public static class R79Fixture{
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
 public static void Run(){
  var m=new ChatMemory();
  m.Add("question","answer");var first=m.Snapshot();first[0]["User"]="changed";first[0].Clear();
  Check(m.Snapshot()[0]["User"]=="question","snapshot isolated");
  for(int i=0;i<8;i++)m.Add("q"+i,"a");
  Check(m.Snapshot().Length==5&&m.Snapshot()[0]["User"]=="q3","turn cap after snapshot mutation");
  m.Add(new string('x',10000),"a");m.Add(new string('y',5000),"a");
  Check(m.Snapshot().Length==1&&m.Snapshot()[0]["User"].Length==5000,"byte budget preserved");
  m.Add(new string('z',12001),"a");Check(m.Snapshot().Length==0,"oversize clears");
  var names=new[]{"Flash","flash","Flash","Pro",null," ","Flash-2"};
  var f=ModelFilter.Match(names," FLASH ");
  Check(f.Count==3&&f[0]=="Flash"&&f[1]=="flash"&&f[2]=="Flash-2","filter order case and dedup");
  Check(ModelFilter.Match(names,null).Count==4,"empty filter");
  Check(ModelFilter.Match(names,"missing").Count==0,"no matching model");
  var large=new List<string>();for(int i=0;i<10000;i++){large.Add("model-"+i);large.Add("model-"+i);}
  var unique=ModelFilter.Match(large,"model-");
  Check(unique.Count==10000&&unique[0]=="model-0"&&unique[9999]=="model-9999","large list stable dedup");
  m.Clear();Check(m.Snapshot().Length==0,"clear");
 }
}
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Core.dll' -Language CSharp
[Hnl.CadMcp.R79Fixture]::Run()
Write-Host 'R79 standalone data helpers PASS; no AutoCAD, UI or provider request'
