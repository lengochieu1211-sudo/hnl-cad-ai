$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$vault=[IO.File]::ReadAllText((Join-Path $root 'LocalCredentialVault.cs'),[Text.Encoding]::UTF8)
$prototype=[IO.File]::ReadAllText((Join-Path $root 'fixtures/CredentialInteraction.cs'),[Text.Encoding]::UTF8)
# using directives must precede namespace declarations
$prototype=$prototype -replace '(?m)^using System;\r?\n',''
$test=@'
namespace Hnl.CadMcp {
 public static class CredentialInteractionR81Test {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
  public static void Run(){
   string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HnlR81-"+Guid.NewGuid().ToString("N"));
   var vault=new LocalCredentialVault(root);
   var ui=new CredentialInteraction(vault);
   const string sample="synthetic-fixture-A",other="synthetic-fixture-B";
   string loaded;
   try{
    ui.ResetContext("Gemini",true);
    Check(!System.IO.Directory.Exists(root),"no automatic storage");
    Check(!ui.Load(null,true,1,out loaded)&&loaded==null,"no automatic restore");
    var ticket=ui.Begin(CredentialInteraction.Operation.Save,1);
    Check(!ui.Save(ticket,false,sample,1)&&!System.IO.Directory.Exists(root),"decline save");
    Check(!ui.Save(ticket,true,sample,1),"declined ticket consumed");
    ticket=ui.Begin(CredentialInteraction.Operation.Save,1);
    ui.ResetContext("OpenAI",true);
    Check(!ui.Save(ticket,true,sample,1)&&!System.IO.Directory.Exists(root),"provider switch invalidates");
    ui.ResetContext("Gemini",true);
    ticket=ui.Begin(CredentialInteraction.Operation.Save,1);
    Check(ui.Save(ticket,true,sample,1)&&vault.Load("Gemini")==sample,"approved save");
    Check(!ui.Save(ticket,true,other,1)&&vault.Load("Gemini")==sample,"save replay denied");
    ticket=ui.Begin(CredentialInteraction.Operation.Load,1);
    Check(ui.Load(ticket,true,1,out loaded)&&loaded==sample,"explicit restore");
    Check(!ui.Load(ticket,true,1,out loaded)&&loaded==null,"restore replay denied");
    ticket=ui.Begin(CredentialInteraction.Operation.Load,1);
    ui.ResetContext("Gemini",false);
    Check(!ui.Load(ticket,true,1,out loaded)&&loaded==null,"busy or recording transition");
    Check(ui.Begin(CredentialInteraction.Operation.Save,1)==null,"busy cannot begin");
    ui.ResetContext("Ollama",true);
    Check(ui.Begin(CredentialInteraction.Operation.Load,1)==null,"offline has no slot");
    ui.ResetContext("Gemini",true);
    ticket=ui.Begin(CredentialInteraction.Operation.Forget,1);
    Check(!ui.Save(ticket,true,other,1)&&vault.Load("Gemini")==sample,"wrong operation denied");
    Check(!ui.Forget(ticket,true,1),"wrong action consumes ticket");
    ticket=ui.Begin(CredentialInteraction.Operation.Forget,1);
    ui.Cancel();
    Check(!ui.Forget(ticket,true,1)&&vault.Load("Gemini")==sample,"cancel forget");
    ticket=ui.Begin(CredentialInteraction.Operation.Load,1);
    ui.ResetContext("Gemini",true);
    Check(!ui.Load(ticket,true,1,out loaded)&&loaded==null,"same provider context reset");
    ticket=ui.Begin(CredentialInteraction.Operation.Load,1);
    var second=ui.Begin(CredentialInteraction.Operation.Load,1);
    Check(!ui.Load(ticket,true,1,out loaded)&&!ui.Load(second,true,1,out loaded),"stale confirmation clears pending");
    ui.ResetContext("OpenAI",true);
    Check(ui.Save(ui.Begin(CredentialInteraction.Operation.Save,1),true,other,1),"second provider saved");
    ui.ResetContext("Gemini",true);
    Check(ui.Forget(ui.Begin(CredentialInteraction.Operation.Forget,1),true,1)&&vault.Load("Gemini")==null&&vault.Load("OpenAI")==other,"forget isolated");
    Check(ui.Load(ui.Begin(CredentialInteraction.Operation.Load,1),true,1,out loaded)&&loaded==null,"missing credential");
    ticket=ui.Begin(CredentialInteraction.Operation.Save,1);
    bool rejected=false;try{ui.Save(ticket,true," ",1);}catch(ArgumentException){rejected=true;}
    Check(rejected&&!ui.Save(ticket,true,sample,1),"storage failure consumes approval");
    ui.ResetContext("OpenAI",true);
    Check(ui.Begin(CredentialInteraction.Operation.Save,0)==null,"R91 missing edit revision denied");
    ticket=ui.Begin(CredentialInteraction.Operation.Save,10);
    Check(!ui.Save(ticket,true,sample,11)&&vault.Load("OpenAI")==other,"R91 input changed during save");
    Check(!ui.Save(ticket,true,sample,10),"R91 changed input consumes ticket");
    ticket=ui.Begin(CredentialInteraction.Operation.Load,20);
    Check(!ui.Load(ticket,true,21,out loaded)&&loaded==null,"R91 input changed during restore");
    ticket=ui.Begin(CredentialInteraction.Operation.Forget,30);
    Check(!ui.Forget(ticket,true,31)&&vault.Load("OpenAI")==other,"R91 input changed during forget");
    ticket=ui.Begin(CredentialInteraction.Operation.Save,40);
    Check(ui.Save(ticket,true,sample,40)&&vault.Load("OpenAI")==sample,"R91 matching revision accepted");
    var cross=false;
    var worker=new System.Threading.Thread(()=>{try{ui.ResetContext("Claude",true);}catch(InvalidOperationException){cross=true;}});
    worker.Start();worker.Join();Check(cross,"cross thread denied");
   }finally{if(System.IO.Directory.Exists(root))System.IO.Directory.Delete(root,true);}
  }
 }
}
'@
Add-Type -TypeDefinition ($vault+"`n"+$prototype+"`n"+$test) -ReferencedAssemblies 'System.dll','System.Core.dll','System.Security.dll' -Language CSharp
[Hnl.CadMcp.CredentialInteractionR81Test]::Run()
$ui=[IO.File]::ReadAllText((Join-Path $root 'Palette.cs'),[Text.Encoding]::UTF8)
$project=[IO.File]::ReadAllText((Join-Path $root 'native/Hnl.CadMcp.Palette.csproj'),[Text.Encoding]::UTF8)
if($ui.Contains('CredentialInteraction') -or $ui.Contains('LocalCredentialVault') -or $project.Contains('CredentialInteraction.cs')){throw 'Security hold: no credential interaction integration'}
Write-Host 'R81 isolated interaction PASS; no real key, CAD, engine or network'
