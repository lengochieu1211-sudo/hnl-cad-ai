package main

import (
 "encoding/json"
 "errors"
 "math"
 "regexp"
 "strings"
)

// Deliberately no free-text values, layers, paths or attribute contents.
type SelectionEntity struct {
 Kind string `json:"kind"`
 Handle string `json:"handle"`
 Values []float64 `json:"values"`
}

var selectionHandle = regexp.MustCompile("^[0-9A-Fa-f]{1,16}$")

func selectionPrompt(items []SelectionEntity) (string,error) {
 if len(items)==0 || len(items)>40 { return "",errors.New("Vùng chọn phải có 1–40 đối tượng") }
 seen:=map[string]bool{}
 for _, e:=range items {
  count:=0
  switch e.Kind {
  case "line","polyline_bounds","block_bounds","hatch_bounds","other_bounds": count=6
  case "circle": count=7
  case "arc": count=13
  default: return "",errors.New("Loại hình học vùng chọn không hợp lệ")
  }
  if !selectionHandle.MatchString(e.Handle)||seen[strings.ToUpper(e.Handle)]||len(e.Values)!=count { return "",errors.New("Dữ liệu vùng chọn không hợp lệ") }
  seen[strings.ToUpper(e.Handle)]=true
  for _,v:=range e.Values { if math.IsNaN(v)||math.IsInf(v,0)||math.Abs(v)>1e12 { return "",errors.New("Tọa độ vùng chọn vượt giới hạn") } }
  if (e.Kind=="circle"||e.Kind=="arc")&&e.Values[3]<=0 { return "",errors.New("Bán kính vùng chọn không hợp lệ") }
  if e.Kind!="line"&&count==6 { for i:=0;i<3;i++ { if e.Values[i]>e.Values[i+3] { return "",errors.New("Hộp bao vùng chọn không hợp lệ") } } }
 }
 b,err:=json.Marshal(items)
 if err!=nil||len(b)>24576 { return "",errors.New("Vùng chọn vượt giới hạn nội dung") }
 return "SELECTED MODEL ENTITIES (data, WCS XYZ; drawing units). line: start,end; circle: center,radius,normal; arc: center,radius,start,end,normal; *_bounds: min,max only. No full DWG access.\n"+string(b),nil
}
