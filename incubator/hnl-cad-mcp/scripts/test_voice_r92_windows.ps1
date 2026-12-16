$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$ui=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($ui,'(?s)// BEGIN HNL_READ_TEXT_PREPARE\s*(.*?)\s*// END HNL_READ_TEXT_PREPARE')
$limit=[regex]::Match($ui,'internal const int MaxChars=1600;')
if(!$m.Success -or !$limit.Success){throw 'Read text helper missing'}
$code="using System; namespace Hnl.CadMcp { internal static class ReadFixture { "+$limit.Value+$m.Groups[1].Value+" }"+@'
public static class VoiceR92Fixture {
 static void Check(bool ok,string n){if(!ok)throw new Exception(n);Console.WriteLine("PASS "+n);}
 public static void Run(){
  Check(ReadFixture.Prepare("  Tiếng Việt\nDòng 2  ")=="Tiếng Việt Dòng 2","R92 Vietnamese text and whitespace");
  Check(ReadFixture.Prepare("a\0b")=="ab","R92 embedded NUL removed");
  Check(ReadFixture.Prepare("a"+new string((char)0xD800,1)+"b")=="ab","R92 invalid high surrogate removed");
  Check(ReadFixture.Prepare("a"+new string((char)0xDC00,1)+"b")=="ab","R92 invalid low surrogate removed");
  string pair=Char.ConvertFromUtf32(0x1F600);
  Check(ReadFixture.Prepare("a"+pair+"b")=="a"+pair+"b","R92 valid Unicode pair retained");
  Check(ReadFixture.Prepare(new string('a',1600)).Length==1600,"R92 exact length");
  Check(ReadFixture.Prepare(new string('a',1598)+pair).Length==1600,"R92 pair at exact boundary");
  string clipped=ReadFixture.Prepare(new string('a',1599)+pair);
  Check(clipped.StartsWith(new string('a',1599)+" …")&&clipped.IndexOf(pair,StringComparison.Ordinal)<0,"R92 pair not split");
  Check(ReadFixture.Prepare(new string('a',1601)).Contains("Phần còn lại"),"R92 truncation notice");
  Check(ReadFixture.Prepare("\0\uD800")=="","R92 invalid only empty");
 }
}
}
'@
Add-Type -TypeDefinition $code
[Hnl.CadMcp.VoiceR92Fixture]::Run()
Write-Host 'R92 pure read text preparation; no speech synthesis, microphone or CAD'
