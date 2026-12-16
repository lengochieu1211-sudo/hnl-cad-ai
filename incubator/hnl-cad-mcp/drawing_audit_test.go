package main

import (
	"os"
	"strings"
	"testing"
)

func TestDrawingAuditReadOnlyContract(t *testing.T) {
	raw, e := os.ReadFile("DrawingAudit.cs")
	if e != nil {
		t.Fatal(e)
	}
	s := string(raw)
	for _, want := range []string{"StartOpenCloseTransaction()", "LayerTableId", "BlockTableId", "DimStyleTableId", "TextStyleTableId", "LinetypeTableId", "hatch.PatternScale", "br.ScaleFactors", "vp.CustomScale", "BTR ngoài/phụ thuộc bỏ qua", "không mặc định là lỗi", "OpenMode.ForRead"} {
		if !strings.Contains(s, want) {
			t.Fatal(want)
		}
	}
	for _, bad := range []string{"OpenMode.ForWrite", "UpgradeOpen(", "AppendEntity(", ".Commit(", ".SaveAs(", "ReadDwgFile(", "SendStringToExecute(", "HttpClient"} {
		if strings.Contains(s, bad) {
			t.Fatal("audit must remain read-only: ", bad)
		}
	}
	if !strings.Contains(string(paletteSource), `CommandMethod("HNLCADAUDIT",CommandFlags.Modal)`) {
		t.Fatal("command missing")
	}
}

func TestAuditScanBudgetR103Contract(t *testing.T) {
 raw,e:=os.ReadFile("DrawingAudit.cs");if e!=nil{t.Fatal(e)}
 s:=strings.ReplaceAll(string(raw),"\r\n","\n")
 i:=strings.Index(s,"internal static string Inspect(Document doc)")
 if i<0{t.Fatal("Inspect missing")};s=s[i:]
 for _,want:=range []string{
  "foreach(ObjectId bid in bt){\n     budget.VisitRecord();",
  "foreach(ObjectId eid in b){\n      budget.VisitEntity();\n      try{",
  "foreach(ObjectId id in layers){budget.VisitRecord();",
  "foreach(ObjectId id in bt){budget.VisitRecord();",
  "foreach(ObjectId id in dims){budget.VisitRecord();",
  "foreach(ObjectId id in texts){budget.VisitRecord();",
  "foreach(ObjectId id in types){budget.VisitRecord();",
  "if(!AuditScanBudget.ValidArea(value))",
  "catch(System.Exception){hatchAreaFailed++;",
  "report.Add(AuditScanBudget.Coverage(failed,hatchAreaFailed));",
 }{if !strings.Contains(s,want){t.Fatal("missing audit contract",want)}}
 if strings.Index(s,"report.Add(AuditScanBudget.Coverage(")>strings.Index(s,"LAYER | ACI"){t.Fatal("coverage warning must precede long tables")}
}
