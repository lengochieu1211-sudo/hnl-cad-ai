using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;

namespace HNL.VXT.UI.Infrastructure
{
    // Language is a display preference only. Canonical option values, CAD object names,
    // numeric settings, command names and enum mappings remain untouched.
    public sealed class VxtLanguage : INotifyPropertyChanged
    {
        private static string PreferenceFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HNL Tool", "Ceiling Framing Pro", "language.txt");

        public static VxtLanguage Instance { get; } = new VxtLanguage();
        private bool _english;
        private VxtLanguage()
        {
            try { _english = File.Exists(PreferenceFile) && File.ReadAllText(PreferenceFile).Trim() == "En"; }
            catch { _english = false; }
        }
        public bool IsEnglish => _english;
        public event PropertyChangedEventHandler PropertyChanged;

        public void Select(bool english)
        {
            if (_english == english) return;
            _english = english;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PreferenceFile));
                File.WriteAllText(PreferenceFile, english ? "En" : "Vi");
            }
            catch { /* A preference write failure must not interrupt drawing. */ }
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnglish)));
        }

        public static string Pick(string vi, string en) => Instance.IsEnglish ? en : vi;
        public static bool Matches(string displayed, string canonical)
            => string.Equals(displayed, canonical, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(displayed, English(canonical), StringComparison.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> Catalog =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Tắt HCF", "Stop HCF" },
            { "Thanh công cụ HCF", "HCF toolbar" },
            { "Cuộn để xem các chế độ vẽ", "Scroll to see drawing modes" },
            { "Cuộn các chế độ HCF", "Scroll HCF modes" },
            { "Layer cũ", "Legacy layers" },
            { "Mối nối ngang không có thanh đỡ", "Unbacked cross joints" },
            { "Chỉ dùng theo cấu tạo được duyệt. Mặc định kiểm tra thanh đỡ; không tự công nhận EI/chịu lực.", "Approved assembly only. Backing is checked by default; no EI or strength certification." },
            { "Đã đối chiếu cấu tạo hãng", "Manufacturer assembly checked" },
            { "4. Lỗ mở", "4. Openings" },
            { "Mặt bằng: chọn hai điểm trên tim tuyến. Mặt đứng: chọn 2 góc cửa/ô mở. Enter kết thúc.", "Plan: pick two points on the centreline. Elevation: pick two opening corners. Enter to finish." },
            { "Vẽ từ biên kín và tim XP thật (LINE/Polyline thẳng hoặc Block XP mẫu HCF có AP_TC_TRUC). Không đổi xương.", "Draw from a closed boundary and actual furring centrelines (LINE/straight polyline or HCF furring block with AP_TC_TRUC). Framing stays unchanged." },
            { "Dày từng lớp: 9;12,7.", "Layer thicknesses: 9;12,7." },
            { "Đã đối chiếu cấu tạo hãng cho tấm và mối nối", "Manufacturer board and joint assembly checked" },
            { "Tắt HCF: dừng xem trước và đóng giao diện; AutoCAD vẫn mở", "Stop preview and close HCF; AutoCAD stays open" },
            { "Vách", "Partition" },
            { "Mặt bằng", "Plan" },
            { "Mặt đứng", "Elevation" },
            { "Tạo vách", "Create partition" },
            { "1. Chế độ vẽ vách", "1. Partition mode" },
            { "Cách vẽ", "Drawing mode" },
            { "Vẽ xương đứng", "Draw studs" },
            { "Vẽ xương nằm", "Draw tracks" },
            { "Vẽ tấm", "Draw boards" },
            { "2. Xương đứng C", "2. C studs" },
            { "Bản C (mm)", "C web (mm)" },
            { "Cánh C", "C flange" },
            { "Mép gập C", "C lip" },
            { "Dày thép C", "C steel gauge" },
            { "Bước xương", "Stud centres" },
            { "Lệch đầu", "Start offset" },
            { "Đảo hướng rải", "Reverse layout" },
            { "Đảo tiết diện C", "Flip C profile" },
            { "3. Xương nằm U", "3. U tracks" },
            { "Bản U (mm)", "U web (mm)" },
            { "Cánh U", "U flange" },
            { "Dày thép U", "U steel gauge" },
            { "4. Lỗ mở (mặt đứng)", "4. Openings (elevation)" },
            { "Gia cố C đôi hai bên", "Double jamb studs" },
            { "5. Tấm thạch cao", "5. Boards" },
            { "Vẽ tấm trần chìm (TEST)", "Concealed boards (TEST)" },
            { "Nâng cao • Vẽ tấm (TEST)", "Advanced • Boards (TEST)" },
            { "Hướng tấm", "Board direction" },
            { "Bước XP max", "Max furring centres" },
            { "Dày từng lớp", "Layer thicknesses" },
            { "Mặt A – các lớp", "Face A layers" },
            { "Mặt B – các lớp", "Face B layers" },
            { "Rộng tấm", "Board width" },
            { "Dài tấm", "Board length" },
            { "Mảnh tối thiểu", "Minimum piece" },
            { "So le tối thiểu", "Minimum stagger" },
            { "Khe cắt", "Cut kerf" },
            { "Đã đối chiếu cấu tạo hãng cho hướng và mối nối", "Approved assembly direction and joint verified" },
            { "Cho phép mép ngang không có thanh liên tục (theo cấu tạo duyệt)", "Allow cross seam without continuous backing (approved assembly only)" },
            { "6. Layer và DIM", "6. Layers and dimensions" },
            { "Layer C", "C stud layer" },
            { "Layer U", "U track layer" },
            { "Layer gia cố", "Opening layer" },
            { "Layer tấm A", "Face A layer" },
            { "Layer tấm B", "Face B layer" },
            { "Layer tấm", "Board layer" },
            { "Vẽ DIM", "Draw dimensions" },
            { "7. Xem trước / vật tư", "7. Preview / material" },
            { "Chọn và xem trước", "Select and preview" },
            { "Tạo tấm", "Create boards" },
            { "Song song XP", "Parallel to furring" },
            { "Vuông góc XP", "Perpendicular to furring" },
            { "Tự động kết hợp", "Automatic mixed" },
            { "TEST: tuyến vuông góc liên tục; mặt đứng chữ nhật. Khung đơn.", "TEST: connected orthogonal path; rectangular elevation. Single frame." },
            { "Chọn cửa/ô mở bằng 2 điểm khi xem trước. Enter kết thúc.", "Pick two points for openings in preview. Enter finishes." },
            { "Vẽ độc lập từ biên kín và tim XP thực (LINE/Polyline thẳng). Không đổi xương hiện có.", "Independent closed boundary and real furring axes (straight LINE/polyline). Existing frame unchanged." },
            { "Dày từng lớp: 9;12,7. Nhập 0 để bỏ một mặt vách.", "Thicknesses: 9;12.7. Use 0 to omit one wall face." },
            { "Mặc định kiểm tra đỡ mối nối ngang. Không tự công nhận EI/chịu lực.", "Checks cross-joint backing by default. No fire or strength certification." },
            { "Tạo dùng đúng Preview; thay đổi thông số hoặc đối tượng nguồn phải xem trước lại.", "Create uses exact preview; changed parameters or sources require a new preview." },
            { "Điểm bắt đầu", "Start edge" },
            { "Tự động chọn", "Automatic" },
            { "Từ biên đầu", "From start edge" },
            { "Từ biên cuối", "From end edge" },
            { "Tấm đứng", "Vertical boards" },
            { "Tấm ngang", "Horizontal boards" },
            { "Tận dụng tấm cắt dư", "Reuse offcuts" },
            { "Tận dụng tấm dư", "Reuse offcuts" },
            { "Nối ngang không đỡ", "Unbacked cross-seams" },
            { "Đã kiểm tra cấu tạo", "Assembly checked" },
            { "Xác nhận cấu tạo khi tạo", "Confirm assembly on Create" },
            { "Chỉ tạo tấm sau khi kiểm tra hướng và mối nối theo cấu tạo được duyệt. Xem trước không thay đổi bản vẽ.", "Create boards only after checking direction and joints against the approved assembly. Preview does not change the drawing." },
            { "Chọn nguồn trong AutoCAD theo dòng lệnh. Tấm sẽ được xác nhận khi Tạo; xem trước không thay đổi bản vẽ.", "Select source in AutoCAD as prompted. Confirm boards on Create; preview does not change the drawing." },
            { "Trần chìm", "Concealed ceiling" },
            { "Trần nổi", "Lay-in ceiling" },
            { "Cấu hình", "Preset" },
            { "Chế độ tối ưu", "Optimization" },
            { "Phạm vi bố trí", "Layout boundary" },
            { "Chọn đường bao", "Select boundary" },
            { "Chọn Polyline", "Select polyline" },
            { "Chọn điểm", "Pick point" },
            { "Chọn điểm trong một hoặc nhiều vùng trần kín; Enter để kết thúc", "Pick points inside closed ceiling areas; Enter to finish" },
            { "Xương chính", "Main channel" },
            { "Bật hoặc tắt Xương chính", "Toggle main channels" },
            { "Hướng", "Direction" },
            { "Thiết lập", "Set direction" },
            { "Tự động: chọn khe âm • Chọn hướng: 2 điểm hoặc tuyến gấp khúc • HCN: thiết lập trực tiếp trên Cad", "Auto: choose shadow gap • Pick direction: 2 points or path • Rectangles: set in CAD" },
            { "Kiểu", "Layout" },
            { "Tâm tối thiểu", "Min centres" },
            { "Tâm tối đa", "Max centres" },
            { "Biên tối thiểu", "Min edge" },
            { "Biên tối đa", "Max edge" },
            { "Tâm Min", "Min centres" },
            { "Tâm Max", "Max centres" },
            { "Biên Min", "Min edge" },
            { "Biên Max", "Max edge" },
            { "XC tối thiểu", "Min main length" },
            { "Bước bù", "Increment" },
            { "Thêm XC cạnh khuyết", "Add main at recess" },
            { "Bật/tắt XC bổ sung tại cạnh khuyết.", "Toggle extra main channels at recesses." },
            { "Chiều dài XC tối thiểu", "Min extra main length" },
            { "Dùng Block động", "Use dynamic block" },
            { "Chọn", "Select" },
            { "Xương phụ", "Furring channel" },
            { "Bật hoặc tắt Xương phụ", "Toggle furring channels" },
            { "Khoảng cách XP", "Furring spacing" },
            { "Chọn hướng từng vùng", "Direction per region" },
            { "Ty treo", "Hangers" },
            { "Bật hoặc tắt Ty treo", "Toggle hangers" },
            { "Né MEP", "MEP clearance" },
            { "Bật/tắt né thiết bị MEP", "Toggle MEP avoidance" },
            { "Ưu tiên dịch cả hàng", "Prefer whole-row shift" },
            { "Khoảng hở MEP", "MEP clearance" },
            { "MEP dùng chung", "Shared MEP" },
            { "MEP cho XC", "MEP for main" },
            { "MEP cho XP", "MEP for furring" },
            { "Kích thước", "Dimensions" },
            { "Bật/tắt tạo Dim", "Toggle dimensions" },
            { "Đặt", "Place" },
            { "Chọn vị trí đặt DIM. Để DIM XC có sẵn: tắt rải XC, chọn biên trần, bấm Tạo và chọn XC hiện có.", "Pick dimension location. For existing main channels, turn off main layout, select boundary, click Create and select existing channels." },
            { "Chọn vị trí đặt DIM. Để DIM XP có sẵn: tắt rải XP, chọn biên trần, bấm Tạo và chọn XP hiện có (gồm MLINE).", "Pick dimension location. For existing furring, turn off furring layout, select boundary, click Create and select existing furring (including MLINE)." },
            { "Chọn vị trí đặt DIM. Để DIM Ty có sẵn: tắt rải Ty, chọn biên trần, bấm Tạo và chọn các Block Ty hiện có.", "Pick dimension location. For existing hangers, turn off hanger layout, select boundary, click Create and select existing hanger blocks." },
            { "Khoảng DIM", "Dim offset" },
            { "Cách hàng DIM", "Dim row spacing" },
            { "Xem trước", "Preview" },
            { "Cập nhật", "Refresh" },
            { "Cập nhật xem trước", "Refresh preview" },
            { "Ẩn", "Hide" },
            { "Ẩn xem trước", "Hide preview" },
            { "Đặt lại", "Reset" },
            { "Khôi phục mặc định", "Restore defaults" },
            { "Chọn biên", "Select boundary" },
            { "Chọn Hatch có sẵn", "Select existing hatch" },
            { "Giữ nguyên các Hatch nguồn. Chỉ tạo Ty, DIM và Block ô đầu theo đúng lưới Hatch.", "Keep source hatches; create hangers, dimensions and start-tile blocks on their grid." },
            { "Hệ khung", "Grid system" },
            { "Bật: Tạo Hatch mới từ Polyline. Tắt: Chọn Hatch có sẵn; chỉ tạo Ty/DIM/Block.", "On: create hatch from boundary. Off: select existing hatch; create hangers/dims/blocks only." },
            { "Khổ tấm (mm)", "Tile size (mm)" },
            { "Hatch có sẵn tự nhận diện khổ tấm từ mẫu HNL.", "Existing HNL hatch identifies tile size automatically." },
            { "Hướng T chính", "Main T direction" },
            { "Hatch có sẵn giữ nguyên hướng đã vẽ.", "Existing hatch retains its direction." },
            { "Gốc lưới / Đuổi tấm", "Grid origin / tile layout" },
            { "Block ô đầu", "Start-tile block" },
            { "Bật/tắt chèn Block ô đầu; không thay đổi vị trí lưới.", "Toggle start-tile block; grid origin stays unchanged." },
            { "Khi dùng Hatch có sẵn, gốc lưới tự đọc từ Hatch nguồn.", "For existing hatch, read grid origin from source hatch." },
            { "Chọn điểm đầu", "Pick start point" },
            { "Chọn block cửa", "Select door block" },
            { "Để trống để dùng ký hiệu ô đầu HNL.", "Leave blank to use the HNL start-tile mark." },
            { "Bật/tắt vẽ Ty treo", "Toggle hangers" },
            { "Tâm tối thiểu (mm)", "Min centres (mm)" },
            { "Ưu tiên Min; có thể giảm nếu cần. Max và bước bù phải được giữ.", "Prefer minimum spacing; may reduce if needed. Maximum and increment are enforced." },
            { "Tâm tối đa (mm)", "Max centres (mm)" },
            { "Giới hạn cứng khoảng cách giữa các Ty.", "Hard limit for hanger spacing." },
            { "Biên tối thiểu (mm)", "Min edge (mm)" },
            { "Ưu tiên Min tại đầu và cuối mỗi đoạn T chính.", "Prefer minimum distance at both ends of each main T." },
            { "Biên tối đa (mm)", "Max edge (mm)" },
            { "Giới hạn cứng khoảng cách từ Ty đến hai đầu đoạn T chính.", "Hard limit from hanger to each end of main T." },
            { "Bước bù (mm)", "Increment (mm)" },
            { "Khoảng cách tâm Ty là bội số của bước bù.", "Hanger centres are multiples of the increment." },
            { "Mặc định: AP_DIEM TY 06.2026. Thiếu Block trong DWG thì vẽ tròn.", "Default: AP_DIEM TY 06.2026. Use circles if the block is absent." },
            { "Bật/tắt DIM; giữ kiểu DIM đã chọn", "Toggle dimensions; keep selected dimension style" },
            { "Cách ghi DIM", "Dimension mode" },
            { "Một ô: DIM từng ô nguyên, mép cắt theo số đo thực. Gộp ô: tự tính số ô nguyên theo từng phương và DIM riêng mép cắt. Lưới + mép cắt: DIM dải lưới và mép cắt. Tổng: DIM tổng thể. Tắt: không tạo DIM.", "Single tile: dimension each full tile and actual cut edges. Grouped: count full tiles and separate cut edges. Grid + cut edges: dimension grid bands and cuts. Overall: overall dimension. Off: no dimensions." },
            { "Kiểu DIM", "Dim style" },
            { "Chọn kiểu DIM trong bản vẽ", "Select drawing dimension style" },
            { "DIM ngang", "Horizontal dim" },
            { "Tự động đặt DIM theo vùng giữa Polyline trần; các hàng DIM được tách để tránh chồng nhau.", "Auto-place dimensions along the ceiling boundary; separate dim rows to prevent overlap." },
            { "Khoảng DIM ngang", "Horizontal offset" },
            { "DIM dọc", "Vertical dim" },
            { "Tự động đặt DIM theo vùng giữa Polyline trần, tránh các lỗ và cạnh lõm khi chọn điểm neo.", "Auto-place dims within the ceiling boundary, avoiding holes and recesses at anchor points." },
            { "Khoảng DIM dọc", "Vertical offset" },
            { "Thêm DIM tổng (hàng ngoài)", "Add overall dim (outer row)" },
            { "Thêm hàng DIM tổng bên ngoài hàng DIM chính, không làm thay đổi các DIM mép cắt.", "Add an overall dimension row outside main dim rows; keep cut-edge dimensions." },
            { "DIM Ty treo", "Hanger dimensions" },
            { "DIM theo vị trí Ty thực tế trên từng thanh T chính, gồm khoảng từ đầu/cuối thanh đến Ty.", "Dimension actual hanger positions on each main T, including end offsets." },
            { "Vị trí DIM Ty", "Hanger dim location" },
            { "Khoảng DIM Ty", "Hanger dim offset" },
            { "Lớp bản vẽ", "Drawing layers" },
            { "Lớp có sẵn giữ nguyên thuộc tính; màu, nét, độ dày chỉ áp dụng cho lớp mới.", "Existing layers retain properties; colour, linetype and lineweight apply only to new layers." },
            { "Chọn layer DWG hoặc gõ tên layer mới.", "Select a DWG layer or enter a new layer name." },
            { "Màu", "Colour" },
            { "Kiểu nét", "Linetype" },
            { "Độ dày nét", "Lineweight" },
            { "T chính • ACI 1 (đỏ) khi xem trước trên CAD", "Main T • ACI 1 (red) in CAD preview" },
            { "T chính", "Main T" },
            { "T phụ dài • ACI 3 (xanh lá) khi xem trước trên CAD", "Long cross T • ACI 3 (green) in CAD preview" },
            { "T phụ dài", "Long cross T" },
            { "T phụ ngắn • ACI 5 (xanh dương) khi xem trước trên CAD", "Short cross T • ACI 5 (blue) in CAD preview" },
            { "T phụ ngắn", "Short cross T" },
            { "Ty treo • ACI 2 (vàng) khi xem trước trên CAD", "Hangers • ACI 2 (yellow) in CAD preview" },
            { "DIM • ACI 4 (cyan) khi xem trước trên CAD", "DIM • ACI 4 (cyan) in CAD preview" },
            { "Tạo trần nổi", "Create lay-in ceiling" },
            { "Tạo có cảnh báo", "Create with warning" },
            { "Tạo", "Create" },
            { "TẠO KHUNG XƯƠNG TRẦN", "CREATE CEILING FRAME" },
            { "✓ Tạo khung xương trần", "✓ Create ceiling frame" },
            { "Tùy chỉnh", "Custom" },
            { "Trần chìm tiêu chuẩn", "Standard concealed ceiling" },
            { "Bố trí truyền thống", "Traditional layout" },
            { "Cân đối", "Balanced" },
            { "Tiết kiệm vật tư", "Material economy" },
            { "Ưu tiên ổn định", "Stability first" },
            { "Theo phương ngang", "Horizontal" },
            { "Theo phương dọc", "Vertical" },
            { "Chọn hướng", "Pick direction" },
            { "Chọn hướng bằng 2 điểm", "Pick 2 points" },
            { "Chia vùng bằng hình chữ nhật", "Rectangular regions" },
            { "Tự động chọn hướng", "Auto direction" },
            { "Tự động", "Auto" },
            { "Cân đều hai đầu", "Equal end spacing" },
            { "Dồn về một phía", "Shift to one side" },
            { "Dồn theo Xương phụ", "Shift to furring" },
            { "Phía trên", "Above" },
            { "Phía dưới", "Below" },
            { "Bên trái", "Left" },
            { "Bên phải", "Right" },
            { "Ngang", "Horizontal" },
            { "Dọc", "Vertical" },
            { "Dưới", "Below" },
            { "Trên", "Above" },
            { "Trái", "Left" },
            { "Phải", "Right" },
            { "Theo cạnh ngắn", "Short edge" },
            { "Theo cạnh dài", "Long edge" },
            { "Tối ưu", "Optimize" },
            { "Cân biên", "Balance edges" },
            { "Điểm chọn", "Picked point" },
            { "Theo cửa", "From door" },
            { "Tắt", "Off" },
            { "Một ô", "Single tile" },
            { "Gộp ô", "Grouped tiles" },
            { "Tổng", "Overall" },
            { "Lưới + mép cắt", "Grid + cut edges" },
            { "Mặc định", "Default" },
            { "Đỏ", "Red" },
            { "Vàng", "Yellow" },
            { "Xanh lá", "Green" },
            { "Xanh dương", "Blue" },
            { "Trắng / Đen", "White / Black" },
            { "Xám", "Grey" },
            { "Xám nhạt", "Light grey" },
            { "Theo AutoCAD", "Follow AutoCAD" },
            { "Tối", "Dark" },
            { "Sáng", "Light" },
            { "Xanh HNL", "HNL blue" },
            { "Tím", "Purple" },
            { "Cam", "Orange" },
            { "Theo giao diện", "Follow theme" },
            { "Gọn", "Compact" },
            { "Tiêu chuẩn", "Standard" },
            { "Thoáng", "Spacious" },
            { "Lớp DIM", "Dim layer" },
            { "Lớp dùng khi ghi và xem trước kích thước. Nếu lớp chưa có, dùng thiết lập hiện hành.", "Layer for dimension preview and creation. If missing, use current drawing settings." },
            { "Chọn kiểu kích thước. Để trống để dùng kiểu hiện hành của bản vẽ.", "Select dimension style. Leave blank to use active drawing style." },
            { "Để trống: dùng kiểu kích thước hiện hành của bản vẽ.", "Blank: use active drawing dimension style." },
            { "Kiểm tra bố trí", "Check layout" },
            { "Kiểm tra: khoảng cách tối thiểu/tối đa • biên trần • Block XC/XP/Ty • kiểu DIM • tài nguyên bản vẽ.", "Check minimum/maximum spacing • boundary • channel/hanger blocks • dim style • drawing resources." },
            { "Chi tiết từng mảng (chọn M01, M02... để tìm Polyline):", "Region details (select M01, M02... to locate boundary):" },
            { "Chọn M01, M02... để tìm và làm nổi bật Polyline biên trần trong AutoCAD", "Select M01, M02... to highlight the ceiling boundary in AutoCAD" },
            { "Chạy kiểm tra chuẩn 6000×4000", "Run 6000×4000 standard test" },
            { "Chạy kiểm tra chuẩn bằng Core và API AutoCAD; chỉ dùng đối tượng tạm, không lưu vào DWG", "Run Core and AutoCAD API test using temporary objects only; do not save to DWG." },
            { "Phân tích nhanh", "Quick analysis" },
            { "Kiểm tra cấu hình, biên trần, Block, kiểu DIM và tài nguyên bản vẽ", "Check configuration, boundary, blocks, dim style and drawing resources" },
            { "Xuất gói chẩn đoán ZIP", "Export diagnostic ZIP" },
            { "Xuất gói đầy đủ để phân tích sâu khi có lỗi", "Export full diagnostic package for investigation" },
            { "Gói chẩn đoán gần nhất:", "Latest diagnostic package:" },
            { "Lệnh kiểm tra: HNLVXTGOLDEN • HNLVXTANALYZE • HNLVXTDIAG", "Test commands: HNLVXTGOLDEN • HNLVXTANALYZE • HNLVXTDIAG" },
            { "Nhấn để xem/ẩn chi tiết lỗi, cảnh báo và công cụ phân tích", "Expand/collapse details, warnings and analysis tools" },
            { "Màu ACI", "ACI colour" },
            { "HNL Tool - thời điểm build của đúng bộ cài đang chạy", "HNL Tool - build time of the running installer" },
            { "Né thiết bị", "Equipment clearance" },
            { "Né thiết bị MEP", "MEP clearance" },
            { "KÍCH THƯỚC Dim", "Dimensions" },
            { "Cài đặt Layer & Dim", "Layer & dim settings" },
            { "Layer & hiển thị", "Layers & display" },
            { "Layer & kiểu nét", "Layers & linetypes" },
            { "Layer & Dim", "Layers & dimensions" },
            { "Xem trước trên bản vẽ", "Drawing preview" },
            { "Phân tích & kiểm tra lỗi", "Analysis & checks" },
            { "Giao diện", "Appearance" },
            { "Chẩn đoán", "Diagnostics" },
            { "Bật Xương chính", "Enable main" },
            { "Bật Xương phụ", "Enable furring" },
            { "Bật Ty treo", "Enable hangers" },
            { "Đơn vị:", "Units:" },
            { "Đơn vị: mm", "Units: mm" },
            { "Layer/DimStyle này được dùng cho cả Preview Dim và Dim tạo thật.", "These layer and dim style settings apply to preview and created dimensions." },
            { "Chọn màu theo tên; giữ nguyên giá trị ACI hiện tại nếu không đổi.", "Select colour by name; preserve current ACI if unchanged." },
            { " • cùng màu Preview/Cad", " • Same colour in CAD preview" },
            { "Bố trí truyền thống: giữ cách bố trí đã kiểm chứng. Cân đối: ưu tiên bố trí đều và hợp lý. Tiết kiệm vật tư: ưu tiên giảm tổng vật tư. Ưu tiên ổn định: ưu tiên khoảng cách an toàn, tính đều và né thiết bị.", "Traditional: proven layout. Balanced: even and practical. Economy: reduce material. Stability: prioritise safe spacing, consistency and MEP clearance." },
            { "Giống Lisp: ưu tiên dịch Xương chính toàn cục trước; chỉ thêm Xương chính ngắn tại vùng cạnh khuyết khi vẫn chưa đạt điều kiện Max.", "As in Lisp: shift main channels globally first; add short channels at recesses only if max spacing remains unmet." },
            { "Không tạo Xương chính cục bộ ngắn hơn giá trị này. Mặc định HNL Tool: 500.", "Do not create local main channels below this length. HNL default: 500." },
            { "Sử dụng Block động", "Use dynamic block" },
            { "Block sử dụng", "Selected block" },
            { "Màu dùng chỉ số ACI 0–256. Lineweight -3 = mặc định, -2 = ByBlock, -1 = ByLayer.", "Colour uses ACI 0–256. Lineweight -3 = default, -2 = ByBlock, -1 = ByLayer." },
            { "Chế độ màu", "Theme" },
            { "Màu nhấn HNL", "HNL accent" },
            { "Màu chữ", "Text colour" },
            { "Cỡ chữ", "Font size" },
            { "Khoảng cách dòng", "Row spacing" },
            { "Khoảng cách cột", "Column spacing" },
            { "Khoảng cách các khối", "Section spacing" },
            { "Khôi phục giao diện mặc định", "Restore default appearance" },
            { "Đơn vị kích thước đang dùng trong HNL Tool - HCF", "Current dimension units in HNL Tool - HCF" },
            { "Khoảng cách tâm Min", "Min centre spacing" },
            { "Khoảng cách tâm Max", "Max centre spacing" },
            { "Khoảng cách tâm", "Centre spacing" },
            { "Khoảng cách biên Min", "Min edge spacing" },
            { "Khoảng cách biên Max", "Max edge spacing" },
            { "Khoảng cách biên", "Edge spacing" },
            { "Tiếng Việt", "Vietnamese" },
            { "Cài đặt", "Settings" },
            { "Cài đặt giao diện", "Appearance settings" },
            { "Dùng chung Trần chìm và Trần nổi", "Shared by concealed and lay-in ceilings" },
            { "Kiểu giao diện", "Appearance style" },
            { "Cổ điển", "Classic" },
            { "Ngôn ngữ", "Language" },
            { "Đóng cài đặt", "Close settings" },
            { "Tạo trần chìm", "Create concealed ceiling" },
            { "Tạo khung xương trần theo đúng kết quả Preview hiện tại.", "Create the ceiling frame using the current preview." },
            { "Có lỗi bố trí HARD được phép chỉnh thủ công. Nút này sẽ tạo đúng Preview hiện tại kèm cảnh báo.", "Manually overrideable layout warnings exist. Create using the current preview with warnings." },

            { "Chưa chọn biên trần", "No ceiling boundary" },
            { "Chưa chọn biên", "No boundary selected" },
            { "Chưa chọn", "Not selected" },
            { "Chọn Polyline hoặc Chọn điểm để bắt đầu xem trước.", "Select boundary or pick a point to start preview." },
            { "Chọn biên để xem trước.", "Select a boundary to preview." },
            { "Xem trước đang bật • thay đổi thông số để cập nhật.", "Preview is active • change settings to refresh." },
            { "✓ Đã cập nhật xem trước • chưa ghi đối tượng vào bản vẽ", "✓ Preview updated • no drawing objects written" },
            { "✓ Đã cập nhật.", "✓ Updated." },
            { "Chưa kiểm tra", "Not checked" },
            { "Đang kiểm tra", "Checking" },
            { "Cần kiểm tra", "Check required" },
            { "Đạt", "Passed" },
            { "Lỗi", "Error" },
            { "Chưa chạy phân tích. Bấm Phân tích nhanh để kiểm tra cấu hình và tài nguyên bản vẽ.", "No analysis yet. Click Quick analysis to check configuration and drawing resources." },
            { "Chưa có gói chẩn đoán ZIP.", "No diagnostic ZIP yet." },
            { "HNL Tool đang kiểm tra cấu hình, biên trần và tài nguyên bản vẽ...", "HNL Tool is checking configuration, boundaries and drawing resources..." },
            { "Không nhận được kết quả phân tích từ AutoCAD.", "No analysis result received from AutoCAD." },
            { "✓ Không phát hiện lỗi", "✓ No issues found" },
            { "Xem trước trực tiếp • tương thích V6.7.4 • AutoCAD 2019–2027", "Live preview • compatible with V6.7.4 • AutoCAD 2019–2027" },
            { "Chọn một block cửa mẫu để tự tìm các cửa cùng tên trong DWG.", "Select a sample door block to find matching doors in the DWG." },
        };
        public static bool HasTranslation(string text)
            => text != null && Catalog.ContainsKey(text.Trim());

        public static string English(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            return Catalog.TryGetValue(text.Trim(), out var en) ? en : text;
        }

        // DimStyle options combine exact DWG names with reserved HCF actions.
        // Only translate reserved HCF prefix/current marker, preserving actual style suffix.
        public static string OptionText(string text, bool english, bool dim = false)
        {
            if (!english) return text;
            if (!dim) return English(text);
            if (string.Equals(text, HNL.VXT.Core.Models.HcfDimStyleChoice.Current, StringComparison.Ordinal))
                return "Current";
            if (HNL.VXT.Core.Models.HcfDimStyleChoice.IsCreate(text))
            {
                var source = text.Substring(HNL.VXT.Core.Models.HcfDimStyleChoice.CreatePrefix.Length);
                return "Create HNL_DIM from " +
                    (string.Equals(source, HNL.VXT.Core.Models.HcfDimStyleChoice.Current, StringComparison.Ordinal)
                        ? "current" : source);
            }
            return text;
        }

        public static string Display(string text) => Instance.IsEnglish ? English(text) : text;

        // Bound status values can contain counts. Match the full known patterns,
        // not arbitrary substrings in user-created names or CAD error/file strings.
        public static string Status(string text)
        {
            if (!Instance.IsEnglish || string.IsNullOrWhiteSpace(text)) return text;
            var exact = English(text);
            if (exact != text) return exact;
            var m = Regex.Match(text, @"^(✓ )?(?:Đã chọn|Đã nhận|Chọn điểm) (\d+) mảng(?: trần)?(.*)$");
            if (m.Success)
            {
                var suffix = m.Groups[3].Value;
                suffix = Regex.Replace(suffix, @"^(\s*[,•]?\s*)(\d+) lỗ(?: trong)?$", "$1$2 holes");
                return m.Groups[1].Value + "Selected " + m.Groups[2].Value + " ceiling region(s)" + suffix;
            }
            m = Regex.Match(text, @"^Đã chọn: (\d+)$");
            if (m.Success) return "Selected: " + m.Groups[1].Value;
            m = Regex.Match(text, @"^✓ Chọn (\d+) Hatch lưới có sẵn$");
            if (m.Success) return "✓ Selected " + m.Groups[1].Value + " existing grid hatch(es)";
            if (Regex.IsMatch(text, @"^Xương chính \d+\s+•\s+Xương phụ \d+\s+•\s+Ty \d+\s+•\s+Dim \d+$"))
                return text.Replace("Xương chính", "Main").Replace("Xương phụ", "Furring").Replace("Ty", "Hangers");
            if (Regex.IsMatch(text, @"^T chính \d+\s+•\s+T phụ dài \d+\s+•\s+T phụ ngắn \d+\s+•\s+Ty \d+"))
                return text.Replace("T chính", "Main T").Replace("T phụ dài", "Long cross T").Replace("T phụ ngắn", "Short cross T").Replace("Ty", "Hangers").Replace("Hao hụt", "Waste");
            return text;
        }

        public static bool ConfirmReset(bool layIn)
        {
            var prompt = layIn
                ? Pick("Khôi phục thông số Trần nổi về mặc định?\n\nThông số đã chỉnh sẽ được thay thế. Không xóa đối tượng đã tạo trên bản vẽ.",
                       "Restore lay-in ceiling defaults?\n\nEdited settings will be replaced. Created drawing objects will not be deleted.")
                : Pick("Khôi phục thông số Trần chìm về mặc định?\n\nThông số đã chỉnh sẽ được thay thế. Không xóa đối tượng đã tạo trên bản vẽ.",
                       "Restore concealed ceiling defaults?\n\nEdited settings will be replaced. Created drawing objects will not be deleted.");
            return MessageBox.Show(prompt, Pick("HNL Tool – Khôi phục mặc định", "HNL Tool – Restore defaults"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        public static bool ConfirmDraftCreate(bool unbacked)
        {
            var text=unbacked
                ? Pick("Bạn đã bật Nối ngang không đỡ. Chỉ tạo nếu cấu tạo được duyệt cho phép mối nối không có thanh đỡ liên tục. HCF không chứng nhận EI/chịu lực.\n\nĐã kiểm tra và đồng ý tạo theo hình xem trước?", "Unbacked cross-seams are enabled. Create only if the approved assembly allows joints without continuous backing. HCF does not certify fire resistance or strength.\n\nHave you checked and do you agree to create the preview?")
                : Pick("Đã kiểm tra hướng tấm và mối nối theo cấu tạo được duyệt chưa? HCF không chứng nhận EI/chịu lực.\n\nĐồng ý tạo theo hình xem trước?", "Have you checked the board direction and joints against the approved assembly? HCF does not certify fire resistance or strength.\n\nCreate the preview?");
            return MessageBox.Show(text,Pick("HNL Tool – Xác nhận tạo tấm","HNL Tool – Confirm board creation"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
        }

        public static bool ConfirmAppearanceReset()
            => MessageBox.Show(
                Pick("Khôi phục giao diện mặc định? Không thay đổi thông số bố trí và bản vẽ.",
                     "Restore default appearance? Layout settings and the drawing will not change."),
                Pick("HNL Tool – Khôi phục giao diện", "HNL Tool – Restore appearance"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
