# HNL Tool – Layout & PDF Manager v2.1.0 DEV

Ngày: 16/12/2026. Trạng thái: **WIP / BUILD BLOCKED / chưa Runtime Golden**.

## Source chuẩn

Tiếp tục đúng bộ ZIP v2.0.0 DEV của cuộc hội thoại; xác minh 14/14 file theo SHA256SUMS của source cũ trước khi sửa. Không có Git remote/branch/HEAD được xác lập cho riêng HNL Layout Manager. Không sử dụng hoặc sửa repository HNL CAD AI, HCF/HCE, TKL; không thực thi bộ cài SSMEDITOR. Source cũ còn nguyên.

## Root cause → Impact → Patch

| Phát hiện qua đọc source | Patch nhỏ nhất | Ảnh hưởng / rủi ro |
|---|---|---|
| Mở/refresh danh sách mặc định đếm VP bằng cách duyệt tất cả block paper space; mở một Layout lại quét tất cả Layout | `Panel.LoadCurrent`, `ReadFile`, nút Đếm VP; `Cad.OpenSheet` tra dictionary và handle trực tiếp, bỏ chuyển nếu đã cùng tab | Giảm số thao tác đọc DB; VP hiển thị `?` khi chưa yêu cầu đếm; chưa có benchmark GPU thực tế |
| Yêu cầu Idle kiểm tra document object nhưng không kiểm tra đường dẫn sau Save As | `Panel.Queue/Idle`: thêm kiểm tra tên/đường dẫn | Hủy yêu cầu cũ khi đổi DWG/Save As |
| PublishExecute gọi từ modeless Idle; nguy cơ sai command context | `Panel.QueuePublish/RunPublish` và command nội bộ không lưu history, ticket GUID một lần, hết hạn 30 giây, kiểm tra DWG; `Cad.Validate/ScanFile` dùng context command khi publish | Chỉ có LTO là lệnh người dùng. Cần test hủy và việc AutoCAD nhận ticket qua SendStringToExecute trên từng đời |
| DSD có thể yêu cầu hỏi tên PDF; ghi lại cả file có nguy cơ mất ký tự legacy | `Core.DisableDsdPrompt` đổi đúng dòng ở mức byte, giữ BOM/encoding, từ chối thiếu hoặc trùng dòng; chỉ áp dụng DSD trong job mới khi xuất trực tiếp | Một số biến thể DSD có thể bị gate từ chối; dùng Publish gốc. Chưa test Unicode DSD AutoCAD thật |
| Audit mới chỉ kiểm tra tên máy in/CTB, chưa kiểm tra khổ giấy | `Cad.CheckDevices`: refresh inventory và kiểm tra canonical media với PlotSettings tạm, cache theo PC3; validate riêng các sheet chọn | Không sửa Layout. Thiết bị lỗi hoặc media không xác minh được sẽ chặn xuất trực tiếp |
| Focus hàng mất khi refresh thay object | `Panel.Render`: giữ focus theo Key | Không đổi thứ tự/checkbox |
| Thiếu SDK và build matrix có thể chạy độc lập với CAD đã cài | `HnlLayout.csproj`, `Build-NuGet.ps1`, `nuget-map.csv`, workflow Windows; `Build-Installed.ps1` + `BUILD_CAD_2023.cmd` | 2015–2027 có 15 target NuGet; 2013/14 vẫn cần SDK địa phương. Build chưa chạy, không chứng nhận tương thích |

Giữ nguyên: logic hồ sơ XML, chọn/đổi thứ tự, no-overwrite, kiểm tra DBMOD, quản lý cache, backup phiên, phương thức MultiPdf, lệnh LTO, đọc DWG đóng, nguyên tắc không sửa khổ giấy/CTB/geometry, bản Lisp dự phòng byte-identical. Không thay đổi XC/XP/Ty/MEP của bất kỳ dự án khác.

## Bằng chứng thực thi

- SHA256 v2.0.0: 14/14 file khớp (manifest gốc).
- `python tests/audit_static.py`: **74/74 PASS** — kiểm tra tĩnh + mô hình Python độc lập, không phải regression C# chạy thực tế.
- YAML workflow parse: PASS, 15 target đúng map.
- `tests/CoreTests.cs`: bổ sung test DSD encoding UTF8/UTF16 LE/BE/Latin1, idempotent, option thiếu/trùng/sai vị trí. Chưa chạy vì thiếu .NET SDK.
- Build thực tế: **BLOCKED**. Không có dotnet/Mono/csc/pwsh và không có Autodesk DLL trong môi trường. Thử truy cập NuGet và Microsoft SDK không thành công do DNS; thử tải script dotnet-install bằng công cụ download cũng thất bại. Không tạo DLL/EXE giả, không báo build PASS.
- GitHub: tìm repo riêng HNL Layout không có kết quả; chưa push workflow, chưa CI. Không dùng repo ứng dụng khác khi chưa có chỉ định.
- Drive: tìm thư mục HNL Layout không có kết quả. Checkpoint lưu trong ZIP của chat; chưa upload Drive.

## Runtime acceptance — chưa chạy

| Case | Acceptance |
|---|---|
| 2023: 1/10/32/100 Layout, 1–n VP | mở LTO, chuyển tab hai lượt; đo cùng file và cùng LAYOUTREGENCTL, đối chiếu trung vị; đo cảm nhận và GPU riêng |
| Quản lý nhiều DWG, file chưa lưu, file đang mở không active, Save As, đổi DWG | không chọn nhầm DWG, không mất thứ tự/checkbox, không tự save |
| A0/A1/A2/A3/A4, ngang/dọc, hỗn hợp, PC3 không có khổ giấy/CTB | audit nhận đúng; gate không thay khổ giấy, không tự chọn khổ khác |
| Xuất gộp 32 trang, xuất tách 32 file; chọn một phần và lọc | đúng số trang, đúng thứ tự, kích thước từng trang, lineweight và tỷ lệ so với native Publish |
| Unicode tên thư mục, DWG, Layout, log, DSD ANSI/Unicode | không lỗi tên, không ghi đè, DSD đọc lại đúng, lỗi rõ ràng khi không hỗ trợ |
| Cancel trước khi command chạy, Cancel trong Publish, đổi DWG khi chờ, ticket hết hạn | không chạy job cũ, không xuất nhầm file, UI trở lại trạng thái dùng được |
| Restore, Undo, đóng/mở DWG, khởi động lại CAD | BACKGROUNDPLOT khôi phục, không mất bản vẽ; backup chỉ trong phiên như baseline |
| 2013–2027 x64 | build đúng SDK + NETLOAD + LTO + smoke test thật từng năm, 2025/26 từng runtime variant |

Rủi ro còn lại: chưa xác minh API compile và runtime, exact DSD do các đời AutoCAD tạo, PC3 override hỗn hợp khổ giấy, cấu hình plot hiện hành có thể thay đổi trong phiên, chỉ header PDF không xác minh số trang, không có installer EXE, chưa hỗ trợ DST thật, Page Setup chỉnh hàng loạt, preview PDF, AutoCAD LT/32-bit. Hạn chế v2.0.0 vẫn áp dụng. Không đạt Golden cho đến khi có bằng chứng AutoCAD thực tế.

Gate: Root Cause PASS qua đọc source → Impact PASS tĩnh → Patch PASS → static/model PASS → Build BLOCKED → CI NOT RUN → AutoCAD Runtime NOT RUN → Golden NO.
