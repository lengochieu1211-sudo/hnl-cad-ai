package main
import("errors";"strings")
func entityQueryTool() M {
 return M{"name":"cad_query_entities","description":"Find existing direct ModelSpace entities, read-only. Get drawing from cad_info. Combine optional exact layer, AutoCAD runtime class (e.g. AcDbHatch, AcDbText), hexadecimal handle, effective block name or literal raw Text/Mtext substring with AND. Add typed where predicates (1–12), match all/any within that group, always AND with legacy filters. Fields: layer, kind, handle, block_name, text, linetype, text_style, color (ACI), lineweight (AutoCAD enum), area, length, radius, text_height, rotation (radians), closed, visible (entity property, not layer visibility). Numeric values are raw drawing units (area squared); expected_units can guard INSUNITS. Unknown/inapplicable properties are never treated as zero/false; report unavailable count. No regex or arbitrary expressions. Case-insensitive, accent-sensitive. Metadata only, no text values. Page with next_offset; live scan, not a revision snapshot. No nested entities or Layout. Optional handles is a bounded reusable list of direct handles, AND with all filters; it is not a saved selection or revision. Reports requested, observed and unobserved handles independently of filters; unobserved is not proof of deletion and makes coverage incomplete. Optional aggregate computes count/area/length over all resolved matches, independent of page, with separate coverage and native units; not geometric union. Report failures and completeness.","inputSchema":object(M{"drawing":schema("string"),"layer":schema("string"),"kind":schema("string"),"handle":schema("string"),"block_name":schema("string"),"text_contains":schema("string"),"handles":M{"type":"array","minItems":1,"maxItems":100,"uniqueItems":true,"items":M{"type":"string","pattern":"^[0-9A-Fa-f]{1,16}$"}},"aggregate":M{"type":"string","enum":[]string{"count","area","length"}},"where":queryWhereSchema(),"match":M{"type":"string","enum":[]string{"all","any"}},"expected_units":M{"type":"integer","minimum":0,"maximum":24},"limit":M{"type":"integer","minimum":1,"maximum":100},"offset":M{"type":"integer","minimum":0,"maximum":25000}},"drawing"),"annotations":M{"readOnlyHint":true,"openWorldHint":false}}
}
func validateEntityQuery(a M) error{
 if !only(a,"drawing","layer","kind","handle","block_name","text_contains","limit","offset","where","match","expected_units","handles","aggregate")||!str(a["drawing"],4096){return errors.New("Invalid drawing or query arguments")}
 for _,k:=range []string{"layer","kind","handle","block_name","text_contains"}{
  if v,ok:=a[k];ok{if !str(v,1024){return errors.New("Invalid "+k)};s:=v.(string);if len([]rune(s))>255{return errors.New("Filter too long")};if k!="text_contains"&&strings.ContainsAny(s,"*?<>"){return errors.New("Exact filters only")};if k=="handle"{if len(s)>16||strings.Trim(s,"0123456789abcdefABCDEF")!=""{return errors.New("Invalid handle")}}}
 }
 for _,k:=range []string{"limit","offset"}{if v,ok:=a[k];ok{n,valid:=num(v);lo,hi:=0.0,25000.0;if k=="limit"{lo,hi=1,100};if !valid||n<lo||n>hi||float64(int(n))!=n{return errors.New("Invalid "+k)}}}
 if raw,exists:=a["handles"];exists{
  hs,ok:=raw.([]any);if !ok||len(hs)<1||len(hs)>100{return errors.New("handles requires 1–100 exact handles")}
  seen:=map[string]bool{}
  for _,v:=range hs{h,ok:=v.(string);if !ok||len(h)<1||len(h)>16||strings.Trim(h,"0123456789abcdefABCDEF")!=""{return errors.New("Invalid handle in handles")};h=strings.ToUpper(h);if seen[h]{return errors.New("Duplicate handle")};seen[h]=true}
 }
 if v,exists:=a["aggregate"];exists{m,ok:=v.(string);if !ok||!queryIn(m,[]string{"count","area","length"}){return errors.New("Invalid aggregate")}}
 return validateQueryWhere(a)
}
