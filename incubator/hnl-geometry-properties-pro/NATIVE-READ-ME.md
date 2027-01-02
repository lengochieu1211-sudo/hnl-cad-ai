# HNL Geometry Properties Pro — C# NATIVE TEST

Bộ cài C# độc lập: không có LISP, không cần 10 tệp payload, không gọi lại LISP. Không phải bản PROD hoặc nghiệm thu 100%. Đóng AutoCAD; gỡ riêng HGP TEST chuyển đổi cũ trước khi cài, không đụng HCF/HCE/HDP/CAD AI. Giữ bộ chuyển đổi riêng nếu cần đối chiếu chức năng gốc.

Lệnh chính HGP. Tất cả 18 lệnh có lối tắt HGP_<tên gốc> và HGP_NATIVE_<tên gốc>; không ghi đè acad.pgp hoặc lệnh TKT/BAS/... đã tồn tại. TKT, CFM/APFIELD/CFE/CFA/CFL/CFB/CFS, BAS/HNLATTSEL/HNLSEL/BASD, AF/AFM/LF/LFM/BF, OFT. HGP_NATIVE_CFE_PREVIEW và HGP_NATIVE_EXCEL bổ sung.

AutoCAD 2013–2027 x64: các phiên bản SDK đã biên dịch, chưa phải thử nghiệm host thật. Chọn đúng .NET 8/10 nếu dùng AutoCAD 2025/2026 Update tương ứng. Chỉ chạy bản sao DWG, thử TKT và TXT/Excel, Field đánh giá lại và UNDO, BAS lựa chọn, CFE sửa có xác nhận, OFT nhiều nhánh/metadata. Nếu thiếu chứng cứ con trỏ hoặc thao tác không được hỗ trợ, dừng an toàn; không tự đổi sang Lisp.

Bộ cài TEST chưa ký số; không bỏ qua cảnh báo bảo mật. Hồ sơ NATIVE-PARITY.md liệt kê giới hạn còn lại. Không phát hành chính thức khi chưa chạy các trường hợp gốc trong AutoCAD thực tế.

## Nghiệm thu bản sao DWG thực tế

1. Mở CAD tương thích, xác nhận HGP mở không có LISP; HGP_TKT và HGP_NATIVE_TKT cùng vào C#. Chọn Line 4m, Rectangle 2×3m, Circle, Hatch, Region, 3D solid, Text, MText và Block có ATT; kiểm tra tổng S/L/V, k/k²/k³, trùng chọn, số lẻ CAD.
2. TKT: chọn gom Layer/cột Layer, sắp xếp ba cấp và gần nhất, STT/prefix/suffix, đơn vị, kiểu/chữ, 5 cột tùy chỉnh, nhập/xuất/reset TXT; thử tắt/bật Field. Tạo bảng riêng, so số, kích thước và vị trí ký hiệu, sửa nguồn để kiểm tra Field và sửa ô để kiểm tra Sum; Undo phải gỡ toàn bộ bảng/ký hiệu/style mới mà giữ nguồn. Thử BTBL Block mẫu khác, lọc tên hiệu lực, TAG trùng, công thức, trang xem trước, bỏ/chọn cột. Xuất hai bảng Excel vào workbook riêng, giữ ứng dụng Excel đang mở.
3. AF/AFM/LF/LFM/BF: nguồn cộng/trừ/Previous, hủy, Field sống, Text/MText/ATT, Block mẫu/TAG, MLeader Text/Block, Table một/nhiều nội dung, điểm WCS/UCS xoay, Layer khóa. Không ghi nguồn khi chỉ thử. Xem Field sau sửa nguồn và Undo.
4. BAS/BASD/HNLATTSEL/HNLSEL: có/không Field trên INSERT, ATT native/XData, TAG cụ thể, ATT trỏ sang Block, nguồn khác layout, con trỏ lỗi, chọn Previous và hủy. BASD không thay pickset hoặc DWG; kết quả BAS chỉ chọn nguồn top-level/instance đúng layout.
5. CFM/APFIELD/CFA/CFE/CFL/CFB/CFS: phạm vi chọn tay/layout/toàn bản vẽ; Field trùng giữa owner và nội bộ; liên kết chuỗi Field, lỗi trực tiếp/lan truyền, geometry/Block chưa liên kết, TAG và chế độ tất cả, filter nội dung. CFE kiểm tra/xem trước/sửa có xác nhận/kích từng ô, đếm BF số cụ thể, Table nhiều slot và format; invalid hoặc stale plan phải rollback, không thay slot bên cạnh.
6. OFT: offset ±/Through, nhiều nhánh chọn tay, nested Field text/AcExpr, XData/passive Xrecord và các phần không biết. Field dẫn về đúng offset; chỉ xóa nguồn khi mọi readback đạt; trường hợp mơ hồ/phụ thuộc khác Field phải từ chối và nguyên DWG. UNDO và save/reopen kiểm chứng Field con.

Không chốt 100% trước khi các ca trên chạy thực tế và đối chiếu với 5 Lisp gốc trên cùng bản sao DWG. AutoCAD 2013–2027 biên dịch SDK không thay thế nghiệm thu host.

7. Cài đặt → Lệnh tắt: mặc định OFF, thử bật riêng AF rồi bật tất cả/tắt tất cả, đóng/mở HGP và CAD. Với LISP thật đã load, lệnh AF/TKT phải chạy bản cũ không hiện đề nghị HGP. Với DWG chưa load LISP, lệnh trần không nhận mới đề nghị chạy HGP_; từ chối không tác động DWG. Thử LISP nạp muộn, PGP/ARX demand-load, đổi DWG, chạy lệnh khác ngay sau lệnh không nhận, Cancel và cấu hình sai định dạng. Không được ghi đè hoặc xóa lệnh ngoài HGP. Nếu CAD/plug-in cho kết quả không rõ, dùng HGP_ và tắt tên gốc. Không đảm bảo nhận biết mọi lệnh demand-load nếu chưa thử host thật.

8. FIELDOBJECTS: thử Single khi chọn TEXT/MTEXT/ATT bên trong block xoay, Multiple TEXT/MTEXT/INSERT có Attribute/Table. Cần thấy khung xanh quanh Field, đỏ quanh đối tượng liên kết, vàng nối đúng mép; zoom/pan và rê chuột kiểm tra margin. Enter/Esc/click đóng và không còn transient; không tạo/xóa/chỉnh bất kỳ entity nào. Thử Field null, handle mất, bbox lỗi, nested/khác layout; không bịa vị trí instance. Đối chiếu LISP gốc trên bản sao DWG. Cơ chế thoát mọi phím của grread chưa khẳng định trên .NET.

FIELDOBJECTS 0.1.40: Use parallel projection (not perspective). Test zoom/pan/orbit, viewport switches, Esc/Enter/click, missing/erased references, nested rotated/scaled blocks, table multi-content cells and repeated selections on a copied DWG. On cleanup warning return to original viewport and retry; if still unresolved, restart AutoCAD. No claim of native graphics-host acceptance.

BASC: test 2 tables and multi-content cells, a cell linked to an entity/ATT/another TABLE, blank cell, duplicate overlapping tables, off/frozen table, rotated UCS, Esc/cancel and PICKFIRST settings. Verify only selected cell's first content sources, no table parent, no writing DWG, restore original OSMODE and selection on cancel. BAS/BASD test mixed block/TEXT/MTEXT and tag filter seed preservation.

HGP_DIAG: lệnh chẩn đoán chỉ đọc phiên bản và đường dẫn DLL AutoCAD thực tế đang nạp, SHA256 tệp, build và tiêu đề palette. Không đổi bản vẽ.
