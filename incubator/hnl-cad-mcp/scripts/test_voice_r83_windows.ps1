$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$ui=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$gate=[regex]::Match($ui,'(?s)// BEGIN HNL_VOICE_INTERACTION_GATE\s*(.*?)\s*// END HNL_VOICE_INTERACTION_GATE')
if(!$gate.Success){throw 'Voice gate missing'}
$code="using System; namespace Hnl.CadMcp {"+$gate.Groups[1].Value+@'
public static class VoiceR83Fixture {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
 public static void Run(){
  Check(VoiceInteractionGate.CanToggle(false,false,true,false),"eligible idle");
  Check(!VoiceInteractionGate.CanToggle(true,false,true,false),"busy");
  Check(!VoiceInteractionGate.CanToggle(false,true,true,false),"reading");
  Check(!VoiceInteractionGate.CanToggle(false,false,false,false),"ineligible");
  Check(!VoiceInteractionGate.CanToggle(false,false,true,true),"cancel pending");
  Check(VoiceInteractionGate.ButtonText(false,false,false,false,false)=="Nói","idle label");
  Check(VoiceInteractionGate.ButtonText(false,false,false,false,true)=="Gõ","draft label");
  Check(VoiceInteractionGate.ButtonText(true,false,false,false,true)=="Hủy","preparation label");
  Check(VoiceInteractionGate.ButtonText(true,true,false,false,true)=="Dừng","recording label");
  Check(VoiceInteractionGate.ButtonText(true,true,true,false,true)=="Hủy","finishing label");
  Check(VoiceInteractionGate.ButtonText(true,true,false,true,true)=="Đang hủy…","cancelling label");
  Check(VoiceInteractionGate.ButtonText(true,false,true,true,true)=="Đang hủy…","cancellation precedence");
 }
}
}
'@
Add-Type -TypeDefinition $code
[Hnl.CadMcp.VoiceR83Fixture]::Run()
foreach($marker in @('if(localVoiceCancel.IsCancellationRequested)return;','VoiceInteractionGate.CanToggle(busy,running,','VoiceInteractionGate.ButtonText(localVoiceCancel!=null,','System.Object.ReferenceEquals(voiceDraftDoc,e.Document)||System.Object.ReferenceEquals(readableDoc,e.Document)))StopReadAloud(true);','if(current()&&!finish.IsSet){displayed=text;prompt.Text=text','if(localVoiceCancel!=null)return false;')){
 if(!$ui.Contains($marker)){throw ('Missing R83 source contract: '+$marker)}
}
Write-Host 'R83 UI source contracts PASS (no CAD, microphone, Engine or external process executed)'
