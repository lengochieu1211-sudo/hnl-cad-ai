package main

import ("fmt";"math")

var queryStringFields=[]string{"layer","kind","handle","block_name","text","linetype","text_style"}
var queryNumericFields=[]string{"color","lineweight","area","length","area_m2","length_m","radius","text_height","rotation"}
var queryBoolFields=[]string{"closed","visible"}
var queryStringOps=[]string{"eq","ne","contains","starts_with","ends_with"}
var queryNumericOps=[]string{"eq","ne","gt","gte","lt","lte","between"}
var queryBoolOps=[]string{"eq","ne"}

func queryIn(s string, values []string)bool{for _,v:=range values{if s==v{return true}};return false}
func queryNumber(v any)(float64,bool){n,ok:=v.(float64);return n,ok&&!math.IsNaN(n)&&!math.IsInf(n,0)&&math.Abs(n)<=1e18}
func queryWhereSchema() M {
 choices:=[]M{}
 for _,g:=range []struct{fields,ops []string;typ string}{{queryStringFields,queryStringOps,"string"},{queryNumericFields,queryNumericOps,"number"},{queryBoolFields,queryBoolOps,"boolean"}}{
  p:=M{"field":M{"type":"string","enum":g.fields},"op":M{"type":"string","enum":g.ops},"value":schema(g.typ)}
  if g.typ=="number"{p["upper"]=schema("number")}
  choices=append(choices,object(p,"field","op","value"))
 }
 return M{"type":"array","minItems":1,"maxItems":12,"items":M{"oneOf":choices}}
}
func validateQueryWhere(a M)error{
 raw,exists:=a["where"]
 if mode,ok:=a["match"];ok{if !exists||(mode!="all"&&mode!="any"){return fmt.Errorf("match must be all or any with where")}}
 if u,ok:=a["expected_units"];ok{n,valid:=num(u);if !valid||n<0||n>24||float64(int(n))!=n{return fmt.Errorf("invalid expected_units")}}
 if !exists{return nil}
 predicates,ok:=raw.([]any);if !ok||len(predicates)<1||len(predicates)>12{return fmt.Errorf("where requires 1–12 predicates")}
 for i,item:=range predicates{
  p,ok:=item.(M);if !ok||!only(p,"field","op","value","upper"){return fmt.Errorf("invalid predicate %d",i+1)}
  field,fOK:=p["field"].(string);op,oOK:=p["op"].(string);if !fOK||!oOK{return fmt.Errorf("invalid field/operator")}
  _,upper:=p["upper"]
  switch{
  case queryIn(field,queryStringFields):
   if upper||!queryIn(op,queryStringOps)||!str(p["value"],1024){return fmt.Errorf("invalid string predicate")}
  case queryIn(field,queryNumericFields):
   n,valid:=queryNumber(p["value"]);if !valid||!queryIn(op,queryNumericOps){return fmt.Errorf("invalid numeric predicate")}
   if field=="area_m2"||field=="length_m"{
    u,ok:=num(a["expected_units"]);if !ok||(u!=1&&u!=2&&u!=4&&u!=5&&u!=6&&u!=7){return fmt.Errorf("metric predicates require supported expected_units")}
    if n<0{return fmt.Errorf("metric threshold must be nonnegative")}
   }
   if op=="between"{hi,ok:=queryNumber(p["upper"]);if !ok||hi<n{return fmt.Errorf("invalid inclusive range")}}else if upper{return fmt.Errorf("upper only valid for between")}
   if field=="color"||field=="lineweight"{if n!=math.Trunc(n){return fmt.Errorf("integer property required")};if upper{hi,_:=queryNumber(p["upper"]);if hi!=math.Trunc(hi){return fmt.Errorf("integer range required")}}}
  case queryIn(field,queryBoolFields):
   if _,ok:=p["value"].(bool);!ok||upper||!queryIn(op,queryBoolOps){return fmt.Errorf("invalid boolean predicate")}
  default:return fmt.Errorf("unsupported query field")
  }
 }
 return nil
}
