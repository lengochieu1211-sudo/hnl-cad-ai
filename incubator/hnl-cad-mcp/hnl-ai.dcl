hnl_ai : dialog {
  label = "HNL Tool - CAD MCP Pro | AI trong AutoCAD";
  : column {
    : text { label = "HNL TOOL  /  CAD AI  -  0.3.1 TEST"; }
    : text { key = "dwg"; width = 70; }
    : text { key = "context"; width = 70; }
    : boxed_column {
      label = "01  /  Ket noi AI";
      : popup_list { key = "provider"; label = "Nha cung cap"; width = 56; }
      : edit_box { key = "model"; label = "Model"; edit_width = 48; edit_limit = 200; }
      : edit_box { key = "secret"; label = "API key"; edit_width = 48; edit_limit = 200; password_char = "*"; }
      : text { label = "Key chi dung cho lan goi nay; Ollama / Demo khong can key."; }
      : text { label = "De trong key neu da cau hinh bien moi truong."; }
    }
    : boxed_column {
      label = "02  /  Cau lenh ve (WCS, don vi DWG)";
      : edit_box { key = "prompt"; label = "Yeu cau"; edit_width = 65; edit_limit = 1000; }
      : text { label = "Vi du: Ve hinh chu nhat 6000 x 8000 tu (0,0)."; }
      : text { label = "Demo offline: 2 doi tuong mau, khong can key / luu DWG."; }
      : text { label = "AI cloud chi nhan cau lenh, don vi va schema; khong gui DWG."; }
    }
    : row {
      : button { key = "accept"; label = "Tao ke hoach / Demo"; is_default = true; width = 25; }
      : button { key = "cancel"; label = "Dong"; is_cancel = true; width = 16; }
    }
  }
}
hnl_preview : dialog {
  label = "HNL CAD MCP Pro | Kiem tra truoc khi ve";
  : column {
    : text { key = "dwg"; width = 75; }
    : text { key = "summary"; width = 75; }
    : list_box { key = "plan"; width = 75; height = 15; }
    : text { label = "Chi tao doi tuong moi trong Model; khong tu luu DWG."; }
    : text { label = "Kiem tra kich thuoc / toa do. Co the Undo sau khi ve."; }
    : row {
      : button { key = "accept"; label = "Xac nhan ve"; width = 25; }
      : button { key = "cancel"; label = "Huy"; is_cancel = true; is_default = true; width = 16; }
    }
  }
}
