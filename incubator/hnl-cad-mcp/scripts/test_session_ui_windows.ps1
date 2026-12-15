# Test exact independent UI classes; no AutoCAD runtime or live API.
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($src,'(?s)// BEGIN HNL_SESSION_FEED\s*(.*?)\s*// END HNL_SESSION_FEED')
if(-not $m.Success){throw 'Session UI classes missing'}
$code="using System; using System.Collections.Generic; using System.Drawing; using System.Windows.Forms; namespace Hnl.CadMcp {`n"+$m.Groups[1].Value+@'
public static class SessionRegression {
 static void Assert(bool ok,string note){if(!ok)throw new Exception(note);}
 public static void Run(){
  var all=new List<string>{"flash-a","PRO-b","Flash-c","flash-a"};
  var found=ModelFilter.Match(all," FLASH ");Assert(found.Count==2&&found[0]=="flash-a"&&found[1]=="Flash-c"&&all.Count==4,"model filter mutated original or lost case-insensitive matches");
  Assert(ModelFilter.Match(all,"").Count==3&&ModelFilter.Match(all,"absent").Count==0,"filter reset/empty result");
  using(var feed=new SessionFeed()){
   feed.Size=new Size(300,180);feed.CreateControl();
   feed.AppendEntry("USER","test request",true);feed.AppendEntry("HNL","test result",false);
   Assert(feed.Text.Contains("test request")&&feed.Text.Contains("test result")&&feed.ReadOnly&&!feed.DetectUrls,"feed lost entry or protection");
   feed.Select(0,4);Assert(feed.SelectionColor.ToArgb()==Color.FromArgb(250,204,21).ToArgb(),"user title color");
   for(int i=0;i<12;i++)feed.AppendEntry("HNL",new string('x',8000),false);
   Assert(feed.TextLength<=40000,"unbounded log");feed.Clear();Assert(feed.TextLength==0,"clear log");
  }
 }
}
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Drawing.dll','System.Windows.Forms.dll' -Language CSharp
[Hnl.CadMcp.SessionRegression]::Run()
Write-Host 'Standalone session feed/model filter regression PASS (not AutoCAD runtime)'
