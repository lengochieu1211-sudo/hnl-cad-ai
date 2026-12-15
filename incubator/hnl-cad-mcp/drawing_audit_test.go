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
