$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($src,'(?s)// BEGIN HNL_CHAT_MEMORY\s*(.*?)\s*// END HNL_CHAT_MEMORY')
if(-not $m.Success){throw 'Chat memory class missing'}
$code="using System; using System.Collections.Generic; using System.Text; namespace Hnl.CadMcp {`n"+$m.Groups[1].Value+@'
public static class MemoryRegression {
 public static void Run(){
  var m=new ChatMemory();
  m.Add("request", "question");var s=m.Snapshot();if(s.Length!=1||s[0]["User"]!="request"||s[0]["Assistant"]!="question")throw new Exception("pair lost");
  for(int i=0;i<8;i++)m.Add("request-"+i,"answer");s=m.Snapshot();if(s.Length!=5||s[0]["User"]!="request-3"||s[4]["User"]!="request-7")throw new Exception("turn cap");
  m.Add(new string('x',10000),"answer");m.Add(new string('y',5000),"answer");s=m.Snapshot();if(s.Length!=1||s[0]["User"].Length!=5000)throw new Exception("byte budget");
  m.Clear();if(m.Snapshot().Length!=0)throw new Exception("reset");
 }
}
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Core.dll' -Language CSharp
[Hnl.CadMcp.MemoryRegression]::Run()
Write-Host 'Standalone bounded chat memory regression PASS (not AutoCAD runtime)'
