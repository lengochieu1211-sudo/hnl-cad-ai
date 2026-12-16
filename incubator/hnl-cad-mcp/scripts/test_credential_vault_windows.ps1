$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'LocalCredentialVault.cs'),[Text.Encoding]::UTF8)
$test=@'
namespace Hnl.CadMcp {
 public static class CredentialVaultR63Test {
  static void Check(bool ok,string name){if(!ok)throw new System.Exception(name);System.Console.WriteLine("PASS "+name);}
  static bool Reject(System.Action action){try{action();return false;}catch(System.ArgumentException){return true;}catch(System.IO.IOException){return true;}catch(System.Security.Cryptography.CryptographicException){return true;}}
  public static void Run(){
   string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HnlCredentialFixture-"+System.Guid.NewGuid().ToString("N"));
   var a=new LocalCredentialVault(root);
   string sample="synthetic-fixture-only-A",other="synthetic-fixture-only-B";
   try{
    Check(a.Load("Gemini")==null&&!System.IO.Directory.Exists(root),"opt-in no storage before save");
    Check(!LocalCredentialVault.Supports("Ollama")&&!LocalCredentialVault.Supports("HNL Offline")&&!LocalCredentialVault.Supports("Demo"),"offline has no credential slot");
    Check(Reject(()=>a.Save("../Gemini",sample)),"reject unsupported provider");
    Check(Reject(()=>a.Save("Gemini"," ")),"reject blank key");
    Check(Reject(()=>a.Save("Gemini","x\ny")),"reject control characters");
    a.Save("Gemini",sample);
    var b=new LocalCredentialVault(root);
    Check(b.Load("Gemini")==sample,"current-user DPAPI round trip");
    Check(b.Load("OpenAI")==null,"provider isolation");
    string gem=System.IO.Path.Combine(root,"Gemini.dpapi"),op=System.IO.Path.Combine(root,"OpenAI.dpapi");
    byte[] enc=System.IO.File.ReadAllBytes(gem);
    Check(System.Text.Encoding.UTF8.GetString(enc).IndexOf(sample,System.StringComparison.Ordinal)<0,"no plaintext fixture on disk");
    a.Save("OpenAI",other);Check(b.Load("OpenAI")==other&&b.Load("Gemini")==sample,"separate saved providers");
    System.IO.File.Copy(gem,op,true);Check(Reject(()=>b.Load("OpenAI")),"cross-provider encrypted payload rejected");
    a.Save("OpenAI",other);a.Save("Gemini",other);
    Check(b.Load("Gemini")==other&&b.Load("OpenAI")==other,"atomic replace");
    byte[] blob=System.IO.File.ReadAllBytes(gem);blob[blob.Length/2]^=1;System.IO.File.WriteAllBytes(gem,blob);
    Check(Reject(()=>b.Load("Gemini")),"tampered credential rejected");
    a.Forget("Gemini");a.Forget("Gemini");
    Check(b.Load("Gemini")==null&&b.Load("OpenAI")==other,"forget only selected provider");
    Check(System.IO.Directory.GetFiles(root,"*.tmp").Length==0,"no owned temporary file left");
    Check(Reject(()=>a.Save("Gemini",new string('a',4097))),"reject oversized key");
    Check(Reject(()=>a.Save("Gemini"," leading")),"reject surrounding whitespace");
    a.Save("Claude","synthetic-\u1EC7");Check(b.Load("Claude")=="synthetic-\u1EC7","valid UTF8 round trip");
    System.IO.Directory.CreateDirectory(gem);
    Check(Reject(()=>b.Load("Gemini")),"directory slot fails load");
    Check(Reject(()=>a.Save("Gemini",sample)),"directory slot fails save");
    Check(Reject(()=>a.Forget("Gemini")),"directory slot fails forget");
    System.IO.Directory.Delete(gem);
    System.IO.File.WriteAllBytes(gem,new byte[0]);
    Check(Reject(()=>b.Load("Gemini")),"zero length encrypted slot rejected");
    System.IO.File.WriteAllBytes(gem,new byte[16385]);
    Check(Reject(()=>b.Load("Gemini")),"oversized encrypted slot rejected");
    a.Forget("Gemini");
    string wrongRoot=System.IO.Path.Combine(root,"wrong-root");
    System.IO.File.WriteAllText(wrongRoot,"fixture");
    var wrong=new LocalCredentialVault(wrongRoot);
    Check(Reject(()=>wrong.Load("Gemini")),"root file fails load");
    Check(Reject(()=>wrong.Save("Gemini",sample)),"root file fails save");
    Check(Reject(()=>wrong.Forget("Gemini")),"root file fails forget");
    Check(System.IO.File.ReadAllText(wrongRoot)=="fixture","wrong root preserved");
   }finally{if(System.IO.Directory.Exists(root))System.IO.Directory.Delete(root,true);}
  }
 }
}
'@
Add-Type -TypeDefinition ($src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll','System.Security.dll' -Language CSharp
[Hnl.CadMcp.CredentialVaultR63Test]::Run()
$ui=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
if($ui.Contains('LocalCredentialVault')){throw 'Security hold: no credential vault integration into Palette'}
Write-Host 'R63 isolated DPAPI synthetic fixture PASS (no real key, CAD or AI engine)'
