package main

import "strings"

// R29 local stage contract. No provider output can acquire a stage marker;
// the native UI supplies the exact command after checking the drawing ledger.
func officeStageProposal(prompt string, units int) (M, bool, error) {
 q := strings.TrimRight(strings.ToLower(strings.Join(strings.Fields(prompt), " ")), " .!")
 q = strings.ReplaceAll(q, "25×40m", "25x40m")
 var code, name string
 switch q {
 case "mẫu văn phòng 25x40m - giai đoạn a01":
  code, name = "A01", "mặt bằng"
 case "mẫu văn phòng 25x40m - giai đoạn c01":
  code, name = "C01", "trần"
 default:
  return nil, false, nil
 }
 plan, _, err := officeProposal("mẫu văn phòng 25x40m - "+name, units, true)
 if err != nil || plan["message"] != nil { return plan, true, err }
 if code == "C01" {
  // Preserve R28 room coordinates and place the next view beside A01.
  shift := func(v any) []any { a,_:=point(v); return xy(a[0]+35000,a[1]) }
  for _,raw := range plan["shapes"].([]any) {
   s:=raw.(M)
   for _,k:=range []string{"start","end","position","center"} {
    if v,ok:=s[k];ok { s[k]=shift(v) }
   }
   if v,ok:=s["points"].([]any);ok {
    for i,q:=range v {v[i]=shift(q)}
   }
  }
 }
 plan["office_stage"]=code
 plan["summary"]="R29 triển khai theo giai đoạn "+code+" (mẫu cục bộ 25 x 40 m, không gọi AI). "+plan["summary"].(string)+" Tiến độ Model được ghi trong DWG cùng giao dịch vẽ; cần lưu DWG để tiếp tục sau khi mở lại. Layout nếu chọn xử lý riêng. Chỉ A01 và C01 được hỗ trợ; chưa phải bộ hồ sơ hoàn chỉnh."
 return plan,true,nil
}
