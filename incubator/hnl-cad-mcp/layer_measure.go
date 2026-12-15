package main

import (
 "errors"
 "strings"
)

func validateLayerMeasure(a M) error {
 if !only(a,"drawing","layer","measure","hatch_only","expected_units") || !str(a["drawing"],4096) || !str(a["layer"],1024) {return errors.New("Invalid drawing identity or exact layer")}
 layer:=a["layer"].(string)
 if len([]rune(layer))>255||strings.ContainsAny(layer,"*?<>") {return errors.New("Expected one exact layer name, no wildcard")}
 measure,ok:=a["measure"].(string)
 if !ok||(measure!="count"&&measure!="area"&&measure!="length"){return errors.New("Expected count, area or length")}
 if raw,exists:=a["hatch_only"];exists{b,ok:=raw.(bool);if !ok||(b&&measure!="area"){return errors.New("hatch_only is boolean and only applies to area")}}
 return validateQueryWhere(a)
}
