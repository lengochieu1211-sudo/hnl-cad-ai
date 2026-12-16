$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'DrawingAudit.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($src,'(?s)// BEGIN HNL_AUDIT_SCAN_BUDGET\s*(.*?)\s*// END HNL_AUDIT_SCAN_BUDGET')
if(!$m.Success){throw 'Missing R103 helper'}
$code="using System; namespace Hnl.CadMcp { "+$m.Groups[1].Value+@'
 public static class AuditR103Fixture {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
  static bool Limit(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
  static bool Invalid(Action action){try{action();return false;}catch(ArgumentOutOfRangeException){return true;}}
  public static void Run(){
   var b=new AuditScanBudget(2,3);
   Check(b.EntityVisits==0&&b.RecordVisits==0,"R103 initial counts");
   b.VisitEntity();b.VisitEntity();
   Check(b.EntityVisits==2&&b.RecordVisits==0,"R103 exact entity limit");
   Check(Limit(()=>b.VisitEntity())&&b.EntityVisits==2,"R103 entity overflow fails closed");
   b.VisitRecord();b.VisitRecord();b.VisitRecord();
   Check(b.RecordVisits==3,"R103 exact record limit");
   Check(Limit(()=>b.VisitRecord())&&b.RecordVisits==3,"R103 record overflow fails closed");
   Check(Invalid(()=>new AuditScanBudget(0,1)),"R103 invalid entity limit");
   Check(Invalid(()=>new AuditScanBudget(1,AuditScanBudget.RecordLimit+1)),"R103 record maximum");
   Check(AuditScanBudget.ValidArea(0)&&AuditScanBudget.ValidArea(1.25),"R103 finite nonnegative area");
   Check(!AuditScanBudget.ValidArea(-1)&&!AuditScanBudget.ValidArea(Double.NaN)&&!AuditScanBudget.ValidArea(Double.PositiveInfinity),"R103 invalid area");
   Check(AuditScanBudget.Coverage(0,0).Contains("Không ghi nhận"),"R103 no read error scope");
   Check(AuditScanBudget.Coverage(2,0).Contains("lỗi đối tượng: 2"),"R103 entity failure visible");
   Check(AuditScanBudget.Coverage(0,3).Contains("Hatch không đọc được diện tích: 3"),"R103 Hatch failure visible");
   Check(Invalid(()=>AuditScanBudget.Coverage(-1,0)),"R103 invalid counters");
  }
 }
}
'@
Add-Type -TypeDefinition $code
[Hnl.CadMcp.AuditR103Fixture]::Run()
Write-Host 'R103 pure traversal budget/coverage fixture only; no AutoCAD runtime'
