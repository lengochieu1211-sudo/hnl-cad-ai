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
  static void VoiceIntegrity(string dir){
   var token=CancellationToken.None;string file=Path.Combine(dir,"voice-hash.fixture");
   File.WriteAllBytes(file,new byte[]{97,98,99});
   Check(LocalVoice.BoundedHash(file,3,token)=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad","voice bounded SHA256");
   Check(Reject(()=>LocalVoice.BoundedHash(file,2,token)),"voice hash oversize rejected");
   using(var cancelled=new CancellationTokenSource()){cancelled.Cancel();bool denied=false;try{LocalVoice.BoundedHash(file,3,cancelled.Token);}catch(OperationCanceledException){denied=true;}Check(denied,"voice hash cancellation");}
   File.WriteAllText(file,"HNL-VOICE-R52\nfixture\n",new UTF8Encoding(false));
   var lines=LocalVoice.ReadVoiceManifest(file,token);Check(lines.Length==2&&lines[0]=="HNL-VOICE-R52","voice manifest UTF8 read");
   File.WriteAllText(file,"HNL-VOICE-R52\r\nfixture\r\n",new UTF8Encoding(true));lines=LocalVoice.ReadVoiceManifest(file,token);Check(lines.Length==2&&lines[0]=="HNL-VOICE-R52","voice manifest UTF8 BOM supported");
   File.WriteAllBytes(file,new byte[]{255,254,0,0});Check(Reject(()=>LocalVoice.ReadVoiceManifest(file,token)),"voice manifest invalid UTF8 rejected");
   using(var f=File.OpenWrite(file))f.SetLength(1048577);Check(Reject(()=>LocalVoice.ReadVoiceManifest(file,token)),"voice manifest oversize rejected");
   var excessive=new StringBuilder();for(int i=0;i<6001;i++)excessive.Append("x\n");File.WriteAllText(file,excessive.ToString(),new UTF8Encoding(false));Check(Reject(()=>LocalVoice.ReadVoiceManifest(file,token)),"voice manifest line limit");
   var pins=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
    {LocalVoice.SafePath(dir,"models\\ggml-base.bin"),"60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"},
    {LocalVoice.SafePath(dir,"models\\vi_VN-vais1000-medium.onnx"),"ec7c89e2c85f4d1edc24b6120c18aaf1bda614f06b511567eb9c7c0de15e2dab"},
    {LocalVoice.SafePath(dir,"models\\vi_VN-vais1000-medium.onnx.json"),"fafb9da1354ed4b77c31af228ed41fb41cd825c14cffa105454b25e6ae751ee0"},
    {LocalVoice.SafePath(dir,"models\\MODEL_CARD"),"302db8a930ffc2b1c2181db26deaf8272116eca2b08b8f80da6375b0a994af7b"}};
   LocalVoice.VerifyPinnedVoiceFiles(dir,pins);Check(true,"all four voice model pins accepted");
   foreach(var entry in pins){var changed=new Dictionary<string,string>(pins,StringComparer.OrdinalIgnoreCase);changed[entry.Key]=new string('0',64);Check(Reject(()=>LocalVoice.VerifyPinnedVoiceFiles(dir,changed)),"wrong pinned voice asset rejected "+Path.GetFileName(entry.Key));changed.Remove(entry.Key);Check(Reject(()=>LocalVoice.VerifyPinnedVoiceFiles(dir,changed)),"missing pinned voice asset rejected "+Path.GetFileName(entry.Key));}
  }
  public static void Run(){
   string dir=Path.Combine(Path.GetTempPath(),"HnlR73Fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
   try{
    VoiceIntegrity(dir);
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
