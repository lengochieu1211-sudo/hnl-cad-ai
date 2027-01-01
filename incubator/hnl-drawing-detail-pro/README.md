# HNL Tool – Drawing Detail Pro 0.1.7 TEST
Mục tiêu AutoCAD 2013–2027 (Windows x64). Lệnh riêng HDP. **Chưa GOLDEN/PROD**. Không nhúng/thay đổi CAD AI, HCF, HCE hoặc LMP.

## Luồng dùng thử
1. Sao lưu DWG, mở Model, UCS World, mặt nhìn Top, Z=0. Zoom phạm vi cần trích. Gõ HDP, chọn Vung rồi hai góc một vùng có hình chiếu 2D.
2. Chọn Mặt bằng hoặc Mặt cắt đã có sẵn, đơn vị model, khổ A0–A3 ngang, tỷ lệ, mã/tên/ghi chú, chồng lấn thực tính theo mm. Hàng/cột 0 tự gợi ý theo sức chứa khổ in. Có thể chọn số hàng/cột thủ công nhưng không ép scale sai.
3. Xem trước sơ đồ phân khu, tự giữ tất cả, bỏ tích khu cần loại thủ công. Quét hình bao ModelSpace có quota 20.000 entity/1,8 giây; khối/xref/proxy/extent lỗi khiến trạng thái chưa kết luận; không tự bỏ khu. tên tự tránh trùng. Đổi thiết lập sẽ vô hiệu hóa Tạo layout cho tới lúc xem trước lại.
4. Tạo layout riêng: viewport khóa tỷ lệ, khung/tên/callout trên bản tổng, khung tên sinh mới, ghi chú, DIM phạm vi (mm), chọn dấu gạch chéo `/` (DIMTSZ 2.5 ở giấy) hoặc mũi tên. Chỉ mở đối tượng nguồn đọc; một transaction cho toàn bộ nội dung mới. Không xuất/ghi đè DWG hoặc xóa đối tượng nguồn. Kiểm tra từng tab, Plot Preview, UNDO trên bản sao.
5. CAD 2025 Update 1.4+ chọn .NET10 khi cài; 2026 Update 1.2+ cũng .NET10; bản cũ hơn .NET8. Nếu cập nhật CAD đổi runtime, chạy lại Setup và chọn đúng. Không đổi SECURELOAD/TRUSTEDPATHS.

## Mặt cắt A–A từ mặt bằng (sơ đồ 2D)
- HDP → MatCat, chọn hai đầu tuyến và phía nhìn rồi chọn Line/Polyline thẳng Z=0. Chỉ tính giao tuyến hình học thực; đoạn cong, block/Xref, đối tượng không hỗ trợ giữ cảnh báo và không suy diễn. Đoạn trùng tuyến, tiếp xúc đầu đoạn được phân biệt. Nhập cao độ sàn/trần tính mm, tỷ lệ và khổ; nếu không vừa một khổ thì yêu cầu đổi thiết lập. Xem trước và xác nhận. Tạo đường trong Layout riêng, không tạo mặt cắt kết cấu 3D, không vẽ vật liệu/chiều dày/tường/cửa suy đoán. Dims là chiều dài tuyến và cao độ đã nhập, không phải kích thước cấu kiện.

## Ranh giới
- Đây là chia **hình chữ nhật theo khổ/tỷ lệ/lưới**, chưa chia tự động theo phòng/trục hình học hoặc topology của biên lõm. Các chi tiết mặt cắt là viewport của hình chiếu có sẵn, không dựng mặt cắt kết cấu mới.
- Không đo/suy diễn cấu kiện hoặc vật liệu. DIM là kích thước phạm vi hình chữ nhật; các DIM/nhãn nguồn trong view vẫn nguyên. Chưa đo các điểm cấu kiện tự động, chưa hỗ trợ khung tên DWG tùy chọn.
- Viewport native không clone/explode Hatch, Block, Dynamic Block hoặc Xref; chỉ hiển thị theo layer/CAD hiện tại. Phải kiểm tra Xref đã resolve, viewport tương tác, title font, dim/print thực trên AutoCAD. Overlay dữ liệu khác nằm trong vùng cũng sẽ được hiển thị; chưa lọc tự động.
- Yêu cầu plotter DWG To PDF.pc3 và ISO full bleed đúng khổ, kiểm tra khổ trước khi ghi. Windows x64, không cam kết CAD LT hoặc 32-bit.
- 11 nhóm build dựa trên bảng tương thích Autodesk: 2013/14 net40 SDK 2013; 2015/16 net45 SDK 2015; 2017 net46; 2018 net46; 2019/20 net47; 2021–24 net48 SDK 2021; 2025/26 net8/net10; 2027 net10. Build và WPF smoke không phải host CAD runtime.
- Cài/gỡ riêng bundle HNL.DrawingDetailPro.bundle. Icon lấy đúng byte HCF gốc, không ghi đè HCF.
- Tham chiếu chính thức: https://help.autodesk.com/cloudhelp/2027/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm ; https://help.autodesk.com/view/ACD/2025/ENU/index.html?guid=GUID-A6C680F2-DE2E-418A-A182-E4884073338A ; https://help.autodesk.com/cloudhelp/2026/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm ; https://help.autodesk.com/cloudhelp/2026/ENU/OARX-DevGuide-Managed/files/GUID-61C22902-F63B-4204-86EC-FA37312D1B6E.htm .
- Title native duy nhất theo HCF, hiển thị timestamp build dùng chung 11 bridge và installer, giờ Việt Nam (UTC+7), không dùng thời gian mở phần mềm. Logo chỉ sử dụng ở bộ cài. Logo HCF từ commit 75f1b61c6c86b06e4f89d406805724e01cecf0f7, blob e1ac66d7f1c5b3721605713d3663f9fdab6aeaa5. Autodesk SDK chỉ làm compile reference, không đóng vào bộ cài.

## Checklist thử trên AutoCAD thật (bản sao DWG)
1. Đóng CAD; cài TEST. Nếu 2025 Update 1.4+ / 2026 Update 1.2+ tích đúng .NET10, bản cũ để mặc định. Không ép SECURELOAD hoặc đổi PGP.
2. Mở bản sao DWG, gõ HDP → Vung. UCS World, TOP, hai điểm cùng Z=0. Đơn vị INSUNITS phải đúng, nếu không chọn lại. Chọn A3/1:50 và xem trước. Đổi tỷ lệ hoặc bỏ hết khu thì nút tạo phải tắt. Bỏ 1 khu, kiểm bản chỉ mục riêng chỉ còn các khu được chọn.
3. Tạo: đúng số tab mới đã duyệt, khung tên/ghi chú, viewport khóa tỷ lệ, các DIM thực tính mm, DIM dấu / nếu chọn. Kiểm Plot Preview khổ đúng, text không cắt. Kiểm model không mất đối tượng, UNDO một lệnh phải hoàn tác trọn nhóm layout.
4. HDP → MatCat: chọn tuyến A–A cắt các Line/Polyline thẳng, phía nhìn, chọn đoạn nguồn. Nhập cao độ sàn và trần. Xem trước giao tuyến, cảnh báo đối tượng bỏ qua, tạo layout sơ đồ riêng. Đo lại chiều dài tuyến/chiều cao, đối chiếu đúng hướng A–B; không dùng như mặt cắt kết cấu chưa kiểm tra.
5. Thử DWG có block động/hatch/Xref: chỉ mục báo hình bao hoặc chưa kết luận, không tự bỏ khu. Nếu lỗi, giữ bản sao DWG và log AutoCAD, UNDO/kiểm layout/styling. Không chạy trên DWG sản xuất trước nghiệm thu.

## 0.1.7 · Mặt cắt cấu tạo theo thông số xác nhận
- Trong MatCat bật **Mặt cắt cấu tạo đầy đủ**. Các giá trị mẫu mm chỉ dùng sau khi đã đối chiếu bản vẽ/hiện trạng. Giao tuyến Line/Polyline được quy ước là tâm tường do người dùng xác nhận, không phải tự nhận diện loại tường. Tô trái/phải theo chiều nhìn hiện tại. Sàn: hoàn thiện/láng/bê tông. Trần: bê tông + tô dưới hoặc tấm trần/khoang treo. Tường có thể tới trần kết cấu hoặc trần hoàn thiện. Không tự đo độ dày vật liệu từ nét 2D.
- Lỗ mở khai báo tâm;đáy;đỉnh (mm) theo chiều nhìn, nhiều lỗ dùng |. Tâm phải trùng giao điểm, lỗ nằm trong chiều cao tường; không đoán cửa, không đóng khung cửa tự động. Nếu hai tâm gần gây chồng tường thì từ chối. Không tự tính ty treo, dầm, kết cấu chịu lực, chiều dày thiết kế.
- CAD output private new paper layout gồm polyline, hatch vật liệu, DIM tuyến và chiều cao hoàn thiện, legend. Xem trước và kiểm tra host CAD hatch/pattern/lineweight trước sử dụng thực.

## 0.1.7 · Audit thuật toán hình học và tham chiếu
- Nét tâm tường là dữ liệu người dùng xác nhận; không tự nhận diện cặp biên. Nếu góc giữa tuyến cắt và nét tâm đã biết, độ rộng giao cắt = chiều dày theo pháp tuyến / abs(sin(góc)), áp dụng từng lớp. Điểm ghép nhiều hướng khác nhau hoặc gần song song (sin <0,1) buộc chọn lại hoặc nhập chiều dày đã đo trên mặt cắt rõ ràng. Không nhầm nét chiếu đứng với mặt vật liệu bị cắt.
- Tham khảo khái niệm (không sao chép mã): FreeCAD Arch Section Plane https://github.com/FreeCAD/FreeCAD-documentation/blob/main/wiki/Arch_SectionPlane.md ; TechDraw Section View https://github.com/FreeCAD/FreeCAD-documentation/blob/main/wiki/TechDraw_SectionView.md ; IFC layer set https://github.com/IfcOpenShell/ifcopenshell_org_docs/blob/main/_sources/ifcopenshell-python/geometry_creation.rst.txt ; IFClite cut vs projection https://github.com/LTplus-AG/ifc-lite/blob/main/docs/guide/drawing-2d.md . AutoCAD hatch closed boundary + evaluate https://help.autodesk.com/view/OARX/2025/ENU/?guid=GUID-01A47A4F-9FC5-4DB6-8C3E-B72D75688965 ; viewport custom scale https://help.autodesk.com/view/OARX/2025/ENU/?guid=OARX-ManagedRefGuide-Autodesk_AutoCAD_DatabaseServices_Viewport_CustomScale .
- Hình học hiện tại là mặt cắt 2D cấu tạo theo tham số người dùng, không phải section plane 3D/BIM; chưa thể suy ra cao độ/chiều dày ẩn, chi tiết cấu kiện, mặt chiếu phía sau hoặc dầm/cửa. Cần nghiệm thu trực tiếp CAD thật cho hatch, bản vẽ và rollback trước dùng thực tế.

- Audit trình bày 0.1.7: riêng mặt cắt cấu tạo chừa 34 mm phía trên cho legend và mức cao độ, giữ mặt bằng/trích chi tiết cũ 20 mm. Dấu S/T đặt bên phải ngoài hình, lỗ mở nhỏ chỉ báo số lượng thay vì ép nhãn vào lớp mỏng. Sàn/trần theo bao ngoài tuyến và các tường đã xác nhận (quy ước dựng sơ đồ, không phải thông tin cao độ/biên tự nhận diện).
