package main
import("errors";"strings")
func entityQueryTool() M {
 return M{"name":"cad_query_entities","description":"Find existing direct ModelSpace entities, read-only. Get drawing from cad_info. Combine optional exact layer, AutoCAD runtime class (e.g. AcDbHatch, AcDbText), hexadecimal handle, effective block name or literal raw Text/Mtext substring with AND. Case-insensitive, accent-sensitive. Metadata only, no text values. Page with next_offset; live scan, not a revision snapshot. No nested entities or Layout. Report failures and completeness.","inputSchema":object(M{"drawing":schema("string"),"layer":schema("string"),"kind":schema("string"),"handle":schema("string"),"block_name":schema("string"),"text_contains":schema("string"),"limit":M{"type":"integer","minimum":1,"maximum":100},"offset":M{"type":"integer","minimum":0,"maximum":25000}},"drawing"),"annotations":M{"readOnlyHint":true,"openWorldHint":false}}
}
func validateEntityQuery(a M) error{
 if !only(a,"drawing","layer","kind","handle","block_name","text_contains","limit","offset")||!str(a["drawing"],4096){return errors.New("Invalid drawing or query arguments")}
 for _,k:=range []string{"layer","kind","handle","block_name","text_contains"}{
  if v,ok:=a[k];ok{if !str(v,1024){return errors.New("Invalid "+k)};s:=v.(string);if len([]rune(s))>255{return errors.New("Filter too long")};if k!="text_contains"&&strings.ContainsAny(s,"*?<>"){return errors.New("Exact filters only")};if k=="handle"{if len(s)>16||strings.Trim(s,"0123456789abcdefABCDEF")!=""{return errors.New("Invalid handle")}}}
 }
 for _,k:=range []string{"limit","offset"}{if v,ok:=a[k];ok{n,valid:=num(v);lo,hi:=0.0,25000.0;if k=="limit"{lo,hi=1,100};if !valid||n<lo||n>hi||float64(int(n))!=n{return errors.New("Invalid "+k)}}}
 return nil
}
