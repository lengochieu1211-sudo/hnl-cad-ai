$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'LocalVoice.cs'),[Text.Encoding]::UTF8)
$test=@'
namespace Hnl.CadMcp {
 public static class VoiceR73Fixture {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
  static bool Reject(Action action){try{action();return false;}catch(InvalidDataException){return true;}}
  static byte[] WithTail(byte[] data,byte[] tail){
   var all=new byte[data.Length+tail.Length];Buffer.BlockCopy(data,0,all,0,data.Length);Buffer.BlockCopy(tail,0,all,data.Length,tail.Length);
   Buffer.BlockCopy(BitConverter.GetBytes(all.Length-8),0,all,4,4);return all;
  }
  public static void Run(){
   string dir=Path.Combine(Path.GetTempPath(),"HnlR73Fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
   try{
    byte[] pcm=new byte[4800];Check(!LocalVoice.HasSignal(pcm),"minimum silence rejected");
    for(int i=3200;i<pcm.Length;i+=2){short v=(short)(i%4==0?1000:-1000);pcm[i]=(byte)v;pcm[i+1]=(byte)(v>>8);}
    Check(LocalVoice.HasSignal(pcm),"short final speech tail detected");
    byte[] exact=new byte[6400];Buffer.BlockCopy(pcm,0,exact,0,pcm.Length);Check(LocalVoice.HasSignal(exact),"exact windows detected");
    byte[] dc=new byte[4800];for(int i=0;i<dc.Length;i+=2){dc[i]=10;dc[i+1]=2;}Check(!LocalVoice.HasSignal(dc),"DC offset still rejected");
    Check(!LocalVoice.HasSignal(new byte[4798]),"below minimum rejected");
    Check(!LocalVoice.HasSignal(new byte[4801]),"odd PCM rejected");
    string wav=Path.Combine(dir,"fixture.wav");LocalVoice.WritePcm(wav,pcm);Check(Math.Abs(LocalVoice.WavSeconds(wav,true)-0.15)<1e-9,"minimum PCM WAV duration");
    byte[] data=File.ReadAllBytes(wav);
    for(int i=1;i<=7;i++){File.WriteAllBytes(wav,WithTail(data,new byte[i]));Check(Reject(()=>LocalVoice.WavSeconds(wav,true)),"truncated final header "+i);}
    byte[] valid={74,85,78,75,1,0,0,0,42,0};File.WriteAllBytes(wav,WithTail(data,valid));Check(Math.Abs(LocalVoice.WavSeconds(wav,true)-0.15)<1e-9,"valid padded auxiliary chunk");
    byte[] invalid={74,85,78,75,1,0,0,0,42};File.WriteAllBytes(wav,WithTail(data,invalid));Check(Reject(()=>LocalVoice.WavSeconds(wav,true)),"missing chunk padding rejected");
   }finally{Directory.Delete(dir,true);}
  }
 }
}
'@
Add-Type -TypeDefinition ($src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll' -Language CSharp
[Hnl.CadMcp.VoiceR73Fixture]::Run()
Write-Host 'R73 synthetic PCM and WAV fixture complete; no microphone, engine, real audio or CAD execution'
