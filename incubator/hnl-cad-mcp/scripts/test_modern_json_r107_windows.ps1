$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
if($PSVersionTable.PSEdition -ne 'Core'){throw 'R107 requires modern PowerShell'}
Write-Host ("R107 isolated runtime: "+[System.Runtime.InteropServices.RuntimeInformation]::FrameworkDescription)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$guard=[regex]::Match($src,'(?s)// BEGIN HNL_WORKER_REPLY_GUARD\s*(.*?)\s*// END HNL_WORKER_REPLY_GUARD')
$preflight=[regex]::Match($src,'(?s)// BEGIN HNL_NATIVE_PLAN_PREFLIGHT\s*(.*?)\s*// END HNL_NATIVE_PLAN_PREFLIGHT')
if(!$guard.Success -or !$preflight.Success){throw 'Missing exact source guards'}
$legacy='new JavaScriptSerializer{MaxJsonLength=MaxChars,RecursionLimit=64}.Deserialize<Dictionary<string,object>>(raw)'
if(([regex]::Matches($guard.Groups[1].Value,[regex]::Escape($legacy))).Count -ne 1){throw 'Unexpected serializer contract'}
# Replace only the parser expression in this in-memory fixture, not Palette.cs.
$adapted=$guard.Groups[1].Value.Replace($legacy,'ModernWireR107.Read(raw)')
$modern=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/ModernWireR107.cs'),[Text.Encoding]::UTF8)
# Put all using directives before declarations, and retain exact guard code.
$code="using System.IO; using System.Threading.Tasks; "+$modern+" namespace Hnl.CadMcp { "+$adapted+$preflight.Groups[1].Value+@'
 public static class ModernWireRegressionR107 {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS R107 "+name);}
  static bool Reject(Action action){try{action();return false;}catch(ArgumentException){return true;}catch(InvalidDataException){return true;}}
  static string Reply(string result){return "{\"version\":\"0.4.6-test\",\"ok\":true,\"result\":"+result+"}";}
  static Dictionary<string,object> Plan(string shapes){
   return (Dictionary<string,object>)WorkerReplyGuard.Parse(Reply("{\"shapes\":"+shapes+"}"),"plan")["result"];
  }
  public static void Run(){
   var model=WorkerReplyGuard.Parse(Reply("[\"gemini-test\",\"gpt-test\"]"),"models");
   Check(((System.Collections.IList)model["result"]).Count==2,"model list");
   Check((bool)((Dictionary<string,object>)WorkerReplyGuard.Parse(Reply("{\"verified\":true}"),"probe")["result"])["verified"],"probe boolean");
   Check((string)WorkerReplyGuard.Parse(Reply("\"CAD sẵn sàng\""),"desktop_status")["result"]=="CAD sẵn sàng","Vietnamese status");
   var msg=(Dictionary<string,object>)WorkerReplyGuard.Parse(Reply("{\"message\":\"Vẽ trần thạch cao\"}"),"plan")["result"];
   Check((string)msg["message"]=="Vẽ trần thạch cao","Vietnamese plan reply");
   var valid=Plan("[{\"kind\":\"line\",\"start\":[0,0],\"end\":[12.5,1e2]}]");
   NativePlanPreflight.Validate(valid);
   var shape=(Dictionary<string,object>)((System.Collections.IList)valid["shapes"])[0];
   Check(((System.Collections.IList)shape["end"]).Count==2&&Convert.ToDouble(((System.Collections.IList)shape["end"])[0])==12.5,"normalized geometry and preflight");
   var root=ModernWireR107.Read("{\"a\":2147483648,\"b\":0.125,\"c\":null,\"d\":false}");
   Check(root["a"] is long&&root["b"] is double&&root["c"]==null&&root["d"] is bool,"primitive types");
   Check(Reject(()=>ModernWireR107.Read("{\"a\":1,\"a\":2}")),"duplicate property denied");
   Check(Reject(()=>ModernWireR107.Read("{\"nested\":{\"a\":1,\"\\u0061\":2}}")),"escaped nested duplicate denied");
   Check(Reject(()=>ModernWireR107.Read("{\"a\":1e999}")),"nonfinite numeric conversion denied");
   Check(Reject(()=>ModernWireR107.Read("{\"a\":1,}")),"trailing comma denied");
   Check(Reject(()=>ModernWireR107.Read("{/*comment*/\"a\":1}")),"comments denied");
   Check(Reject(()=>ModernWireR107.Read("[]")),"array root denied");
   Check(Reject(()=>ModernWireR107.Read("{\"a\":"+new string('[',65)+"0"+new string(']',65)+"}")),"depth limit");
   Check(Reject(()=>ModernWireR107.Read("{\"a\":[1,2]}",3)),"node limit");
   Check(ModernWireR107.Read("{\"a\":[1,2]}",4)!=null,"exact node budget");
   Check(Reject(()=>ModernWireR107.Read(new string(' ',ModernWireR107.MaxChars+1))),"character limit");
   Check(Reject(()=>ModernWireR107.Read("{\"a\":\""+new string((char)0xD800,1)+"\"}")),"invalid input UTF16 denied");
   Check(Reject(()=>WorkerReplyGuard.Parse("{\"version\":\"old\",\"ok\":true,\"result\":[]}", "models")),"worker version guard retained");
   Check(Reject(()=>WorkerReplyGuard.Parse(Reply("[123]"),"models")),"wrong model type denied");
   Check(Reject(()=>WorkerReplyGuard.Parse(Reply("{\"message\":\"x\",\"shapes\":[]}"),"plan")),"ambiguous response denied");
   Check(Reject(()=>NativePlanPreflight.Validate(Plan("[{\"kind\":\"line\",\"start\":[0,0],\"end\":[\"12\",100]}]"))),"numeric string denied by preflight");
   Check(Reject(()=>NativePlanPreflight.Validate(Plan("[{\"kind\":\"line\",\"start\":[0,0],\"end\":[1000000001,0]}]"))),"geometry range guard retained");
   Check(Reject(()=>NativePlanPreflight.Validate(Plan("[{\"kind\":\"line\",\"start\":[0,0],\"end\":[0,0]}]"))),"degenerate geometry denied");
   bool error=false;
   try{WorkerReplyGuard.Parse("{\"version\":\"0.4.6-test\",\"ok\":false,\"error\":\"fixture error\"}","plan");}catch(InvalidOperationException e){error=e.Message=="fixture error";}
   Check(error,"worker error semantics retained");
  }
 }
}
'@
Add-Type -TypeDefinition $code
[Hnl.CadMcp.ModernWireRegressionR107]::Run()
$proj=[IO.File]::ReadAllText((Join-Path $PWD 'native/Hnl.CadMcp.Palette.csproj'))
if($proj.Contains('ModernWireR107') -or $proj.Contains('System.Text.Json')){throw 'R107 must remain isolated'}
Write-Host 'FIXTURE PASS test_modern_json_r107_windows.ps1'
