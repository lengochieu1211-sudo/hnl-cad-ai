$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'AiChoiceStore.cs'),[Text.Encoding]::UTF8)
$test=@'
namespace Hnl.CadMcp {
 public static class AiChoiceR64Test {
  static void Check(bool ok,string name){if(!ok)throw new System.Exception(name);System.Console.WriteLine("PASS "+name);}
  public static void Run(){
   string path=@"Software\HNL\CAD MCP Pro\Test-"+System.Guid.NewGuid().ToString("N");
   var a=new AiChoiceStore(path);string p,m;
   try{
    Check(!a.TryLoad(out p,out m),"empty preferences");
    a.Save("Gemini","models/gemini-fixture");
    var b=new AiChoiceStore(path);
    Check(b.TryLoad(out p,out m)&&p=="Gemini"&&m=="models/gemini-fixture","explicit choice restored");
    a.Save("Ollama","local-model:7b");
    Check(b.TryLoad(out p,out m)&&p=="Ollama"&&m=="local-model:7b","replace choice");
    Check(!AiChoiceStore.Valid("Demo","gemini-fixture"),"invalid offline model");
    Check(!AiChoiceStore.Valid("Other","x"),"unknown provider");
    Check(!AiChoiceStore.Valid("Gemini","https://example.test"),"reject endpoint");
    Check(!AiChoiceStore.Valid("OpenAI","sk-fixture"),"reject key-like model");
    Check(!AiChoiceStore.Valid("Gemini","x\ny"),"reject multiline");
    Check(!AiChoiceStore.Valid("Gemini",new string('a',161)),"bound model length");
    bool rejected=false;try{a.Save("Other","x");}catch(System.ArgumentException){rejected=true;}
    Check(rejected&&b.TryLoad(out p,out m)&&p=="Ollama","invalid save leaves prior selection");
    using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path,true)){
     Check(k.GetValueNames().Length==1&&k.GetValue("AiChoiceV1").ToString()=="Ollama|local-model:7b","single nonsecret value");
     k.SetValue("AiChoiceV1","Gemini|model|extra");
    }
    Check(!b.TryLoad(out p,out m),"malformed preference ignored");
    a.Forget();a.Forget();
    Check(!b.TryLoad(out p,out m),"forget idempotent");
   }finally{Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path,false);}
  }
 }
}
'@
Add-Type -TypeDefinition ($src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll' -Language CSharp
[Hnl.CadMcp.AiChoiceR64Test]::Run()
$ui=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
foreach($marker in @('provider.SelectedIndex=1;RestoreAiChoice();','!allModels.Contains(chosen)','new AiChoiceStore().Save(name,chosen)','new AiChoiceStore().Forget()','debounce.Stop();SetConnection(','!String.IsNullOrWhiteSpace(key.Text)')){
 if(!$ui.Contains($marker)){throw ('Missing AI preference contract: '+$marker)}
}
if($ui.Contains('LocalCredentialVault')){throw 'Security hold: no credential vault integration'}
Write-Host 'R64 nonsecret choice fixture and UI source contracts PASS'
