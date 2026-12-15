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
   for(int i=0;i<12;i++){
    feed.AppendEntry("HNL","entry-"+i+" "+new string('x',8000),false);
    Assert(feed.TextLength<=40000,"unbounded log after append "+i);
   }
   Assert(!feed.Text.Contains("test request")&&!feed.Text.Contains("entry-0 ")&&feed.Text.Contains("entry-11 ")&&feed.ReadOnly,"whole-message eviction or latest entry failed");
   for(int i=0;i<120;i++)feed.AppendEntry("HNL","short-"+i+"\r\ntext",false);
   Assert(!feed.Text.Contains("short-0\n")&&feed.Text.Contains("short-119")&&feed.TextLength<=40000,"entry count bound");
   feed.Clear();Assert(feed.TextLength==0,"clear log");
   feed.AppendEntry("USER","fresh",true);Assert(feed.Text.Contains("fresh")&&!feed.Text.Contains("short-119"),"cleared entries resurrected");
   feed.Select(0,4);Assert(feed.SelectionColor.ToArgb()==Color.FromArgb(250,204,21).ToArgb(),"user color after clear");
  }
 }
}
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Drawing.dll','System.Windows.Forms.dll' -Language CSharp
[Hnl.CadMcp.SessionRegression]::Run()
Write-Host 'Standalone session feed/model filter regression PASS (not AutoCAD runtime)'
