$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($src,'(?s)// BEGIN HNL_WORKER_PIPE\s*(.*?)\s*// END HNL_WORKER_PIPE')
if(-not $m.Success){throw 'Worker pipe source missing'}
$code="using System; using System.Diagnostics; namespace Hnl.CadMcp {`n"+$m.Groups[1].Value+@'
public static class WorkerRegression {
 static ProcessStartInfo Start(string code){
  return new ProcessStartInfo("powershell.exe","-NoProfile -NonInteractive -Command \""+code+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
 }
 public static void Run(){
  var none=System.Threading.CancellationToken.None;
  string reply=WorkerPipe.Run(Start("[Console]::In.ReadToEnd(); Write-Output 'ok'"),new byte[0],10000,none);
  if(!reply.Contains("ok"))throw new Exception("worker success path");
  var sw=Stopwatch.StartNew();bool timed=false;
  try{WorkerPipe.Run(Start("Start-Sleep -Seconds 30"),new byte[0],1000,none);}catch(TimeoutException){timed=true;}
  if(!timed||sw.ElapsedMilliseconds>8000)throw new Exception("worker timeout not bounded");
  using(var cancel=new System.Threading.CancellationTokenSource()){
   cancel.CancelAfter(700);sw.Restart();bool stopped=false;
   try{WorkerPipe.Run(Start("Start-Sleep -Seconds 30"),new byte[0],15000,cancel.Token);}catch(OperationCanceledException){stopped=true;}
   if(!stopped||sw.ElapsedMilliseconds>8000)throw new Exception("worker cancellation not bounded");
  }
 }
}
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Core.dll' -Language CSharp
[Hnl.CadMcp.WorkerRegression]::Run()
Write-Host 'Standalone worker process deadline/cancellation PASS (not AutoCAD runtime)'
