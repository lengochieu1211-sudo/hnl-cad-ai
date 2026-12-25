$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($src,'(?s)// BEGIN HNL_NATIVE_PLAN_PREFLIGHT\s*(.*?)\s*// END HNL_NATIVE_PLAN_PREFLIGHT')
if(!$m.Success){throw 'Missing native plan preflight'}
$geom=$m.Groups[1].Value
if(([regex]::Matches($geom,'\bstatic System\.Exception Bad\(')).Count -ne 1){throw 'Exception qualification missing or ambiguous'}

# This mock supplies only the type-name collision from the real SDK.  It is
# NOT an SDK substitute or a product build.  Compile into memory, no CAD DLL,
# process launch, installer, native adapter, suspect binary, or EXE packaging.
$prefix=@'
using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Runtime;
namespace Autodesk.AutoCAD.Runtime { public class Exception : System.Exception {} }
namespace Hnl.CadMcp.NamespaceReview {
'@
$before=$prefix+$geom.Replace('static System.Exception Bad(','static Exception Bad(')+'}'
$compiler=New-Object Microsoft.CSharp.CSharpCodeProvider
try {
 $options=New-Object System.CodeDom.Compiler.CompilerParameters
 $options.GenerateExecutable=$false
 $options.GenerateInMemory=$true
 [void]$options.ReferencedAssemblies.Add('System.dll')
 [void]$options.ReferencedAssemblies.Add('System.Core.dll')
 $result=$compiler.CompileAssemblyFromSource($options,[string[]]@($before))
 if(!$result.Errors.HasErrors){throw 'Expected original unqualified signature to fail compilation'}
 $ambiguous=@($result.Errors | Where-Object {$_.ErrorNumber -eq 'CS0104'})
 $errors=@($result.Errors | Where-Object {!$_.IsWarning})
 if($ambiguous.Count -lt 1 -or $errors.Count -ne $ambiguous.Count){throw ('Expected CS0104 only, compiler returned: '+($result.Errors|Out-String))}
 Write-Host 'PASS original ambiguous Exception reproduces CS0104 in isolated namespace fixture'
} finally {$compiler.Dispose()}

$after=$prefix+$geom+@'
public static class NativePreflightNamespaceFixture {
 static Dictionary<string,object> Shape(string kind, double x,double y,double radius){
  var d=new Dictionary<string,object>{{"kind",kind},{"center",new double[]{x,y}},{"radius",radius}};
  if(kind=="arc"){d["start_angle"]=350.0;d["sweep"]=20.0;}
  return d;
 }
 static bool Valid(Dictionary<string,object> shape){try{
  NativePlanPreflight.Validate(new Dictionary<string,object>{{"shapes",new object[]{shape}}});
  return true;
 }catch(System.ArgumentException){return false;}}
 static void Check(bool ok,string name){if(!ok)throw new System.InvalidOperationException(name);Console.WriteLine("PASS "+name);}
 public static void Run(){
  Check(Valid(Shape("circle",3000,4000,500)),"native circle normal");
  Check(Valid(Shape("circle",999999995,0,5)),"native circle X extent exactly at maximum");
  Check(Valid(Shape("circle",0,-999999995,5)),"native circle Y extent exactly at minimum");
  Check(!Valid(Shape("circle",999999996,0,5)),"native circle X extent exceeds range");
  Check(!Valid(Shape("circle",0,-999999996,5)),"native circle Y extent exceeds range");
  Check(Valid(Shape("circle",0,0,1000000000)),"native circle radius exact bound");
  Check(!Valid(Shape("circle",0,0,1000000001)),"native circle radius outside bound");
  Check(!Valid(Shape("circle",0,0,0)),"native zero circle radius denied");
  Check(Valid(Shape("arc",999999995,0,5)),"native arc exact bound unchanged");
  Check(!Valid(Shape("arc",999999996,0,5)),"native arc overflow remains denied");
  Check(!Valid(Shape("circle",0,0,Double.NaN)),"native nonfinite radius denied");
 }
}
}
'@
Add-Type -TypeDefinition $after -ReferencedAssemblies 'System.dll','System.Core.dll'
Write-Host 'PASS qualified exact preflight source compiles with both exception namespaces'
[Hnl.CadMcp.NamespaceReview.NativePreflightNamespaceFixture]::Run()
Write-Host 'SOURCE-ONLY MOCK namespace test complete; real AutoCAD SDK and installer NOT built'
