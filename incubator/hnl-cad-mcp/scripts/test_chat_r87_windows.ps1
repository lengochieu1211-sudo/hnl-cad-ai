$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($src,'(?s)// BEGIN HNL_CHAT_MEMORY\s*(.*?)\s*// END HNL_CHAT_MEMORY')
if(!$m.Success){throw 'Chat memory class missing'}
$code="using System; using System.Collections.Generic; using System.Text; namespace Hnl.CadMcp {`n"+$m.Groups[1].Value+@'
public static class R87MemoryFixture {
 static void Check(bool b,string n){if(!b)throw new Exception(n);Console.WriteLine("PASS "+n);}
 public static void Run(){
  var m=new ChatMemory();
  m.Add("Vẽ nhà 5x15m","Bố trí 2 phòng");m.Add("Thêm WC","Đã đề xuất, chưa vẽ");
  Check(m.Snapshot().Length==2,"Vietnamese follow-up retained");
  var copy=m.Snapshot();copy[0]["User"]="changed";Check(m.Snapshot()[0]["User"]=="Vẽ nhà 5x15m","snapshot isolated");
  m.Add("x\0y","answer");Check(m.Snapshot().Length==0,"NUL user clears stale pairs");
  m.Add("q","a");m.Add("q","a\0b");Check(m.Snapshot().Length==0,"NUL assistant clears stale pairs");
  m.Add("q","a");m.Add(new string((char)0xD800,1),"a");Check(m.Snapshot().Length==0,"invalid high surrogate denied");
  m.Add("q","a");m.Add("q",new string((char)0xDC00,1));Check(m.Snapshot().Length==0,"invalid low surrogate denied");
  m.Add("q","a");m.Add(new string('x',12001),"a");Check(m.Snapshot().Length==0,"oversized pair rejected early");
  m.Add("q","a");m.Add(new string('ệ',4000),"a");Check(m.Snapshot().Length==0,"UTF8 budget not UTF16 count");
  m.Add(new string('ệ',3999),"abc");Check(m.Snapshot().Length==1,"exact UTF8 budget accepted");
  m.Add("next","answer");Check(m.Snapshot().Length==1&&m.Snapshot()[0]["User"]=="next","whole old pair evicted");
  m.Add("q","\uD83D\uDE00");Check(m.Snapshot().Length==2,"valid surrogate pair accepted");
  for(int i=0;i<10;i++)m.Add("q"+i,"a");Check(m.Snapshot().Length==5&&m.Snapshot()[0]["User"]=="q5","turn cap retains newest complete pairs");
  m.Clear();Check(m.Snapshot().Length==0,"explicit new chat clears");
  m.Add("fresh","reply");Check(m.Snapshot().Length==1,"recover after clear");
 }
}
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Core.dll'
[Hnl.CadMcp.R87MemoryFixture]::Run()
function Check($b,$n){if(!$b){throw $n};Write-Host "PASS $n"}
Check ($src.Contains('if(conversationDoc!=null&&!System.Object.ReferenceEquals(conversationDoc,e.Document)){conversation.Clear();conversationDoc=null;}')) 'document switch resets history source contract'
Check ($src.Contains('if(e.Document!=null&&System.Object.ReferenceEquals(conversationDoc,e.Document)){conversation.Clear();conversationDoc=null;}')) 'closing document resets history source contract'
$start=$src.IndexOf('else reply=await Task.Run(()=>Call(input,token));')
$end=$src.IndexOf('if(reply.ContainsKey("provider_verified")',$start)
$guard=$src.Substring($start,$end-$start)
foreach($marker in @('originalPrompt,prompt.Text','input["Provider"]','input["Model"]','input["Key"]','conversation.Clear()','return;')){if(!$guard.Contains($marker)){throw "Missing post-response guard $marker"}}
Write-Host 'PASS post-response request and AI configuration guard source contract'
Write-Host 'R87 isolated chat helper and static contracts; no AutoCAD or live AI calls'
