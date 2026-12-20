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
  const string PiperConfigHash="fafb9da1354ed4b77c31af228ed41fb41cd825c14cffa105454b25e6ae751ee0",ModelCardHash="302db8a930ffc2b1c2181db26deaf8272116eca2b08b8f80da6375b0a994af7b";
  const long VoiceFileLimit=500L*1024*1024;
  const int ManifestLimit=1048576;
  internal static bool HasPack(){return File.Exists(Path.Combine(Root,"manifest.sha256"));}
  // The local manifest is not a trust anchor. Hash only bounded regular files,
  // keep cancellation responsive, and deny detected read/length changes.
  internal static string BoundedHash(string file,long limit,CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();NoLink(file);
   using(var sha=SHA256.Create())using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
    long length=f.Length;if(length<0||length>limit)throw new InvalidDataException("Tệp giọng nói vượt giới hạn.");
    byte[] buffer=new byte[65536];long total=0;int n;
    while((n=f.Read(buffer,0,buffer.Length))!=0){cancel.ThrowIfCancellationRequested();total+=n;if(total>length||total>limit)throw new InvalidDataException("Tệp giọng nói đã thay đổi.");sha.TransformBlock(buffer,0,n,buffer,0);}
    cancel.ThrowIfCancellationRequested();if(total!=length||f.Length!=length)throw new InvalidDataException("Tệp giọng nói đã thay đổi.");
    sha.TransformFinalBlock(buffer,0,0);return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
   }
  }
  internal static string[] ReadVoiceManifest(string file,CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();NoLink(file);
   using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
    long length=f.Length;if(length<1||length>ManifestLimit)throw new InvalidDataException("Manifest giọng nói vượt giới hạn.");
    var data=new byte[(int)length];int offset=0;
    while(offset<data.Length){cancel.ThrowIfCancellationRequested();int n=f.Read(data,offset,data.Length-offset);if(n==0)throw new InvalidDataException("Manifest giọng nói đã thay đổi.");offset+=n;}
    if(f.ReadByte()!=-1||f.Length!=length)throw new InvalidDataException("Manifest giọng nói đã thay đổi.");
    cancel.ThrowIfCancellationRequested();
    string text;try{text=new UTF8Encoding(false,true).GetString(data);}catch(DecoderFallbackException){throw new InvalidDataException("Manifest giọng nói phải là UTF-8.");}
    if(text.StartsWith("\uFEFF",StringComparison.Ordinal))text=text.Substring(1);
    var lines=new List<string>();using(var reader=new StringReader(text)){string line;while((line=reader.ReadLine())!=null){cancel.ThrowIfCancellationRequested();if(lines.Count>=6000)throw new InvalidDataException("Manifest giọng nói quá nhiều dòng.");lines.Add(line);}}
    return lines.ToArray();
   }
  }
  // Match the four independently pinned model assets in voice_setup.go. These
  // checks do not establish executable/DLL provenance from a local manifest.
  internal static void VerifyPinnedVoiceFiles(string root,Dictionary<string,string> files){
   var expected=new Dictionary<string,string>{{"models\\"+WhisperModel,WhisperHash},{"models\\"+PiperModel,PiperHash},{"models\\"+PiperModel+".json",PiperConfigHash},{"models\\MODEL_CARD",ModelCardHash}};
   foreach(var item in expected){string actual;if(!files.TryGetValue(SafePath(root,item.Key),out actual)||!String.Equals(actual,item.Value,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Model hoặc cấu hình giọng nói không đúng phiên bản.");}
  }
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
   var lines=ReadVoiceManifest(manifest,cancel);
   if(lines.Length<2||lines.Length>6000||lines[0]!="HNL-VOICE-R52")throw new InvalidDataException("Manifest giọng nói không hợp lệ.");
   var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   for(int i=1;i<lines.Length;i++){
    cancel.ThrowIfCancellationRequested();var parts=lines[i].Split('\t');if(parts.Length!=2||parts[0].Length!=64)throw new InvalidDataException("Manifest giọng nói lỗi.");
    string path=SafePath(root,parts[1]);if(files.ContainsKey(path)||!File.Exists(path))throw new InvalidDataException("Thiếu hoặc trùng tệp giọng nói.");
    NoLink(path);for(string dir=Path.GetDirectoryName(path);!String.Equals(dir,root,StringComparison.OrdinalIgnoreCase);dir=Path.GetDirectoryName(dir)){NoLink(dir);}
    if(!String.Equals(BoundedHash(path,VoiceFileLimit,cancel),parts[0],StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SHA256 gói giọng nói không khớp. Cài lại HNL Voice.");
    files.Add(path,parts[0]);
   }
   // Reject unexpected DLLs and files, including alternate directories and junctions.
   var stack=new Stack<string>();stack.Push(root);int scanned=0;
   while(stack.Count>0){cancel.ThrowIfCancellationRequested();var dir=stack.Pop();foreach(var sub in Directory.GetDirectories(dir)){NoLink(sub);if(++scanned>7000)throw new InvalidDataException("Gói giọng nói vượt giới hạn.");stack.Push(sub);}foreach(var path in Directory.GetFiles(dir)){NoLink(path);if(++scanned>7000)throw new InvalidDataException("Gói giọng nói vượt giới hạn.");if(!String.Equals(path,manifest,StringComparison.OrdinalIgnoreCase)&&!files.ContainsKey(path))throw new InvalidDataException("Gói giọng nói có tệp ngoài manifest.");}}
   foreach(var required in new[]{"whisper\\whisper-cli.exe","piper\\piper.exe","models\\"+WhisperModel,"models\\"+PiperModel,"models\\"+PiperModel+".json"})if(!files.ContainsKey(SafePath(root,required)))throw new InvalidDataException("Gói giọng nói chưa đủ engine/model.");
   VerifyPinnedVoiceFiles(root,files);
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
    if(f.Position!=f.Length)throw new InvalidDataException("WAV chunk header bị thiếu.");
    if(!gotFmt||!gotData||format!=1||channels!=1||bits!=16||align!=2||rate<8000||rate>48000||bytes!=rate*2||data==0||data%2!=0||microphone&&rate!=16000)throw new InvalidDataException("Yêu cầu WAV PCM mono 16-bit hợp lệ.");
    double seconds=(double)data/bytes;if(seconds<0.15||seconds>(microphone?31:240))throw new InvalidDataException("Thời lượng âm thanh không phù hợp.");return seconds;
   }
  }
  // R60: bounded PCM capture. Queue all 30 seconds up front so preview
  // decoding cannot interrupt the microphone or create gaps at chunk boundaries.
  const int CaptureRate=16000,CaptureBytes=32000,BufferBytes=16000,BufferCount=60;
  [StructLayout(LayoutKind.Sequential,Pack=2)]
  struct WaveFormat { public ushort Format,Channels; public uint Rate,Bytes; public ushort Align,Bits,Extra; }
  [StructLayout(LayoutKind.Sequential)]
  struct WaveHeader { public IntPtr Data; public uint Length,Recorded; public UIntPtr User; public uint Flags,Loops; public IntPtr Next; public UIntPtr Reserved; }
  [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr handle,uint device,ref WaveFormat format,IntPtr callback,IntPtr instance,uint flags);
  [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr handle);
  [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr handle);
  [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr handle,IntPtr header,uint size);
  [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr handle);
  static void CheckAudio(uint code){if(code!=0)throw new InvalidOperationException("Thiết bị micro báo lỗi "+code+". Kiểm tra quyền micro và thiết bị mặc định.");}
  // The recorder owns fixed buffers until the driver confirms they are unprepared.
  sealed class CaptureBuffer {
   internal IntPtr Header,Data; internal bool Prepared;
   internal void Allocate(){
    Data=Marshal.AllocHGlobal(BufferBytes);Header=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WaveHeader)));
    Marshal.StructureToPtr(new WaveHeader{Data=Data,Length=BufferBytes},Header,false);
   }
   internal void Free(){if(Header!=IntPtr.Zero)Marshal.FreeHGlobal(Header);if(Data!=IntPtr.Zero)Marshal.FreeHGlobal(Data);Header=Data=IntPtr.Zero;}
  }
  internal static void WritePcm(string path,byte[] pcm){
   if(pcm==null||pcm.Length<4800||pcm.Length>CaptureBytes*30||pcm.Length%2!=0)throw new InvalidDataException("Dữ liệu micro không đủ hoặc vượt giới hạn.");
   using(var w=new BinaryWriter(File.Open(path,FileMode.CreateNew))){
    w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(pcm.Length+36);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);
    w.Write((short)1);w.Write((short)1);w.Write(CaptureRate);w.Write(CaptureBytes);w.Write((short)2);w.Write((short)16);
    w.Write(Encoding.ASCII.GetBytes("data"));w.Write(pcm.Length);w.Write(pcm);
   }
  }
  internal static bool HasSignal(byte[] pcm){
   if(pcm==null||pcm.Length<4800||pcm.Length%2!=0)return false;
   // Very low level guard, not speech activity detection: reject near-digital silence.
   // Per-window AC energy avoids treating DC offset as speech.
   // Include an overlapping final 100 ms window; a partial tail was previously ignored.
   int last=pcm.Length-3200;
   for(int offset=0;;offset=Math.Min(offset+3200,last)){
    double sum=0,squares=0;
    for(int j=offset;j<offset+3200;j+=2){short v=unchecked((short)(pcm[j]|(pcm[j+1]<<8)));sum+=v;squares+=(double)v*v;}
    double mean=sum/1600.0;if(squares/1600.0-mean*mean>=32.0*32.0)return true;
    if(offset==last)break;
   }
   return false;
  }
  static byte[] Capture(ManualResetEventSlim finish,CancellationToken cancel,Action ready,Action<byte[]> snapshot){
   var format=new WaveFormat{Format=1,Channels=1,Rate=CaptureRate,Bytes=CaptureBytes,Align=2,Bits=16};
   var buffers=new List<CaptureBuffer>();IntPtr handle=IntPtr.Zero;uint size=(uint)Marshal.SizeOf(typeof(WaveHeader));int next=0,lastPreview=0;
   using(var pcm=new MemoryStream(CaptureBytes*30)){
    Action drain=()=>{
     while(next<buffers.Count){
      var h=(WaveHeader)Marshal.PtrToStructure(buffers[next].Header,typeof(WaveHeader));
      if((h.Flags&1)==0)break;
      if(h.Recorded>BufferBytes||h.Recorded%2!=0)throw new InvalidDataException("Bộ đệm micro không hợp lệ.");
      int length=(int)h.Recorded;if(length>0){byte[] data=new byte[length];Marshal.Copy(buffers[next].Data,data,0,length);pcm.Write(data,0,length);}
      next++;
     }
    };
    try{
     cancel.ThrowIfCancellationRequested();
     CheckAudio(waveInOpen(out handle,0xffffffff,ref format,IntPtr.Zero,IntPtr.Zero,0));
     for(int i=0;i<BufferCount;i++){
      cancel.ThrowIfCancellationRequested();var b=new CaptureBuffer();buffers.Add(b);b.Allocate();
      CheckAudio(waveInPrepareHeader(handle,b.Header,size));b.Prepared=true;CheckAudio(waveInAddBuffer(handle,b.Header,size));
     }
     cancel.ThrowIfCancellationRequested();if(finish.IsSet)throw new OperationCanceledException();
     CheckAudio(waveInStart(handle));ready();var watch=Stopwatch.StartNew();
     while(!finish.IsSet&&watch.Elapsed.TotalSeconds<30&&next<BufferCount){
      cancel.ThrowIfCancellationRequested();drain();
      if(pcm.Length-lastPreview>=4*CaptureBytes){lastPreview=(int)pcm.Length;snapshot(pcm.ToArray());}
      finish.Wait(60);
     }
     cancel.ThrowIfCancellationRequested();finish.Set();CheckAudio(waveInReset(handle));drain();cancel.ThrowIfCancellationRequested();return pcm.ToArray();
    }finally{
     if(handle!=IntPtr.Zero)waveInReset(handle);
     foreach(var b in buffers){
      // If a driver refuses to release a queued buffer, do not free memory it might still access.
      if(!b.Prepared||handle!=IntPtr.Zero&&waveInUnprepareHeader(handle,b.Header,size)==0)b.Free();
     }
     if(handle!=IntPtr.Zero)waveInClose(handle);
    }
   }
  }
  static string Temp(){string p=Path.Combine(Path.GetTempPath(),"HNL-Voice-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);return p;}
  static void Clean(string path){try{Directory.Delete(path,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
  internal static string Transcribe(string root,string wav,string output,CancellationToken cancel,bool preview=false){
   WavSeconds(wav,false);string exe=SafePath(root,"whisper\\whisper-cli.exe");
   Run(exe,"-m "+Quote(SafePath(root,"models\\"+WhisperModel))+" -f "+Quote(wav)+" -l vi -ng -nt -sns --beam-size "+(preview?1:5)+" -t "+Math.Max(1,Math.Min(4,Environment.ProcessorCount))+" --prompt "+Quote("AutoCAD, layer, Hatch, Polyline, Block, Attribute, MText, DIM, Xref, MEP.")+" -otxt -of "+Quote(output),Path.GetDirectoryName(exe),new byte[0],preview?20000:120000,cancel);
   var txt=new FileInfo(output+".txt");if(!txt.Exists||txt.Length<1||txt.Length>48000)throw new InvalidDataException("Whisper chưa trả văn bản hợp lệ.");
   string result=File.ReadAllText(txt.FullName,new UTF8Encoding(false,true)).Trim();if(result.Length>4000||String.IsNullOrWhiteSpace(result))throw new InvalidDataException("Không nhận được nội dung rõ ràng.");return result;
  }
  internal static string Listen(ManualResetEventSlim finish,CancellationToken cancel,Action ready,Action processing,Action<string> preview){
   Verify(Root,cancel);cancel.ThrowIfCancellationRequested();if(finish.IsSet)throw new OperationCanceledException();
   string temp=Temp();
   using(var previewCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
    Task worker=null;int sequence=0;
    try{
     var pcm=Capture(finish,cancel,ready,bytes=>{
      if(preview==null||!HasSignal(bytes)||worker!=null&&!worker.IsCompleted)return;
      int id=++sequence;
      worker=Task.Run(()=>{
       string part=Path.Combine(temp,"preview-"+id),wav=part+".wav";
       try{WritePcm(wav,bytes);string text=Transcribe(Root,wav,part,previewCancel.Token,true);
        if(!previewCancel.IsCancellationRequested&&!finish.IsSet)preview(text);
       }catch(OperationCanceledException){}catch(InvalidDataException){}catch(TimeoutException){}catch(InvalidOperationException){}catch(IOException){}
       finally{try{File.Delete(wav);File.Delete(part+".txt");}catch(IOException){}catch(UnauthorizedAccessException){}}
      });
     });
     previewCancel.Cancel();if(worker!=null)worker.GetAwaiter().GetResult();worker=null;
     cancel.ThrowIfCancellationRequested();processing();
     if(!HasSignal(pcm))throw new InvalidDataException("Micro không thu được tín hiệu rõ. Kiểm tra thiết bị hoặc mức âm lượng đầu vào.");
     string finalWav=Path.Combine(temp,"speech.wav");WritePcm(finalWav,pcm);
     return Transcribe(Root,finalWav,Path.Combine(temp,"text"),cancel);
    }finally{previewCancel.Cancel();try{if(worker!=null)worker.GetAwaiter().GetResult();}finally{Clean(temp);}}
   }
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
