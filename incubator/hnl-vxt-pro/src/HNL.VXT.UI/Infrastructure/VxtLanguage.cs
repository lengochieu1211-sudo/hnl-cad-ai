using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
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
            { "Nâng cao • Vẽ tấm", "Advanced • Board layout" },
            { "✓ Đã cập nhật xem trước • số lượng/chiều dài lấy từ hình học cuối • chưa ghi đối tượng vào bản vẽ", "✓ Preview updated • counts and lengths from final geometry • no drawing objects written" },
            { "Preview cũ chưa giải phóng an toàn; HNL Tool đã hoãn vẽ lại để bảo vệ AutoCAD.", "Previous preview could not be safely released; HNL Tool postponed redraw to protect AutoCAD." },
            { "Không đủ tim XC/XP/Ty hợp lệ để DIM.", "Not enough valid main/furring/hanger axes for dimensions." },
            { "Bản vẽ lớn: HNL Tool vẫn hiển thị XC/XP + Dim; tạm ẩn Ty và đường hướng Preview để bảo vệ AutoCAD.", "Large drawing: main/furring and dimensions remain visible; hangers and direction guides are temporarily hidden to protect AutoCAD." },
            { "Bản vẽ rất lớn: HNL Tool tạm ẩn Ty/Dim/đường hướng Preview để bảo vệ AutoCAD. Dim vẫn được tính đầy đủ và sẽ tạo thật.", "Very large drawing: hangers, dimensions and direction guides are temporarily hidden to protect AutoCAD. Dimensions will still be calculated and created." },
            { "Bản vẽ lớn: HNL Tool tạm ẩn Ty và đường hướng Preview để bảo vệ AutoCAD.", "Large drawing: hangers and direction guides are temporarily hidden to protect AutoCAD." },
            { "Preview đang cập nhật; chưa thể vẽ tấm/vách.", "Preview is updating; board/partition drawing is not ready." },
            { "Preview trước chưa giải phóng.", "Previous preview has not been released." },
            { "Preview đã hủy hoặc đổi bản vẽ.", "Preview was canceled or the drawing changed." },
            { "Xem trước đã bị thay thế/ẩn. Chọn và xem trước lại.", "Preview was replaced or hidden. Select and preview again." },
            { "AutoCAD từ chối thêm đối tượng Preview transient.", "AutoCAD rejected a transient preview object." },
            { "Không thể xóa Preview cũ an toàn.", "Could not safely clear the previous preview." },
            { "Không thể giải phóng Preview cũ an toàn.", "Could not safely release the previous preview." },
            { "Không có đối tượng hoặc quá giới hạn Preview TEST. Chia vùng.", "No objects or TEST preview limit exceeded. Split the region." },
            { "Preview không sẵn sàng.", "Preview is not ready." },
            { "Xem trước sẵn sàng • bấm Tạo và xác nhận cấu tạo.", "Preview ready • click Create and confirm assembly." },
            { "Xem trước sẵn sàng • bấm Tạo.", "Preview ready • click Create." },
            { "HCF: Chưa có bản vẽ CAD đang hoạt động. Bấm Xem trước hoặc Tạo khi bản vẽ đã mở.", "HCF: No active CAD drawing. Click Preview or Create after opening the drawing." },
            { "HCF: Không xác định được danh tính bản vẽ Chọn điểm.", "HCF: Could not identify the point-picked drawing." },
            { "Xem trước sẵn sàng • mối nối ngang chưa xác minh.", "Preview ready • cross-joints not verified." },
            { "Xem trước bản chia tấm 2D • bấm Tạo.", "2D board layout preview ready • click Create." },
            { "Cảnh báo: Mối nối ngang chưa xác minh thanh đỡ. Chỉ là bản chia tấm 2D, không xác nhận cấu tạo.", "Warning: Cross-joint backing not verified. 2D board layout only; assembly not certified." },
            { "Chọn biên và tim XP thật. Xem trước bản chia tấm 2D, không thay đổi bản vẽ.", "Select the boundary and actual furring axes. Preview the 2D board layout without changing the drawing." },
            { "Chưa xem trước. TEST hình học 2D.", "No preview yet. 2D geometry TEST." },
            { "Đã ẩn xem trước.", "Preview hidden." },
            { "Thông số đã đổi. Chọn và xem trước lại.", "Settings changed. Select and preview again." },
            { "Thông số đã đổi trong lúc xem trước. Chọn và xem trước lại.", "Settings changed during preview. Select and preview again." },
            { "Đã hủy chọn; không tạo đối tượng.", "Selection canceled; no objects created." },
            { "Xem trước khác đang hoạt động; chọn lại nguồn.", "Another preview is active; select the source again." },
            { "Hatch nguồn chỉ dùng cho Trần nổi. Chọn Polyline trước khi vẽ Trần chìm.", "Source hatch applies only to lay-in ceilings. Select a polyline before drawing a concealed ceiling." },
            { "Hatch nguồn chỉ dùng Trần nổi. Chọn Polyline trước khi xem trước Trần chìm.", "Source hatch applies only to lay-in ceilings. Select a polyline before previewing a concealed ceiling." },
            { "Đang kiểm tra trước khi tạo…", "Checking before creation…" },
            { "Chọn nguồn trong AutoCAD; xem dòng lệnh (F2).", "Select source in AutoCAD; see the command line (F2)." },
            { "T chính --  •  T phụ dài --  •  T phụ ngắn --  •  Ty --", "Main T --  •  Long cross T --  •  Short cross T --  •  Hangers --" },
            { "Phương án từng lớp tính riêng; tổng tấm nguyên có tái dùng phế cùng mặt/cùng chiều dày, không cộng trực tiếp các số từng lớp.", "Each layer is calculated separately; whole-board totals reuse offcuts on the same face and thickness, rather than summing layer totals." },
            { "Số tấm là phương án cắt chữ nhật khả thi được thử; không cam kết tối ưu toàn cục. Các mảnh lõm dự toán theo hộp bao, không tự nhận phế hình lõm là tấm tái sử dụng.", "Board count is based on tested feasible rectangular cuts, not guaranteed global optimization. Concave pieces use bounding-box estimates; concave waste is not automatically counted as reusable." },
            { "Góc vuông: mép vách đã nối miter, xương không đè nhau. Nút liên kết/gia cố đặc thù hãng cần hoàn thiện từ hồ sơ duyệt.", "Right-angle corner: wall edges are mitered and framing does not overlap. Manufacturer-specific connections and reinforcement require approved details." },
            { "Mặt bằng chỉ ngắt tại lỗ mở do người dùng chọn; không suy diễn cao độ hoặc loại cửa.", "Plan breaks only at user-selected openings; no elevation or door type is inferred." },
            { "C/U và jamb là hình học minh họa theo tiết diện nhập; xác nhận loại gia cố, tải trọng, chiều cao và mối nối theo hồ sơ được duyệt.", "C/U and jamb geometry illustrates the entered sections; verify reinforcement, loads, height and joints against approved details." },
            { "Không tìm được phương án hợp lệ theo khung/mối nối.", "No valid arrangement found for framing and joints." },
            { "Chưa chọn XP.", "Furring axes have not been selected." },
            { "TEST chỉ vẽ bản vẽ đơn vị mm. Không tự quy đổi bản vẽ.", "TEST only draws in millimetre drawings. No automatic drawing conversion." },
            { "XP không cùng phương hoặc thanh đỡ không trực giao. Chọn từng vùng cùng hướng; TEST không tự suy ra.", "Furring axes are not parallel or backing is not perpendicular. Select each aligned region separately; TEST does not infer direction." },
            { "Preview hoặc thông số đã đổi. Chọn và xem trước lại trước khi Tạo.", "Preview or settings changed. Select and preview again before Create." },
            { "Nguồn đã xóa/đổi; xem trước lại.", "Source deleted or changed; preview again." },
            { "Hình học nguồn đã thay đổi; xem trước lại.", "Source geometry changed; preview again." },
            { "Kiểu DIM hiện hành đã thay đổi; xem trước lại.", "Current dimension style changed; preview again." },
            { "Không thể xóa Preview cũ, chưa tạo.", "Could not clear previous preview; nothing created." },
            { "Đã tạo đúng Preview; kiểm tra lại màn hình.", "Created using the exact preview; check the drawing." },
            { "Đã hủy; không tạo.", "Canceled; nothing created." },
            { "Đã hủy.", "Canceled." },
            { "Không tạo", "Not created" },
            { "Không đủ tim xương đỡ phù hợp.", "No suitable support axes." },
            { "Không có tim xương đỡ phù hợp.", "No suitable support axes." },
            { "Không đủ đỡ mối nối ngang.", "Insufficient cross-joint backing." },
            { "Không có tim xương khớp mép tấm.", "No support axis matches the board edge." },
            { "Mảnh tấm quá nhỏ.", "Board piece is too small." },
            { "Quá nhiều mảnh.", "Too many pieces." },
            { "Quá nhiều dải tấm.", "Too many board strips." },
            { "Quá nhiều xương.", "Too many framing members." },
            { "Lỗ mở nằm ngoài biên.", "Opening lies outside the boundary." },
            { "Lỗ mở lồng nhau.", "Nested openings." },
            { "Biên và lỗ mở giao/chạm nhau.", "Boundary and opening intersect or touch." },
            { "Vùng vượt giới hạn hình học TEST.", "Region exceeds TEST geometry limits." },
            { "Biên không có diện tích.", "Boundary has no area." },
            { "Chọn lại tuyến hoặc biên để xem trước.", "Select the centreline or boundary again to preview." },
            { "Chọn lại biên và XP để xem trước.", "Select the boundary and furring again to preview." },
            { "XC --  •  XP --  •  TY --  •  Dim --", "Main --  •  Furring --  •  Hangers --  •  Dimensions --" },
            { "Tấm trần", "Ceiling sheets" },
            { "Tùy chọn kỹ thuật", "Technical options" },
            { "Vẽ DIM tấm", "Board dimensions" },
            { "Layer DIM tấm", "Board DIM layer" },
            { "DimStyle tấm", "Board dim style" },
            { "Tắt HCF", "Stop HCF" },
            { "Thanh công cụ HCF", "HCF toolbar" },
            { "Cuộn để xem các chế độ vẽ", "Scroll to see drawing modes" },
            { "Cuộn các chế độ HCF", "Scroll HCF modes" },
            { "Layer cũ", "Legacy layers" },
            { "Mối nối ngang không có thanh đỡ", "Unbacked cross joints" },
            { "Chỉ dùng theo cấu tạo được duyệt. Mặc định kiểm tra thanh đỡ; không tự công nhận EI/chịu lực.", "Approved assembly only. Backing is checked by default; no EI or strength certification." },
            { "Đã đối chiếu cấu tạo hãng", "Manufacturer assembly checked" },
            { "4. Lỗ mở", "4. Openings" },
            { "Chọn lỗ mở", "Select openings" },
            { "Lùi xương (mm)", "Frame setback (mm)" },
            { "Từ mép hoàn thiện: cửa đi 3 cạnh, cửa sổ 4 cạnh. Nhập 0 nếu không lùi.", "From finished edge: door 3 sides, window 4 sides. Enter 0 for no setback." },
            { "Mặt bằng: chọn hai điểm trên tim tuyến. Mặt đứng: chọn 2 góc cửa/ô mở. Enter kết thúc.", "Plan: pick two points on the centreline. Elevation: pick two opening corners. Enter to finish." },
            { "Vẽ từ biên kín và tim XP thật (LINE/Polyline thẳng hoặc Block XP mẫu HCF có AP_TC_TRUC). Không đổi xương.", "Draw from a closed boundary and actual furring centrelines (LINE/straight polyline or HCF furring block with AP_TC_TRUC). Framing stays unchanged." },
            { "Dày từng lớp: 9;12,7.", "Layer thicknesses: 9;12,7." },
            { "Dày từng lớp, cách nhau bằng dấu ; (ví dụ: 9;12). Số thập phân theo CAD.", "Separate layer thicknesses with ; (e.g. 9;12). Decimal separator follows CAD." },
            { "Dày từng lớp, cách nhau bằng dấu ; (ví dụ: 9;12). Số thập phân theo CAD. Nhập 0 để bỏ một mặt vách.", "Separate thicknesses with ; (e.g. 9;12). Decimal separator follows CAD. Use 0 to omit one wall face." },
            { "Đã đối chiếu cấu tạo hãng cho tấm và mối nối", "Manufacturer board and joint assembly checked" },
            { "Tắt HCF: dừng xem trước và đóng giao diện; AutoCAD vẫn mở", "Stop preview and close HCF; AutoCAD stays open" },
            { "Vách", "Partition" },
            { "Mặt bằng", "Plan" },
            { "Mặt đứng", "Elevation" },
            { "Tạo vách", "Create partition" },
            { "1. Chế độ vẽ vách", "1. Partition mode" },
            { "Cách vẽ", "Drawing mode" },
            { "Dùng Block động C", "Use dynamic C block" },
            { "Dùng Block động U", "Use dynamic U block" },
            { "Dùng Block động tấm", "Use dynamic board block" },
            { "Chọn Block mẫu tấm khi xem trước; tấm cắt không chữ nhật giữ Polyline.", "Select the board sample during preview; non-rectangular cuts remain polylines." },
            { "Chọn Block mẫu C khi xem trước.", "Select the C sample block during preview." },
            { "Chọn Block mẫu U khi xem trước.", "Select the U sample block during preview." },
            { "Mặt bằng: chọn hai điểm tim tuyến. Mặt đứng: chọn Polyline kín lỗ mở. Enter kết thúc.", "Plan: pick two centreline points. Elevation: select closed opening polylines. Enter to finish." },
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
            { "Hướng rải C", "C stud direction" },
            { "Số hàng khung", "Frame rows" },
            { "1 hàng", "1 row" },
            { "2 hàng", "2 rows" },
            { "Khe giữa hai hàng (mm)", "Gap between rows (mm)" },
            { "Bố trí C hàng 2", "Row 2 stud alignment" },
            { "Cùng tim", "Aligned" },
            { "So le", "Staggered" },
            { "Lệch đầu tùy chỉnh", "Custom start offset" },
            { "Khoảng cách hai mặt đứng", "Elevation view gap" },
            { "Tối thiểu 200 mm khi bật kích thước; 100 mm khi tắt.", "Minimum 200 mm with dimensions on; 100 mm with dimensions off." },
            { "Nếu bước C khác hàng 1, chọn Lệch đầu tùy chỉnh.", "If C spacing differs from row 1, choose Custom start offset." },
            { "Khoảng cách hai mặt đứng tối thiểu 200 mm khi bật kích thước.", "Elevation view gap must be at least 200 mm with dimensions enabled." },
            { "Cùng tim/so le cần cùng bước C; chọn lệch đầu tùy chỉnh khi hai bước khác nhau.", "Aligned/staggered rows require identical C spacing; select Custom start offset for different spacings." },
            { "Hai hàng khung C/U độc lập; không có tấm giữa. Tấm hồi theo cấu tạo duyệt.", "Two independent C/U rows; no board in the cavity. Jamb returns follow approved details." },
            { "Hai mặt đứng đặt cạnh nhau; mỗi hàng có tấm mặt ngoài tương ứng, không có tấm giữa.", "Two elevations side by side; each row has only its corresponding outside board, with no board in the cavity." },
            { "Mặt đứng theo biên kín vuông góc; kiểm tra cấu tạo gia cố và liên kết theo hồ sơ duyệt.", "Elevation follows the closed orthogonal boundary; verify reinforcement and connections against approved details." },
            { "Không có C được vẽ để ghi kích thước tim xương.", "No C studs drawn for centre-to-centre dimensions." },
            { "Hai hàng khung giao nhau/quá gần ở các đoạn không kề.", "Two frame rows intersect or are too close along nonadjacent segments." },
            { "Lỗ mở không thuộc tuyến vách hai hàng.", "Opening is not on the two-row wall path." },
            { "Đoạn vách hai hàng quá ngắn tại góc.", "Two-row wall segment is too short at a corner." },
            { "Chỉ hỗ trợ 1 hoặc 2 hàng khung.", "Only one or two frame rows are supported." },
            { "Bố trí hàng 2 không hợp lệ.", "Invalid row 2 alignment." },
            { "3a. Hàng khung thứ hai", "3a. Second frame row" },
            { "Dùng thông số hàng 1", "Use row 1 settings" },
            { "Bản C hàng 2", "Row 2 C web" },
            { "Cánh C hàng 2", "Row 2 C flange" },
            { "Mép gập C hàng 2", "Row 2 C lip" },
            { "Dày C hàng 2", "Row 2 C thickness" },
            { "Bước C hàng 2", "Row 2 C spacing" },
            { "Bản U hàng 2", "Row 2 U web" },
            { "Cánh U hàng 2", "Row 2 U flange" },
            { "Dày U hàng 2", "Row 2 U thickness" },
            { "Lệch đầu hàng 2", "Row 2 start offset" },
            { "Từ đầu tuyến", "From path start" },
            { "Từ cuối tuyến", "From path end" },
            { "Trái → phải", "Left → right" },
            { "Phải → trái", "Right → left" },
            { "Hướng rải C tự động: từ đầu tuyến.", "Auto C layout: from path start." },
            { "Hướng rải C tự động: từ cuối tuyến.", "Auto C layout: from path end." },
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
            { "6. Kích thước", "6. Dimensions" },
            { "7. Lớp bản vẽ", "7. Drawing layers" },
            { "7. Lớp và hiển thị", "7. Layers & Display" },
            { "6. Lớp và hiển thị", "6. Layers & Display" },
            { "Layer C", "C stud layer" },
            { "Layer U", "U track layer" },
            { "Layer gia cố", "Opening layer" },
            { "Layer tấm A", "Face A layer" },
            { "Layer tấm B", "Face B layer" },
            { "Layer tấm", "Board layer" },
            { "Vẽ DIM", "Draw dimensions" },
            { "7. Xem trước / vật tư", "7. Preview / material" },
            { "8. Xem trước / vật tư", "8. Preview / material" },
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
            { "Layer & hiển thị", "Layers & Display" },
            { "Lớp và hiển thị", "Layers & Display" },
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
            { "Dùng chung 3 chế độ", "Shared across all 3 modes" },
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
            if (text.IndexOf('\n') >= 0)
                return string.Join("\n", text.Split('\n').Select(Status));
            if (text.StartsWith("⚠ ", StringComparison.Ordinal))
                return "⚠ " + Status(text.Substring(2));
            const string madePrefix="Đã tạo • ", madeSuffix=" • UNDO trong AutoCAD.";
            if(text.StartsWith(madePrefix,StringComparison.Ordinal)&&text.EndsWith(madeSuffix,StringComparison.Ordinal))
            {
                var body=text.Substring(madePrefix.Length,text.Length-madePrefix.Length-madeSuffix.Length);
                var translated=PreviewEnglish(body);
                if(translated!=body) return "Created • "+translated+" • UNDO in AutoCAD.";
            }
            var structured = PreviewEnglish(text);
            if (structured != text) return structured;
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

        // Only known HCF-generated complete patterns are translated. CAD symbol names and native errors pass unchanged.
        private static string PreviewEnglish(string text)
        {
            if (Regex.IsMatch(text, "^XC (\\d+) \u0111o\u1ea1n \u2022 (\\S+) m   \\|   XP (\\d+) \u0111o\u1ea1n \u2022 (\\S+) m$")) return Regex.Replace(text, "^XC (\\d+) \u0111o\u1ea1n \u2022 (\\S+) m   \\|   XP (\\d+) \u0111o\u1ea1n \u2022 (\\S+) m$", "Main $1 segments • $2 m   |   Furring $3 segments • $4 m");
            if (Regex.IsMatch(text, "^Ty (\\d+)  \u2022  Dim (\\d+)$")) return Regex.Replace(text, "^Ty (\\d+)  \u2022  Dim (\\d+)$", "Hangers $1  •  Dimensions $2");
            if (Regex.IsMatch(text, "^Preview qu\u00e1 n\u1eb7ng: (\\d+) thanh XC/XP\\. Ch\u1ecdn \u00edt v\u00f9ng; l\u1ec7nh T\u1ea1o v\u1eabn t\u00ednh \u0111\u1ee7\\.$")) return Regex.Replace(text, "^Preview qu\u00e1 n\u1eb7ng: (\\d+) thanh XC/XP\\. Ch\u1ecdn \u00edt v\u00f9ng; l\u1ec7nh T\u1ea1o v\u1eabn t\u00ednh \u0111\u1ee7\\.$", "Preview too heavy: $1 main/furring members. Select fewer regions; Create still calculates all members.");
            if (Regex.IsMatch(text, "^Preview (\\d+) thanh T v\u01b0\u1ee3t 3500\\. Ch\u1ecdn \u00edt v\u00f9ng; T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$")) return Regex.Replace(text, "^Preview (\\d+) thanh T v\u01b0\u1ee3t 3500\\. Ch\u1ecdn \u00edt v\u00f9ng; T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$", "Preview: $1 T members exceeds 3500. Select fewer regions; Create remains complete.");
            if (Regex.IsMatch(text, "^Preview qu\u00e1 n\u1eb7ng: (\\d+) thanh T\\. Ch\u1ecdn \u00edt v\u00f9ng; T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$")) return Regex.Replace(text, "^Preview qu\u00e1 n\u1eb7ng: (\\d+) thanh T\\. Ch\u1ecdn \u00edt v\u00f9ng; T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$", "Preview too heavy: $1 T members. Select fewer regions; Create remains complete.");
            if (Regex.IsMatch(text, "^Preview nh\u1eb9: \u0111\u1ee7 T, \u1ea9n DIM/Ty/Block\\. T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$")) return Regex.Replace(text, "^Preview nh\u1eb9: \u0111\u1ee7 T, \u1ea9n DIM/Ty/Block\\. T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$", "Reduced preview: all T members, dimensions/hangers/blocks hidden. Create remains complete.");
            if (Regex.IsMatch(text, "^Preview nh\u1eb9: \u0111\u1ee7 T, \u1ea9n Ty/Block\\. T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$")) return Regex.Replace(text, "^Preview nh\u1eb9: \u0111\u1ee7 T, \u1ea9n Ty/Block\\. T\u1ea1o v\u1eabn \u0111\u1ea7y \u0111\u1ee7\\.$", "Reduced preview: all T members, hangers/blocks hidden. Create remains complete.");
            if (Regex.IsMatch(text, "^\u26d4 C\u00f3 (\\d+) l\u1ed7i b\u1ed1 tr\u00ed\\. T\u1ea1o chu\u1ea9n s\u1ebd b\u1ecb ch\u1eb7n; c\u00f3 th\u1ec3 d\u00f9ng T\u1ea1o c\u00f3 c\u1ea3nh b\u00e1o \u0111\u1ec3 t\u1ea1o \u0111\u00fang h\u00ecnh xem tr\u01b0\u1edbc v\u00e0 ch\u1ec9nh th\u1ee7 c\u00f4ng\\.$")) return Regex.Replace(text, "^\u26d4 C\u00f3 (\\d+) l\u1ed7i b\u1ed1 tr\u00ed\\. T\u1ea1o chu\u1ea9n s\u1ebd b\u1ecb ch\u1eb7n; c\u00f3 th\u1ec3 d\u00f9ng T\u1ea1o c\u00f3 c\u1ea3nh b\u00e1o \u0111\u1ec3 t\u1ea1o \u0111\u00fang h\u00ecnh xem tr\u01b0\u1edbc v\u00e0 ch\u1ec9nh th\u1ee7 c\u00f4ng\\.$", "⛔ $1 layout errors. Standard Create is blocked; Create with warnings can use the exact preview for manual correction.");
            if (Regex.IsMatch(text, "^C\u00f3 (\\d+) c\u1ea3nh b\u00e1o b\u1ed1 tr\u00ed\\. M\u1edf Ki\u1ec3m tra b\u1ed1 tr\u00ed v\u00e0 b\u1ea5m Mxx \u0111\u1ec3 xem chi ti\u1ebft\\.$")) return Regex.Replace(text, "^C\u00f3 (\\d+) c\u1ea3nh b\u00e1o b\u1ed1 tr\u00ed\\. M\u1edf Ki\u1ec3m tra b\u1ed1 tr\u00ed v\u00e0 b\u1ea5m Mxx \u0111\u1ec3 xem chi ti\u1ebft\\.$", "$1 layout warnings. Open layout checks and click Mxx for details.");
            if (Regex.IsMatch(text, "^M\u1eb7t b\u1eb1ng \u2022 C: (\\d+) \u2022 N\u00e9t U: (\\d+) \u2022 M\u00e9p t\u1ea5m: (\\d+) \u2022 L\u1ed7 m\u1edf: (\\d+)\\. Kh\u00f4ng b\u00f3c s\u1ed1 t\u1ea5m t\u1eeb m\u1eb7t b\u1eb1ng\\.$")) return Regex.Replace(text, "^M\u1eb7t b\u1eb1ng \u2022 C: (\\d+) \u2022 N\u00e9t U: (\\d+) \u2022 M\u00e9p t\u1ea5m: (\\d+) \u2022 L\u1ed7 m\u1edf: (\\d+)\\. Kh\u00f4ng b\u00f3c s\u1ed1 t\u1ea5m t\u1eeb m\u1eb7t b\u1eb1ng\\.$", "Plan • C: $1 • U lines: $2 • Board edges: $3 • Openings: $4. Board quantities are not taken from plan.");
            if (Regex.IsMatch(text, "^M\u1eb7t \u0111\u1ee9ng \u2022 C/U \u0111\u00e3 v\u1ebd (\\d+/\\d+) \u2022 L\u1ed7 m\u1edf (\\d+) \u2022 M\u1ea3nh t\u1ea5m (\\d+) \u2022 T\u1ea5m nguy\u00ean (\\d+) \u2022 D\u01b0 (\\S+) m\u00b2 \u2022 Hao (\\S+) m\u00b2$")) return Regex.Replace(text, "^M\u1eb7t \u0111\u1ee9ng \u2022 C/U \u0111\u00e3 v\u1ebd (\\d+/\\d+) \u2022 L\u1ed7 m\u1edf (\\d+) \u2022 M\u1ea3nh t\u1ea5m (\\d+) \u2022 T\u1ea5m nguy\u00ean (\\d+) \u2022 D\u01b0 (\\S+) m\u00b2 \u2022 Hao (\\S+) m\u00b2$", "Elevation • C/U drawn $1 • Openings $2 • Board pieces $3 • Whole boards $4 • Reusable $5 m² • Waste $6 m²");
            if (Regex.IsMatch(text, "^M\u1ea3nh t\u1ea5m (\\d+) \u2022 T\u1ea5m nguy\u00ean (\\d+) \u2022 D\u01b0 (\\S+) m\u00b2 \u2022 Hao (\\S+) m\u00b2$")) return Regex.Replace(text, "^M\u1ea3nh t\u1ea5m (\\d+) \u2022 T\u1ea5m nguy\u00ean (\\d+) \u2022 D\u01b0 (\\S+) m\u00b2 \u2022 Hao (\\S+) m\u00b2$", "Board pieces $1 • Whole boards $2 • Reusable $3 m² • Waste $4 m²");
            if (Regex.IsMatch(text, "^\u0110o\u1ea1n (\\d+): th\u00eam (\\d+) C th\u01b0\u1eddng gi\u1eef b\u01b0\u1edbc t\u1ed1i \u0111a sau khi b\u1ed1 tr\u00ed jamb\\.$")) return Regex.Replace(text, "^\u0110o\u1ea1n (\\d+): th\u00eam (\\d+) C th\u01b0\u1eddng gi\u1eef b\u01b0\u1edbc t\u1ed1i \u0111a sau khi b\u1ed1 tr\u00ed jamb\\.$", "Segment $1: added $2 regular C studs to maintain maximum centres after jamb layout.");
            if (Regex.IsMatch(text, "^Th\u00eam (\\d+) v\u1ecb tr\u00ed C th\u01b0\u1eddng trong ph\u01b0\u01a1ng \u00e1n khung \u0111\u1ec3 gi\u1eef b\u01b0\u1edbc t\u1ed1i \u0111a quanh l\u1ed7 m\u1edf; gi\u1eef nguy\u00ean jamb\\.$")) return Regex.Replace(text, "^Th\u00eam (\\d+) v\u1ecb tr\u00ed C th\u01b0\u1eddng trong ph\u01b0\u01a1ng \u00e1n khung \u0111\u1ec3 gi\u1eef b\u01b0\u1edbc t\u1ed1i \u0111a quanh l\u1ed7 m\u1edf; gi\u1eef nguy\u00ean jamb\\.$", "Added $1 regular C stud positions to maintain maximum centres around openings; jambs retained.");
            if (Regex.IsMatch(text, "^\u2713 (\\d+) Hatch c\u00f3 s\u1eb5n \\(gi\u1eef nguy\u00ean Hatch\\)$")) return Regex.Replace(text, "^\u2713 (\\d+) Hatch c\u00f3 s\u1eb5n \\(gi\u1eef nguy\u00ean Hatch\\)$", "✓ $1 existing hatches (unchanged)");
            if (Regex.IsMatch(text, "^\u26d4 (\\d+) l\u1ed7i \u2022 \u26a0 (\\d+) c\u1ea3nh b\u00e1o$")) return Regex.Replace(text, "^\u26d4 (\\d+) l\u1ed7i \u2022 \u26a0 (\\d+) c\u1ea3nh b\u00e1o$", "⛔ $1 errors • ⚠ $2 warnings");
            if (Regex.IsMatch(text, "^(\\d+) c\u1ea3nh b\u00e1o$")) return Regex.Replace(text, "^(\\d+) c\u1ea3nh b\u00e1o$", "$1 warnings");
            if (Regex.IsMatch(text, "^\u26d4 (\\d+) l\u1ed7i$")) return Regex.Replace(text, "^\u26d4 (\\d+) l\u1ed7i$", "⛔ $1 errors");
            var c = Regex.Match(text, @"^(Trần|Mặt A|Mặt B) · Lớp (\d+) \(([^)]+) mm\) • (Song song XP|Vuông góc XP|Tấm đứng|Tấm ngang|Phối hợp): (.*)$");
            if (c.Success)
            {
                var side = c.Groups[1].Value == "Trần" ? "Ceiling" : c.Groups[1].Value == "Mặt A" ? "Face A" : "Face B";
                var dir = c.Groups[4].Value == "Phối hợp" ? "Combined" : English(c.Groups[4].Value);
                var tail = Regex.Replace(c.Groups[5].Value, @"^(\d+) tấm nguyên, (\d+) mảnh, dư (\S+) m²( ✓)?$", "$1 whole boards, $2 pieces, reusable $3 m²$4");
                return side + " · Layer " + c.Groups[2].Value + " (" + c.Groups[3].Value + " mm) • " + dir + ": " + English(tail);
            }
            // Transient guide labels are generated by Core, never a user symbol name.
            if (text.StartsWith("HNL Pro Q", StringComparison.Ordinal) || text.StartsWith("HNL Pro Tổng Q", StringComparison.Ordinal))
                return text.Replace("HNL Pro Tổng Q", "HNL Pro Total Q").Replace("Hướng chung", "Shared direction").Replace("Hướng", "Direction").Replace(" mảng", " regions").Replace(" hướng", " directions").Replace(" PA", " options").Replace(" | VT ", " | Material ").Replace(" | VC ", " | Collisions ");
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

        public static bool ConfirmDraftCreate(bool unbacked,bool ceiling=false)
        {
            var text=ceiling
                ? (unbacked?Pick("Cảnh báo: Chưa xác minh thanh đỡ tại mối nối ngang. Chỉ tạo bản chia tấm 2D để tham khảo, không xác nhận cấu tạo/EI/chịu lực.\n\nĐồng ý tạo đúng hình xem trước?","Warning: Cross-joint backing is not verified. Create only a 2D board layout for reference; no assembly/fire/strength certification.\n\nCreate the exact preview?")
                :Pick("Tạo bản chia tấm 2D đúng hình xem trước? HCF không xác nhận cấu tạo/EI/chịu lực.","Create the exact 2D board layout preview? HCF does not certify assembly, fire resistance or strength."))
                : unbacked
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
