param([switch]$ActualInference)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'LocalVoice.cs'),[Text.Encoding]::UTF8)
$test=@'
namespace Hnl.CadMcp {
 public static class LocalVoiceRegression {
  public static void Actual(){
   string root=LocalVoice.Root;var token=System.Threading.CancellationToken.None;LocalVoice.Verify(root,token);
   string tmp=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HnlVoiceActual-"+System.Guid.NewGuid().ToString("N"));System.IO.Directory.CreateDirectory(tmp);
   try{
    string wav=System.IO.Path.Combine(tmp,"sample.wav");
    string sample="Xin chào. Hôm nay chúng ta kiểm tra giọng nói tiếng Việt.";
    if(sample.IndexOf('\u00E0')<0||sample.IndexOf('\u1EC7')<0)throw new System.Exception("Vietnamese fixture encoding corrupted");
    LocalVoice.Synthesize(root,sample,wav,token);
    double duration=LocalVoice.WavSeconds(wav,false);if(duration<1||duration>25)throw new System.Exception("Unexpected TTS duration");
    string result=LocalVoice.Transcribe(root,wav,System.IO.Path.Combine(tmp,"transcript"),token);
    System.Console.WriteLine("Fixed synthetic sample transcript: "+result);
    string evidence=System.Environment.GetEnvironmentVariable("HNL_VOICE_EVIDENCE");
    if(!System.String.IsNullOrWhiteSpace(evidence)){System.IO.Directory.CreateDirectory(evidence);System.IO.File.Copy(wav,System.IO.Path.Combine(evidence,"sample-vi.wav"),true);System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"transcript.txt"),result,new System.Text.UTF8Encoding(false));}
    string lower=result.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormC);
    if(!lower.Contains("xin chào")&&!lower.Contains("tiếng việt")&&!lower.Contains("giọng nói"))throw new System.Exception("Vietnamese recognition did not match fixed sample");
    System.Console.WriteLine("R52 ACTUAL local Piper WAV + Whisper Vietnamese transcript PASS (fixed sample; no microphone or playback). Duration="+duration.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture));
   }finally{System.IO.Directory.Delete(tmp,true);}
  }
  public static void Run(){
   string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HnlVoiceTest-"+System.Guid.NewGuid().ToString("N"));
   System.IO.Directory.CreateDirectory(root);
   try{
    var token=System.Threading.CancellationToken.None;
    bool denied=false;try{LocalVoice.SafePath(root,"..\\outside");}catch(System.IO.InvalidDataException){denied=true;}if(!denied)throw new System.Exception("path escape");
    denied=false;try{LocalVoice.Verify(root,token);}catch(System.InvalidOperationException){denied=true;}if(!denied)throw new System.Exception("missing manifest accepted");
    using(var cancel=new System.Threading.CancellationTokenSource()){cancel.Cancel();denied=false;try{LocalVoice.Run("never-start.exe","","",new byte[0],1000,cancel.Token);}catch(System.OperationCanceledException){denied=true;}if(!denied)throw new System.Exception("cancel before process");}
    string wav=System.IO.Path.Combine(root,"sample.wav");
    using(var w=new System.IO.BinaryWriter(System.IO.File.Create(wav))){
     w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));w.Write(32036);w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);w.Write(System.Text.Encoding.ASCII.GetBytes("data"));w.Write(32000);w.Write(new byte[32000]);
    }
    if(LocalVoice.WavSeconds(wav,true)!=1)throw new System.Exception("WAV duration");
    using(var f=System.IO.File.OpenWrite(wav))f.SetLength(50);
    denied=false;try{LocalVoice.WavSeconds(wav,true);}catch(System.IO.InvalidDataException){denied=true;}if(!denied)throw new System.Exception("truncated WAV accepted");
    var ps=System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe");
    LocalVoice.Run(ps,"-NoProfile -NonInteractive -Command \"[Console]::In.ReadToEnd() | Out-Null; exit 0\"",root,System.Text.Encoding.UTF8.GetBytes("Tiếng Việt"),5000,token);
    denied=false;try{LocalVoice.Run(ps,"-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 20\"",root,new byte[0],700,token);}catch(System.TimeoutException){denied=true;}if(!denied)throw new System.Exception("deadline not enforced");
   }finally{System.IO.Directory.Delete(root,true);}
  }
 }
}
'@
Add-Type -TypeDefinition ($src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll' -Language CSharp
[Hnl.CadMcp.LocalVoiceRegression]::Run()
$tok=$null;$err=$null;[void][System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PWD 'scripts/Setup-Voice.ps1'),[ref]$tok,[ref]$err)
if($err.Count){throw 'Voice setup PowerShell syntax'}
Write-Host 'R52 local voice adapter path, WAV, worker deadline, cancellation, provisioning syntax PASS (not actual inference/audio)'

if($ActualInference){[Hnl.CadMcp.LocalVoiceRegression]::Actual()}
