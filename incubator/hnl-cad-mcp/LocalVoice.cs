using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Security.Cryptography;
namespace Hnl.CadMcp {
 // R52 local CLI adapter. No network, no Windows language pack, no command execution
 // from model output. Only explicitly provisioned local executables, fixed arguments.
 internal static class LocalVoice {
  internal static string Root {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HNL","CAD MCP Pro","Voice-R52");}}
  const string WhisperModel="ggml-base.bin",PiperModel="vi_VN-vais1000-medium.onnx";
  const string WhisperHash="60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe",PiperHash="ec7c89e2c85f4d1edc24b6120c18aaf1bda614f06b511567eb9c7c0de15e2dab";
  internal static bool HasPack(){return File.Exists(Path.Combine(Root,"manifest.sha256"));}
  internal static string Hash(string file){using(var sha=SHA256.Create())using(var f=File.OpenRead(file))return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
  internal static string SafePath(string root,string relative){
   if(String.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative)||relative.IndexOfAny(new[]{':','\r','\n','\t'})>=0)throw new InvalidDataException("Đường dẫn gói giọng nói không hợp lệ.");
   var path=Path.GetFullPath(Path.Combine(root,relative));var prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
   if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Đường dẫn ngoài gói giọng nói.");
   return path;
  }
  static void NoLink(string path){if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Gói giọng nói chứa liên kết không hỗ trợ.");}
  internal static void Verify(string root,CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();
   if(!Directory.Exists(root))throw new InvalidOperationException("Chưa cài HNL Voice. Vào Cài đặt > Giọng nói > Cài HNL Voice.");
   NoLink(root);string manifest=Path.Combine(root,"manifest.sha256");
   if(!File.Exists(manifest)||new FileInfo(manifest).Length>1048576)throw new InvalidOperationException("Thiếu manifest HNL Voice. Cài lại gói giọng nói.");
   NoLink(manifest);
   var lines=File.ReadAllLines(manifest,Encoding.UTF8);
   if(lines.Length<2||lines.Length>6000||lines[0]!="HNL-VOICE-R52")throw new InvalidDataException("Manifest giọng nói không hợp lệ.");
   var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   for(int i=1;i<lines.Length;i++){
    cancel.ThrowIfCancellationRequested();var parts=lines[i].Split('\t');if(parts.Length!=2||parts[0].Length!=64)throw new InvalidDataException("Manifest giọng nói lỗi.");
    string path=SafePath(root,parts[1]);if(files.ContainsKey(path)||!File.Exists(path))throw new InvalidDataException("Thiếu hoặc trùng tệp giọng nói.");
    NoLink(path);for(string dir=Path.GetDirectoryName(path);!String.Equals(dir,root,StringComparison.OrdinalIgnoreCase);dir=Path.GetDirectoryName(dir)){NoLink(dir);}
    if(!String.Equals(Hash(path),parts[0],StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SHA256 gói giọng nói không khớp. Cài lại HNL Voice.");
    files.Add(path,parts[0]);
   }
   // Reject unexpected DLLs and files, including alternate directories and junctions.
   var stack=new Stack<string>();stack.Push(root);int scanned=0;
   while(stack.Count>0){cancel.ThrowIfCancellationRequested();var dir=stack.Pop();foreach(var sub in Directory.GetDirectories(dir)){NoLink(sub);if(++scanned>7000)throw new InvalidDataException("Gói giọng nói vượt giới hạn.");stack.Push(sub);}foreach(var path in Directory.GetFiles(dir)){NoLink(path);if(++scanned>7000)throw new InvalidDataException("Gói giọng nói vượt giới hạn.");if(!String.Equals(path,manifest,StringComparison.OrdinalIgnoreCase)&&!files.ContainsKey(path))throw new InvalidDataException("Gói giọng nói có tệp ngoài manifest.");}}
   foreach(var required in new[]{"whisper\\whisper-cli.exe","piper\\piper.exe","models\\"+WhisperModel,"models\\"+PiperModel,"models\\"+PiperModel+".json"})if(!files.ContainsKey(SafePath(root,required)))throw new InvalidDataException("Gói giọng nói chưa đủ engine/model.");
   if(!String.Equals(files[SafePath(root,"models\\"+WhisperModel)],WhisperHash,StringComparison.OrdinalIgnoreCase)||!String.Equals(files[SafePath(root,"models\\"+PiperModel)],PiperHash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Model tiếng Việt không đúng phiên bản.");
  }
  internal static string Quote(string path){if(path.IndexOfAny(new[]{'"','\r','\n'})>=0)throw new InvalidDataException("Tên tệp âm thanh không hợp lệ.");return "\""+path+"\"";}
  internal static void Run(string exe,string args,string cwd,byte[] input,int timeoutMs,CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();
   var psi=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=cwd,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
   using(var deadline=new CancellationTokenSource())using(var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel,deadline.Token)){
    deadline.CancelAfter(timeoutMs);
    using(var p=Process.Start(psi)){
     if(p==null)throw new InvalidOperationException("Không khởi động được HNL Voice.");
     using(linked.Token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}})){
      try{
       var stdout=p.StandardOutput.BaseStream.CopyToAsync(Stream.Null);var stderr=p.StandardError.BaseStream.CopyToAsync(Stream.Null);
       p.StandardInput.BaseStream.Write(input,0,input.Length);p.StandardInput.Close();
       while(!p.WaitForExit(80))linked.Token.ThrowIfCancellationRequested();
       while(!stdout.IsCompleted||!stderr.IsCompleted){linked.Token.ThrowIfCancellationRequested();Thread.Sleep(20);}
       linked.Token.ThrowIfCancellationRequested();stdout.GetAwaiter().GetResult();stderr.GetAwaiter().GetResult();
       if(p.ExitCode!=0)throw new InvalidOperationException("Engine giọng nói báo lỗi. Kiểm tra gói cài và CPU.");
      }catch{cancel.ThrowIfCancellationRequested();if(deadline.IsCancellationRequested)throw new TimeoutException("HNL Voice quá thời gian xử lý.");throw;}
     }
    }
   }
  }
  internal static double WavSeconds(string path,bool microphone){
   var info=new FileInfo(path);if(!info.Exists||info.Length<44||info.Length>33554432)throw new InvalidDataException("Tệp WAV không hợp lệ hoặc vượt giới hạn.");
   using(var f=info.OpenRead())using(var r=new BinaryReader(f)){
    Func<string> four=()=>Encoding.ASCII.GetString(r.ReadBytes(4));
    if(four()!="RIFF"||r.ReadUInt32()+8L!=f.Length||four()!="WAVE")throw new InvalidDataException("WAV header lỗi.");
    uint rate=0,bytes=0,data=0;ushort format=0,channels=0,bits=0,align=0;bool gotFmt=false,gotData=false;
    while(f.Position+8<=f.Length){string id=four();uint n=r.ReadUInt32();long end=f.Position+n+(n&1);
     if(end>f.Length)throw new InvalidDataException("WAV chunk lỗi.");
     if(id=="fmt "){if(gotFmt||n<16)throw new InvalidDataException("WAV format lỗi.");gotFmt=true;format=r.ReadUInt16();channels=r.ReadUInt16();rate=r.ReadUInt32();bytes=r.ReadUInt32();align=r.ReadUInt16();bits=r.ReadUInt16();}
     if(id=="data"){if(gotData)throw new InvalidDataException("WAV data lỗi.");gotData=true;data=n;}
     f.Position=end;
    }
    if(!gotFmt||!gotData||format!=1||channels!=1||bits!=16||align!=2||rate<8000||rate>48000||bytes!=rate*2||data==0||data%2!=0||microphone&&rate!=16000)throw new InvalidDataException("Yêu cầu WAV PCM mono 16-bit hợp lệ.");
    double seconds=(double)data/bytes;if(seconds<0.15||seconds>(microphone?31:240))throw new InvalidDataException("Thời lượng âm thanh không phù hợp.");return seconds;
   }
  }
  [DllImport("winmm.dll",CharSet=CharSet.Unicode,EntryPoint="mciSendStringW")]
  static extern uint Mci(string command,StringBuilder response,uint capacity,IntPtr callback);
  static void Audio(string cmd){uint code=Mci(cmd,null,0,IntPtr.Zero);if(code!=0)throw new InvalidOperationException("Thiết bị micro báo lỗi "+code+". Kiểm tra quyền micro và thiết bị mặc định.");}
  static void Record(string path,ManualResetEventSlim finish,CancellationToken cancel,Action ready){
   string alias="hnl"+Guid.NewGuid().ToString("N");bool opened=false;
   cancel.ThrowIfCancellationRequested();
   try{
    Audio("open new type waveaudio alias "+alias);opened=true;
    Audio("set "+alias+" time format ms bitspersample 16 channels 1 samplespersec 16000 alignment 2 bytespersec 32000");
    cancel.ThrowIfCancellationRequested();Audio("record "+alias);ready();
    var watch=Stopwatch.StartNew();while(watch.Elapsed.TotalSeconds<30&&!finish.Wait(80)){cancel.ThrowIfCancellationRequested();}
    cancel.ThrowIfCancellationRequested();finish.Set();Audio("stop "+alias);Audio("save "+alias+" "+Quote(path));
   }finally{if(opened){Mci("stop "+alias,null,0,IntPtr.Zero);Mci("close "+alias,null,0,IntPtr.Zero);}}
   cancel.ThrowIfCancellationRequested();WavSeconds(path,true);
  }
  static string Temp(){string p=Path.Combine(Path.GetTempPath(),"HNL-Voice-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);return p;}
  static void Clean(string path){try{Directory.Delete(path,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
  internal static string Transcribe(string root,string wav,string output,CancellationToken cancel){
   WavSeconds(wav,false);string exe=SafePath(root,"whisper\\whisper-cli.exe");
   Run(exe,"-m "+Quote(SafePath(root,"models\\"+WhisperModel))+" -f "+Quote(wav)+" -l vi -ng -t "+Math.Max(1,Math.Min(4,Environment.ProcessorCount))+" -otxt -of "+Quote(output),Path.GetDirectoryName(exe),new byte[0],120000,cancel);
   var txt=new FileInfo(output+".txt");if(!txt.Exists||txt.Length<1||txt.Length>48000)throw new InvalidDataException("Whisper chưa trả văn bản hợp lệ.");
   string result=File.ReadAllText(txt.FullName,new UTF8Encoding(false,true)).Trim();if(result.Length>4000||String.IsNullOrWhiteSpace(result))throw new InvalidDataException("Không nhận được nội dung rõ ràng.");return result;
  }
  internal static string Listen(ManualResetEventSlim finish,CancellationToken cancel,Action ready,Action processing){
   Verify(Root,cancel);cancel.ThrowIfCancellationRequested();if(finish.IsSet)throw new OperationCanceledException();
   string temp=Temp();try{string wav=Path.Combine(temp,"speech.wav");Record(wav,finish,cancel,ready);processing();return Transcribe(Root,wav,Path.Combine(temp,"text"),cancel);}finally{Clean(temp);}
  }
  internal static void Synthesize(string root,string text,string wav,CancellationToken cancel){
   if(String.IsNullOrWhiteSpace(text)||text.Length>1650)throw new InvalidDataException("Nội dung đọc vượt giới hạn.");
   string exe=SafePath(root,"piper\\piper.exe");
   Run(exe,"--model "+Quote(SafePath(root,"models\\"+PiperModel))+" --output_file "+Quote(wav),Path.GetDirectoryName(exe),new UTF8Encoding(false).GetBytes(text.Replace('\r',' ').Replace('\n',' ')+"\n"),120000,cancel);
   WavSeconds(wav,false);
  }
  internal static string Speak(string text,CancellationToken cancel){
   Verify(Root,cancel);string temp=Temp();try{
    string wav=Path.Combine(temp,"read.wav");Synthesize(Root,text,wav,cancel);double seconds=WavSeconds(wav,false);
    using(var player=new System.Media.SoundPlayer(wav)){player.Load();cancel.ThrowIfCancellationRequested();try{player.Play();var watch=Stopwatch.StartNew();while(watch.Elapsed.TotalSeconds<seconds+.3){if(cancel.WaitHandle.WaitOne(80))cancel.ThrowIfCancellationRequested();}}finally{player.Stop();}}
    return "";
   }finally{Clean(temp);}
  }
 }
}
