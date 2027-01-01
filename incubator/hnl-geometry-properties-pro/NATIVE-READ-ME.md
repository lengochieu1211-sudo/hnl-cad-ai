# HNL Geometry Properties Pro — C# NATIVE TEST

Bộ cài C# độc lập: không có LISP, không cần 10 tệp payload, không gọi lại LISP. Không phải bản PROD hoặc nghiệm thu 100%. Đóng AutoCAD; gỡ riêng HGP TEST chuyển đổi cũ trước khi cài, không đụng HCF/HCE/HDP/CAD AI. Giữ bộ chuyển đổi riêng nếu cần đối chiếu chức năng gốc.

Lệnh chính HGP. Tất cả 18 lệnh có lối tắt HGP_<tên gốc> và HGP_NATIVE_<tên gốc>; không ghi đè acad.pgp hoặc lệnh TKT/BAS/... đã tồn tại. TKT, CFM/APFIELD/CFE/CFA/CFL/CFB/CFS, BAS/HNLATTSEL/HNLSEL/BASD, AF/AFM/LF/LFM/BF, OFT. HGP_NATIVE_CFE_PREVIEW và HGP_NATIVE_EXCEL bổ sung.

AutoCAD 2013–2027 x64: các phiên bản SDK đã biên dịch, chưa phải thử nghiệm host thật. Chọn đúng .NET 8/10 nếu dùng AutoCAD 2025/2026 Update tương ứng. Chỉ chạy bản sao DWG, thử TKT và TXT/Excel, Field đánh giá lại và UNDO, BAS lựa chọn, CFE sửa có xác nhận, OFT nhiều nhánh/metadata. Nếu thiếu chứng cứ con trỏ hoặc thao tác không được hỗ trợ, dừng an toàn; không tự đổi sang Lisp.

Bộ cài TEST chưa ký số; không bỏ qua cảnh báo bảo mật. Hồ sơ NATIVE-PARITY.md liệt kê giới hạn còn lại. Không phát hành chính thức khi chưa chạy các trường hợp gốc trong AutoCAD thực tế.
