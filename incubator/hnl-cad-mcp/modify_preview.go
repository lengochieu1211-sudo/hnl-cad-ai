package main

import (
 "errors"
 "strings"
)

func modifyPreviewTool() M {
 return M{"name":"cad_preview_modify","description":"Read-only advisory preview of moving explicitly identified direct ModelSpace entities to an existing layer. Query entities first; provide drawing identity, expected_units, handles and their expected current layers. Reject missing or changed handles, locked/off/frozen source or target layers, incomplete scans. No DWG mutation, no approval token, no authority to apply. Does not prove a revision snapshot or support nested entities, Xrefs, layouts or other modifications.","inputSchema":object(M{"drawing":schema("string"),"expected_units":M{"type":"integer","minimum":0,"maximum":24},"target_layer":schema("string"),"targets":M{"type":"array","minItems":1,"maxItems":100,"items":object(M{"handle":M{"type":"string","pattern":"^[0-9A-Fa-f]{1,16}$"},"expected_layer":schema("string")},"handle","expected_layer")}},"drawing","expected_units","target_layer","targets"),"annotations":M{"readOnlyHint":true,"openWorldHint":false}}
}

func previewLayer(v any) bool {
 if !str(v,1024){return false}
 s:=v.(string)
 return len([]rune(s))<=255 && !strings.ContainsAny(s,"*?<>|") && strings.TrimSpace(s)==s
}

func validateModifyPreview(a M) error {
 if !only(a,"drawing","expected_units","target_layer","targets")||!str(a["drawing"],4096)||!previewLayer(a["target_layer"]){return errors.New("Invalid modify preview context")}
 units,ok:=num(a["expected_units"]);if !ok||units<0||units>24||units!=float64(int(units)){return errors.New("Expected drawing units required")}
 rows,ok:=a["targets"].([]any);if !ok||len(rows)<1||len(rows)>100{return errors.New("Expected 1–100 explicit targets")}
 seen:=map[string]bool{}
 for _,raw:=range rows{
  row,ok:=raw.(M);if !ok||!only(row,"handle","expected_layer")||!previewLayer(row["expected_layer"]){return errors.New("Invalid target")}
  h,ok:=row["handle"].(string);if !ok||len(h)<1||len(h)>16||strings.Trim(h,"0123456789abcdefABCDEF")!=""{return errors.New("Invalid target handle")}
  canonical:=strings.TrimLeft(strings.ToUpper(h),"0");if canonical==""||canonical!=strings.ToUpper(h)||seen[canonical]{return errors.New("Noncanonical or duplicate handle")};seen[canonical]=true
 }
 return nil
}
