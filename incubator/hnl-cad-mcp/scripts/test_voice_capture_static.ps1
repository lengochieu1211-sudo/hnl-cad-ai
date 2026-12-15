$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'LocalVoice.cs'),[Text.Encoding]::UTF8)
$test=@'
namespace Hnl.CadMcp {
 public static class VoiceCaptureR60Test {
  static void Require(bool yes,string name){if(!yes)throw new System.Exception(name);System.Console.WriteLine("PASS "+name);}
  public static void Run(){
   string dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HnlVoiceStatic-"+System.Guid.NewGuid().ToString("N"));System.IO.Directory.CreateDirectory(dir);
   try{
    byte[] quiet=new byte[32000];Require(!LocalVoice.HasSignal(quiet),"silence rejected");
    byte[] dc=new byte[32000];for(int i=0;i<dc.Length;i+=2){dc[i]=0;dc[i+1]=10;}Require(!LocalVoice.HasSignal(dc),"DC offset rejected");
    byte[] voice=new byte[32000];for(int i=0;i<voice.Length;i+=2){short v=(short)(1000*System.Math.Sin(i*.1));voice[i]=(byte)v;voice[i+1]=(byte)(v>>8);}
    Require(LocalVoice.HasSignal(voice),"nonzero AC signal accepted");
    Require(!LocalVoice.HasSignal(new byte[10]),"short audio rejected");
    string path=System.IO.Path.Combine(dir,"fixture.wav");LocalVoice.WritePcm(path,voice);
    Require(LocalVoice.WavSeconds(path,true)==1,"PCM snapshot WAV");
    byte[] saved=System.IO.File.ReadAllBytes(path);bool same=saved.Length==voice.Length+44;for(int i=0;i<voice.Length&&same;i++)same=saved[i+44]==voice[i];Require(same,"PCM sample identity");
    bool rejected=false;try{LocalVoice.WritePcm(path,quiet);}catch(System.IO.IOException){rejected=true;}Require(rejected,"no overwrite");
    rejected=false;try{LocalVoice.WritePcm(System.IO.Path.Combine(dir,"bad.wav"),new byte[4801]);}catch(System.IO.InvalidDataException){rejected=true;}Require(rejected,"odd PCM rejected");
   }finally{System.IO.Directory.Delete(dir,true);}
  }
 }
}
'@
Add-Type -TypeDefinition ($src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll' -Language CSharp
[Hnl.CadMcp.VoiceCaptureR60Test]::Run()
$ui=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
foreach($marker in @('localVoiceCancel!=null','!finish.IsSet','displayed=text;prompt.Text=text','!accepted&&!IsDisposed&&String.Equals(displayed,prompt.Text','if(localVoiceCancel!=null)return false;')){
 if(!$ui.Contains($marker)){throw ('Missing UI guard: '+$marker)}
}
Write-Host 'R60 static Voice capture and UI guard tests PASS; no microphone, AutoCAD or external engine executed'

# R61 source contract: confirmed attachment consumption must not stop the watch;
# user removal still clears previews, and live context is checked before dispatch.
if(!$ui.Contains('void ClearAttachment(){ConsumeAttachment();if(picture!=null)InvalidatePlan();}')){throw 'Manual attachment removal must invalidate'}
$consume=[regex]::Match($ui,'void ConsumeAttachment\(\)\{([^}]+)\}')
if(!$consume.Success -or $consume.Groups[1].Value -match 'InvalidatePlan|StopRevisionWatch|StartRevisionWatch'){throw 'Attachment consumption must preserve revision'}
if(!$ui.Contains('{"data",confirmedAttachmentData}};')){throw 'Confirmed attachment must use captured payload'}
if(!$ui.Contains('ConsumeAttachment();Say(')){throw 'Confirmed attachment must use consumption path'}
$plan=$ui.Substring($ui.IndexOf('async void Plan()'))
$guard=$plan.IndexOf('if(!RevisionMatches(beforeSend))')
$dispatch=$plan.IndexOf('await Task.Run(()=>Call(input,token))')
if($guard -lt 0 -or $dispatch -lt 0 -or $guard -ge $dispatch){throw 'Missing pre-dispatch revision guard'}
if(!$plan.Contains('!System.Object.ReferenceEquals(beforeSend,target)||targetUnits!=(int)beforeSend.Database.Insunits||targetLayer!=beforeSend.Database.Clayer')){throw 'Missing active drawing/units/layer guard'}
Write-Host 'R61 attachment/revision source contracts PASS (not live AutoCAD)'

# R62: compile and exercise revision gate only; no CAD/Engine/Voice process.
$revision=[regex]::Match($ui,'(?s)// BEGIN HNL_DRAWING_REVISION_GATE\s*(.*?)\s*// END HNL_DRAWING_REVISION_GATE')
if(!$revision.Success){throw 'Revision gate missing'}
$revisionCode="using System; namespace Hnl.CadMcp {"+$revision.Groups[1].Value+@'
public static class RevisionR62Test {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
 public static void Run(){
  var g=new DrawingRevisionGate();
  long a=g.Begin();Check(g.Matches(a)&&g.Reason(a)=="","initial token");
  g.Invalidate("event-A");Check(!g.Matches(a)&&g.Reason(a)=="event-A","event invalidates");
  g.Invalidate("event-B");Check(g.Reason(a)=="event-A","first reason preserved");
  long b=g.Begin();Check(!g.Matches(a)&&g.Matches(b)&&g.Reason(b)=="","new token never reuses old");
  g.Invalidate();Check(!g.Matches(b)&&g.Reason(b)!="","stop invalidates");
 }
}
}
'@
Add-Type -TypeDefinition $revisionCode
[Hnl.CadMcp.RevisionR62Test]::Run()
$consumeAt=$plan.IndexOf('ConsumeAttachment();Say(')
if($consumeAt -le $guard -or $consumeAt -ge $dispatch){throw 'Attachment must be consumed after live guard and before dispatch'}
if(!$plan.Contains('String.Equals(confirmedAttachmentData,attachmentData,StringComparison.Ordinal)')){throw 'Attachment identity guard missing'}
if(!$plan.Contains('String.Equals(Convert.ToString(input["Key"]),key.Text.Trim(),StringComparison.Ordinal)')){throw 'Credential change guard missing'}
if(!$plan.Contains('try{Busy(true);target=Context();StartRevisionWatch(target)')){throw 'Preparation reentry guard missing'}
Write-Host 'R62 revision diagnostics, consent and dispatch source contracts PASS'

# R63 synthetic local vault only; never load any real credentials.
& (Join-Path $PSScriptRoot 'test_credential_vault_windows.ps1')

& (Join-Path $PSScriptRoot 'test_ai_choice_windows.ps1')

# R65 compile only the interaction gate; no capture, CAD or external engine.
$voiceGate=[regex]::Match($ui,'(?s)// BEGIN HNL_VOICE_INTERACTION_GATE\s*(.*?)\s*// END HNL_VOICE_INTERACTION_GATE')
if(!$voiceGate.Success){throw 'Voice interaction gate missing'}
$gateCode="using System; namespace Hnl.CadMcp {"+$voiceGate.Groups[1].Value+@'
public static class VoiceInteractionR65Test {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
 public static void Run(){
  Check(VoiceInteractionGate.CanEdit(false,false),"idle edit");
  Check(!VoiceInteractionGate.CanEdit(true,false),"busy edit denied");
  Check(!VoiceInteractionGate.CanEdit(false,true),"recording edit denied");
  Check(!VoiceInteractionGate.CanStop(true,false,false),"preparation cancel only");
  Check(VoiceInteractionGate.CanStop(true,true,false),"recording stop");
  Check(!VoiceInteractionGate.CanStop(true,true,true),"finishing cancel only");
  Check(!VoiceInteractionGate.CanStop(false,true,false),"idle stop denied");
  Check(VoiceInteractionGate.CanConfirm(true,true,true,true,true,true),"unchanged approved draft");
  Check(!VoiceInteractionGate.CanConfirm(false,true,true,true,true,true),"changed document denied");
  Check(!VoiceInteractionGate.CanConfirm(true,false,true,true,true,true),"changed draft denied");
  Check(!VoiceInteractionGate.CanConfirm(true,true,false,true,true,true),"changed provider denied");
  Check(!VoiceInteractionGate.CanConfirm(true,true,true,false,true,true),"changed model denied");
  Check(!VoiceInteractionGate.CanConfirm(true,true,true,true,false,true),"changed key denied");
  Check(!VoiceInteractionGate.CanConfirm(true,true,true,true,true,false),"declined draft denied");
 }
}
}
'@
Add-Type -TypeDefinition $gateCode
[Hnl.CadMcp.VoiceInteractionR65Test]::Run()
foreach($marker in @('localVoiceReady=false;','localVoiceReady=true;UpdateVoiceUi();','if(VoiceInteractionGate.CanStop(true,localVoiceReady','attachButton.Enabled=editable&&CanAttach()','removeAttachment.Enabled=editable','String.Equals(confirmedKey,key.Text.Trim(),StringComparison.Ordinal)','if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)||BuiltInMode())return;')){
 if(!$ui.Contains($marker)){throw ('Missing voice interaction contract: '+$marker)}
}
Write-Host 'R65 voice interaction and consent source contracts PASS'

# R66: isolated reply framing and parser tests, no process or external Engine executed.
$replyGate=[regex]::Match($ui,'(?s)// BEGIN HNL_WORKER_REPLY_GUARD\s*(.*?)\s*// END HNL_WORKER_REPLY_GUARD')
if(!$replyGate.Success){throw 'Reply guard missing'}
$replyCode="using System; using System.IO; using System.Text; using System.Threading.Tasks; using System.Collections.Generic; using System.Web.Script.Serialization; namespace Hnl.CadMcp {"+$replyGate.Groups[1].Value+@'
public static class ReplyR66Test {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
 static bool Reject(Action run){try{run();return false;}catch(InvalidDataException){return true;}catch(InvalidOperationException){return true;}}
 static string Ok(string payload){return "{\"version\":\"0.4.6-test\",\"ok\":true,\"result\":"+payload+"}";}
 public static void Run(){
  Check(WorkerReplyGuard.ReadBoundedAsync(new StringReader("abc"),3).GetAwaiter().GetResult()=="abc","reply exact limit");
  Check(WorkerReplyGuard.ReadBoundedAsync(new StringReader(""),3).GetAwaiter().GetResult()=="","reply empty stream");
  Check(Reject(()=>WorkerReplyGuard.ReadBoundedAsync(new StringReader("abcd"),3).GetAwaiter().GetResult()),"reply overflow rejected");
  Check(Reject(()=>WorkerReplyGuard.Parse("{broken","plan")),"malformed JSON");
  Check(Reject(()=>WorkerReplyGuard.Parse("null","plan")),"null reply");
  Check(Reject(()=>WorkerReplyGuard.Parse("{\"version\":\"other\",\"ok\":true,\"result\":{}}","plan")),"wrong version");
  Check(Reject(()=>WorkerReplyGuard.Parse("{\"version\":\"0.4.6-test\",\"ok\":\"true\",\"result\":{}}","plan")),"nonboolean status");
  Check(Reject(()=>WorkerReplyGuard.Parse("{\"version\":\"0.4.6-test\",\"ok\":false,\"error\":\"fixture\"}","plan")),"engine failure surfaced");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("null"),"models")),"missing result");
  Check(WorkerReplyGuard.Parse(Ok("[\"model-a\",\"model-b\"]"),"models")!=null,"valid model array");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("\"model-a\""),"models")),"string not model array");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("[1]"),"models")),"nonstring model rejected");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("[\"\"]"),"models")),"empty model rejected");
  Check(WorkerReplyGuard.Parse(Ok("{\"verified\":true}"),"probe")!=null,"verified probe");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"verified\":false}"),"probe")),"unverified probe rejected");
  Check(WorkerReplyGuard.Parse(Ok("\"desktop fixture\""),"desktop_status")!=null,"desktop status text");
  Check(WorkerReplyGuard.Parse(Ok("{\"message\":\"clarification\"}"),"plan")!=null,"message plan accepted");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"message\":1}"),"plan")),"nonstring message rejected");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"message\":\"x\",\"shapes\":[]}"),"plan")),"ambiguous plan rejected");
  Check(WorkerReplyGuard.Parse(Ok("{\"shapes\":[{\"kind\":\"line\",\"start\":[0,0],\"end\":[1,1]}]}"),"plan")!=null,"structured plan");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"shapes\":[]}"),"plan")),"empty plan rejected");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"shapes\":[{}]}"),"plan")),"missing shape kind");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"shapes\":[1]}"),"plan")),"nonobject shape");
  var many=new string[513];for(int i=0;i<many.Length;i++)many[i]="{\"kind\":\"line\"}";
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"shapes\":["+String.Join(",",many)+"]}"),"plan")),"shape count bounded");
  Check(Reject(()=>WorkerReplyGuard.Parse(Ok("{\"verified\":true}"),"unknown")),"unknown action rejected");
 }
}
}
'@
Add-Type -TypeDefinition $replyCode -ReferencedAssemblies 'System.dll','System.Core.dll','System.Web.Extensions.dll'
[Hnl.CadMcp.ReplyR66Test]::Run()
if(!$ui.Contains('WorkerReplyGuard.ReadBoundedAsync(p.StandardOutput,WorkerReplyGuard.MaxChars)') -or !$ui.Contains('return WorkerReplyGuard.Parse(raw,action);')){throw 'Reply guard not connected'}
Write-Host 'R66 reply boundary source contracts PASS (no Engine or AutoCAD executed)'
