# HNL Tool – Layout & PDF Manager v2.1.0 DEV

**Source candidate, chưa build DLL, chưa Runtime Golden.** Windows AutoCAD đầy đủ, x64; thiết kế cho 2013–2027 (15 đời). Không hỗ trợ LT, macOS, bản 32 bit ở mốc này. Lệnh người dùng duy nhất: `LTO`. C# WinForms hosted trong AutoCAD PaletteSet, không phải DCL. Không dùng thư viện hay chương trình của SSMEDITOR.

## Sử dụng dự kiến

- Mở `LTO` để hiện một bảng điều khiển có thể ghim trái/phải, thu gọn và tiếp tục làm việc trên CAD.
- Bảng: ô chọn, STT, Layout, DWG, Viewport, khổ giấy, máy in, CTB/STB, hướng, cảnh báo. Kéo ngang để xem cột còn lại. Chọn/tìm/lọc, đổi thứ tự, mở Layout, trở về Model. Khi đang ở chế độ DWG hiện tại, đổi DWG sẽ tải danh sách mới; khi ở hồ sơ nhiều DWG, danh sách hồ sơ được giữ nguyên. Nhấn Làm mới nếu sửa Layout trong cùng DWG. Mặc định chỉ đọc metadata, không đếm đối tượng Viewport; nhấn Đếm VP nếu cần. Mở Layout tra trực tiếp dictionary thay vì quét lại mọi Layout. Mở Layout từ DWG khác: chuyển sang DWG đó trước.
- Thêm DWG (cả file đã đóng, đọc bằng side database), lưu/mở hồ sơ `.hnlsheets` (XML), lưu DSD, sắp xếp thứ tự xuất. Loại sheet chỉ loại khỏi danh sách, không xóa Layout. Hồ sơ dùng đường dẫn tuyệt đối; nếu chuyển thư mục cần tạo lại danh sách.
- Cân bằng/Nhanh/Ít RAM đặt LAYOUTREGENCTL 1/2/0, tắt preview tab nếu đời CAD hỗ trợ. Không quét geometry định kỳ; chỉ đọc layout khi cần. Đo tốc độ là thời gian API chuyển Layout, không phải thời gian GPU hoàn tất. Kiểm tra F2 để xem từng lượt. Chưa có số đo tăng tốc thực tế.
- Tắt nét in màn hình là thay đổi có xác nhận ở DWG hiện tại. Khôi phục trong cùng phiên CAD. Profile backup theo CPROFILE; không ghi đè thay đổi bên ngoài HNL nếu phát hiện. Backup hiển thị theo Database, mất khi đóng DWG; không phải backup bền vững. Không đổi CTB, tỷ lệ, hướng giấy, viewport, geometry.
- Gộp PDF hoặc tách PDF: lưu các DWG trước, đóng các DWG nguồn khác đang mở (DWG hiện tại có thể giữ mở nếu DBMOD=0). HNL kiểm tra metadata, PC3/CTB và tên khổ giấy thực tế có trong danh sách PC3 trên máy và thiết lập đã thay đổi, từ chối nếu PC3 không phải loại PDF hoặc không đồng nhất. Tạo thư mục job riêng; PDF, DSD và log cùng thư mục. Kiểm tra thứ tự, khổ giấy, số trang và log bằng tay. Không ghi đè PDF cũ. Nếu cấu hình khác nhau hoặc cần tùy chọn chất lượng/Bookmark/Layer, dùng Publish gốc và nạp DSD phù hợp hoặc cấu hình trực tiếp. HNL chưa có selector riêng cho chất lượng/Bookmark/Layer như bản Lisp; chưa đạt full parity. Publish trực tiếp chạy qua command context nội bộ với ticket và thời hạn; DSD mới được sửa đúng dòng PromptForDwfName ở mức byte, giữ nguyên encoding gốc. Nếu không có đúng một dòng tùy chọn, dừng và dùng Publish gốc. Publish trực tiếp sử dụng PC3 override cùng tên, cần nghiệm thu khổ giấy hỗn hợp. PlotConfigManager có thể thay đổi device hiện hành trong phiên.
- Không tự động QSAVE, không tự tạo/xóa Layout, không sửa TKL. Không tự dọn hay xóa job khi lỗi. HNL chưa xác minh số trang PDF tự động, chỉ xác minh header và tồn tại file.

## Build trên Windows

Cần .NET SDK 10 x64, internet để restore reference assemblies .NET Framework nếu chưa có, và bộ DLL thật của đúng AutoCAD đã cài/SDK tương ứng. Không tải DLL từ nguồn không rõ. Cài đặt SDK từ Microsoft. Không tắt SECURELOAD, antivirus hoặc chính sách máy. Giải nén vào thư mục riêng; dùng PowerShell theo chính sách bảo mật đang áp dụng.

Ví dụ build AutoCAD 2023:

```powershell
.\scripts\Build.ps1 -Year 2023 -AcadDir 'C:\Program Files\Autodesk\AutoCAD 2023'
```

AutoCAD 2027:

```powershell
.\scripts\Build.ps1 -Year 2027
```

AutoCAD 2025.1.4+ / 2026.1.2+ đã chuyển .NET 10: thêm `-UpdatedNet10`, dùng DLL từ đúng bản đã cập nhật. Các phiên bản trước ngưỡng này dùng .NET 8. Script chưa tự phát hiện patch level. Không dùng đồng thời hai biến thể runtime của cùng một năm trong một bundle. Nếu bộ DLL có file version không đúng series, script dừng thay vì bỏ qua kiểm tra.

Build nhiều năm: sao chép `scripts/build-map.example.csv`, khai báo đường dẫn cho từng đời, sau đó chạy:

```powershell
.\scripts\Build-Matrix.ps1 -Map '.\scripts\build-map.csv'
```

Script tạo thư mục out mới; không sửa file AutoCAD, không cài tự động. Build thành công mới tạo PackageContents.xml với giới hạn release. Chưa test script trên Windows. Chỉ dùng DLL đã build đúng năm. Sau build: mở bản sao DWG trong CAD -> `NETLOAD` chọn `HnlLayout.dll` từ thư mục `out` tương ứng -> `LTO`. Không nạp Lisp LTO đồng thời; bỏ Lisp cũ khỏi Startup Suite trong môi trường test nếu đang tự nạp. Không đổi `SECURELOAD`; nếu AutoCAD từ chối DLL unsigned, thực hiện quy trình ký/đường dẫn tin cậy đúng chính sách của đơn vị. Bundle chỉ nên cài khi đã nghiệm thu runtime. Không kèm DLL/EXE đã biên dịch hoặc ký số.

### Build nhanh cho AutoCAD 2023

Cài Microsoft .NET SDK 10 x64 nếu chưa có, giải nén, chạy `BUILD_CAD_2023.cmd` (đường dẫn CAD mặc định). Nếu CAD cài thư mục khác, dùng `scripts/Build-Installed.ps1 -Year 2023 -AcadDir 'D:\...\AutoCAD 2023'`. Script không bỏ qua ExecutionPolicy, không tải/cài SDK tự động, không tự cài plugin hoặc thay đổi cài đặt AutoCAD. Sau build thành công, dùng NETLOAD DLL đúng đời trên bản sao DWG, rồi chạy LTO.

### Build bằng NuGet / GitHub Actions

`scripts/nuget-map.csv` khóa phiên bản `AutoCAD.NET` chính chủ Autodesk cho 2015–2027 (15 target gồm hai biến thể cho mỗi năm 2025/2026). Ví dụ `scripts/Build-NuGet.ps1 -Year 2023` hoặc `-Year 2025 -Variant net10`. Năm 2013–2014 vẫn phải dùng DLL/SDK tương ứng trên máy Windows. Workflow `.github/workflows/build.yml` được chuẩn bị để chạy Windows CI: core tests trước, rồi 15 job build độc lập. Artifact chỉ là candidate NETLOAD, không phải bộ cài, không tự triển khai. Workflow chưa được push hoặc chạy. Nguồn package: https://www.nuget.org/packages/AutoCAD.NET/ .

`Build-Installed.ps1` có thể đọc `acad.runtimeconfig.json` để xác định NET8/NET10 đối với 2025–2026 nếu file hiện diện và rõ ràng; nếu thiếu hoặc mâu thuẫn, dừng và yêu cầu chọn `-Runtime` theo đúng update đã cài. Không dùng phỏng đoán từ năm.

## Kiểm thử

`python tests/audit_static.py` (đã chạy tại môi trường hiện tại; kiểm tra tĩnh/mô hình Python độc lập).

`dotnet run --project tests/CoreTests.csproj` (test C# thuần, chưa chạy vì môi trường không có dotnet).

Runtime: ưu tiên AutoCAD 2023, sau đó 2013, 2014, 2015, 2016, 2017, 2018, 2019, 2020, 2021, 2022, 2024, 2025/2026 hai nhánh runtime, 2027. Xem AUDIT.md. Không đánh dấu Golden trước khi có bằng chứng.

## Nguồn tham khảo

- Tài liệu SSMEDITOR v3.0.8 SE trong RAR người dùng cung cấp, chỉ đọc HTML hướng dẫn, không thực thi BAT/DLL, không lấy mã nguồn. Các nhóm chức năng tham khảo: Quick Edit, Manage Sheets, Project Props, Excel, Insert Table, Sync Title Block, Safety.
- Autodesk Managed .NET compatibility: https://help.autodesk.com/cloudhelp/2027/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm
- AutoCAD 2025/2026 runtime update compatibility: https://help.autodesk.com/cloudhelp/2026/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm and https://help.autodesk.com/cloudhelp/2025/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm
- Publish API: https://help.autodesk.com/cloudhelp/2025/ESP/OARX-DevGuide-Managed/files/GUID-B08B5173-0C17-4663-BD1C-A40E4C8F3A75.htm
- RuntimeRequirements: https://help.autodesk.com/cloudhelp/2024/ENU/AutoCAD-Customization/files/GUID-1591CA01-EF87-48CD-952B-772FE26037F1.htm

## Backlog

DST thật và cây bộ môn; số hiệu, tiêu đề, metadata, chỉnh sửa hàng loạt có preview/rollback; Excel import/export; đồng bộ Block ATT; chèn danh mục; kiểm tra khổ giấy/tỷ lệ bằng PlotInfoValidator; chọn PC3/CTB/page setup hàng loạt; chất lượng, Bookmark, Layer; PDF page count, preview, hủy job, lưu restore xuyên phiên, installer EXE ký số. Chỉ triển khai sau khi baseline PaletteSet chạy được.
