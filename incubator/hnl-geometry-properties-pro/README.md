# HNL Geometry Properties Pro — 0.1.69 TEST

Current delivery: standalone native C# AutoCAD extension with HCF installer icon and WPF dockable palette. No LISP files/runtime required in the native-only setup. Original supplied LISP files are kept privately for parity comparison, never published here.

| Group | Original command names (native prefixed routing) |
|---|---|
| Measurements/output | TKT |
| Field management | CFM, APFIELD, CFA, CFE, CFL, CFB, CFS |
| Attribute selection | BAS, BASC, HNLATTSEL, HNLSEL, BASD |
| Field creation | AF, AFM, LF, LFM, BF |
| Offset and visual links | OFT, FIELDOBJECTS |

Open HGP to use the palette; all 20 original names available as HGP_<name> and HGP_NATIVE_<name>. Original unprefixed commands are NOT registered/replaced. Optional unknown-command fallback is OFF by default; if enabled, prompts before dispatch to HGP (does not override found original commands). No PGP/registry/startup/trusted-path changes. Native installer works without any LISP payload. 11 SDK bridge groups compile for AutoCAD 2013–2027; not runtime certification. TEST unsigned; do not bypass security blocks. See NATIVE-PARITY.md and AUDIT-0.1.53.md / AUDIT-0.1.54.md / AUDIT-0.1.55.md for outstanding differences and actual-host test matrix. Verify on copied DWG; real CAD and Excel host not available in CI.

## Historical development notes (superseded)
Below records old transitional migration state, not the current native-only installer. Historical wrapper required private payloads; do not mix it with the native-only delivery.

## C# migration preview
In Settings, explicitly enable the experimental native paths for AF/AFM/LF/LFM/BF/BAS/BASD, or use HGP_NATIVE_* keyboard commands. Existing original routes remain default. Native areas still require host acceptance; see NATIVE-PARITY.md. No silent fallback; no assertion of full parity.

Native TKT preview/table subset is now available via HGP_NATIVE_TKT (or explicit C# mode). It is not full TKT parity: tag generation, exact block templates, advanced style/column order, Excel/TXT remain in original route.

Native read-only Field manager available via HGP_NATIVE_CFM/APFIELD and CFE/CFA/CFL/CFB/CFS prefixed native routes. Repair, refresh and complete DXF reference proof remain in inherited commands; native path does not write drawing.

Native OFT supports a deliberately restricted verified direct-leaf path: local DXF evidence, single offset curve, exact Field code relink, transactional erase. Complex FIELDS, dependency/XData and multiple branches remain legacy. CFE native repair preview only, never writes. Deep DXF option exports local temporary snapshot and deletes it; no network.

0.1.18 TEST: native TKT column reorder, safe TXT literals preserving unmapped original settings, and native Excel COM export (no auto-save, selected CAD tables; actual Excel host acceptance pending). Final native parity still incomplete; see NATIVE-PARITY.md.

0.1.18 TEST: native LA destination top-level instance TAG selection and in-place bare Field update; restrict compound/multi-content and shared entities; table preview maintains readable minimum column widths with horizontal scroll. Source geometry unchanged. Native CAD acceptance pending.

0.1.18 TEST: native BTBL separate Block Attribute table, selected sample TAG auto-mapping, exact effective block name filtering, per-column TAG/formula controls and reordering, source STT or fallback numbering, linked/raw values and totals without geometry rescale. Sample selection outside current set, full config parity, annotation generation, real CAD Field context remain acceptance items.

0.1.18 TEST: restricted CFE Text/MText additive aggregate repair, read-only preview with immutable proof, explicit apply (fresh DXF evidence before transaction, exact Field ownership and code, successful evaluation and exact replacement check; rollback whole batch on conflict); standalone preview command remains read-only. Complex table slot/other Field cases inherited pending host parity.

0.1.18 TEST: correct original geometry TKT numbering and generated labels (STT numeric, Tên uses prefix/LAYER/suffix; existing Text retains its own content), MText center annotations and linked name cells, original object/table heights 2.5, text style selection, per-export table style and measured text-based dimensions. Original BTBL sort starts with Tên, not STT. No source object modifications. CFE preview window compile fix.

0.1.18 TEST: native generated or existing sample Block annotation + table, original standard TAGs and sample custom values, independent ordered columns, fixed custom values, geometry-linked quantity ATT even if table Field OFF; table links to generated STT/TEN/custom ATT, exact source Text unchanged. New definitions and refs are transaction-owned; sample definition not modified; only newly inserted tags are moved to non-overlapping locations measured from actual extents. Exact real CAD host acceptance still pending.

0.1.18 TEST: indexed Table content and MLeader block Attribute Field audit; owner+extra graph visits each physical Field once (no duplicate false positives from two roots); internal CFA requires exact local DXF proof. Restricted additive CFE repair now includes each exact Table cell/content slot, individually selectable, revalidates ownership and closes owner before Field update; all selected plans atomic. Other complex expression/repair variants remain pending.

0.1.18 TEST: CFE indexed proof ordering regression fixed; LA indexed Table content write and direct Field replacement, documented UCS→WCS for point prompts, invalid destination retry, guarded native MLeader MText/Block ATT copy via temporary resident object with distinct MLeader-owned Field proof; OFT repeat selection, rotated UCS, unique nested expression root proof and re-read DXF after confirmation, whole offset transaction. Unsupported/ambiguous paths remain explicitly gated pending real CAD acceptance.

0.1.18 TEST: all exact 91 original TXT keys checked; defaults, duplicate and empty-file rejection, integer-only STT/count validation, partial merge, original old-label upgrade, native per-drawing session state, reset to defaults, open TKT even no selection, add/remove/rescan loop, main HGP scale transfer and stale source recheck before write. Full BLK/BT mode-specific mapping remains next step.

0.1.18 TEST: native independent TBL/BLK/BT config specs, preserved disabled custom TAG/value/formula settings and row order, exact sample name restoration, explicit remap, saved configurations without DWG writes. BT sample may be selected independently outside target set; BT rescan separate from geometry. Fixed .NET 8 Reverse fixture overload.

0.1.18 TEST: native CFE original four modes, independent CFL/CFB scopes/source selection, error propagation through linked Field graph, valid nonselectable definition IDs, F2 detail/ref stats, optional Demand refresh, selected-source no-reference result suppression; exact picked Table cell/content, explicit zero-ID Table repair (zero only with proof), same-format/sibling identity and post-recompute Field checks. Native host acceptance still required; non-additive unknown expressions rejected, not rewritten.

0.1.18 TEST extends native OFT: verified leaf-only relinking for compound nested text, explicit branch selection for multiple offset curves, passive nested Xrecord and XData copy/readback; unsupported dependent objects still fail closed. Real host acceptance remains mandatory.

0.1.21 TEST: original TKT compact/expanded toggle and saved state, BTBL explicit 4-column preview pages plus all-column option (does not limit exported columns), Excel attach to running instance or create a new one while never quitting existing Excel on errors. Actual Excel/AutoCAD host acceptance still pending.

0.1.21 TEST includes a separate native-only setup. This binary excludes LISP payload and invocation at compile time, and contains all 18 namespaced C# entry points. Transition setup remains separate/private. Native installer refuses old transition resource directories, must uninstall old HGP first; no other bundle changed. See NATIVE-READ-ME.md and NATIVE-PARITY.md; no actual CAD host acceptance yet.

0.1.22 TEST: TKT now groups by layer when the layer export column is enabled, preserves geometric length for sorting separately from Field property values, treats absent sort quantities as zero; BTBL retains hidden-column sort mappings and original layer grouping. 

0.1.23 TEST restores original TKT linked aggregate using Table range Sum and original display conversion; releases acquired CAD COM object reference after measurement; hidden-sort test uses actual rendered STT rather than absent BT row-key metadata. CAD runtime still unverified.

0.1.24 TEST: exact original resource name prefixes with collision avoidance, Block annotation hidden custom sort inputs, explicit second point for rotated UCS Table selection and user-confirmed outer-instance TAG for nested shared ATT; OFT typed `FieldCodeWithChildren` for parent-direct compound text with direct token and child ID readback. Unknown/unproven graphs still reject. References: Autodesk [Field.GetFieldCodeWithChildren](https://help.autodesk.com/cloudhelp/2026/ENU/OARX-ManagedRefGuide/files/OARX-ManagedRefGuide-Autodesk_AutoCAD_DatabaseServices_Field_GetFieldCodeWithChildren_FieldCodeFlags.html), [Field.SetFieldCodeWithChildren](https://help.autodesk.com/cloudhelp/2024/ENU/OARX-ManagedRefGuide/files/OARX-ManagedRefGuide-Autodesk_AutoCAD_DatabaseServices_Field_SetFieldCodeWithChildren_FieldCodeFlags_FieldCodeWithChildren.html), [TableStyleDictionaryId](https://help.autodesk.com/cloudhelp/2024/ENU/OARX-ManagedRefGuide/files/OARX-ManagedRefGuide-Autodesk_AutoCAD_DatabaseServices_Database_TableStyleDictionaryId.html).

0.1.25 TEST restores source highlighting during AF/LF/BF destination selection and clears it on success/cancel/error, with a practical physical CAD/Excel acceptance checklist.

0.1.26 TEST: compact HCF-style typography (13 pt labels/control, 15 totals), aligned 30 px input and button rows, rounded TextBox template, concise status/tooltips instead of persistent explanatory paragraphs. Restored original TKT/BTBL sort labels tracking renamed custom columns while preserving sort indices. Important warnings remain contextual. Private audit confirmed 18 entry points from all 5 user-provided sources; host acceptance remains pending.

0.1.27 TEST restores exact separate TBL column defaults, BLK annotation defaults (switches sample to generated, leaves old sample untouched), BTBL defaults for mappings/sort/starting number; all unrelated settings—including table text height, scale, prefix and other modes—are retained. Native real WPF light/dark captures and reset regressions included.

0.1.28 TEST: actual Button template Padding bindings (previously ignored), 10 px side inset on command chips, 30 px arrows with 3 px gap, minimum 24 px table rows. Added real WPF template/bounds regressions; all commands and settings retained.

0.1.39 TEST: all three main measurement values now use the same 13 pt normal weight as adjacent labels, vertically centered in 30 px rows. Restores BTBL original sample TAG/value list and explicit target mapping, including appending + [TAG] in formula mode, enabling target column and naming an unnamed custom column. Safe preview still required. Rechecked 18 original commands across five private Lisp inputs. No physical CAD host/Excel acceptance yet.

### 0.1.39 – Lệnh tắt có điều kiện (native-only)
Mặc định tắt tất cả. Từng tên LISP giữ nguyên cho AutoCAD phân giải trước. Chỉ sự kiện UnknownCommand của DWG đang dùng mới tạo đề nghị chuyển sang HGP_, hủy khi bắt đầu lệnh/LISP khác hoặc chuyển/đóng DWG; timeout 5 giây, hỏi người dùng trước khi gọi. Không đăng ký lệnh trần, không sửa acad.pgp, không ghi vào LISP/registry/startup người dùng. Cấu hình riêng HGP được lưu nguyên tử trong LocalAppData. Native bridge khởi động cùng CAD để đọc lựa chọn qua các phiên, HGP_ vẫn demand-load như trước. Chưa nghiệm thu thứ tự resolver/late-load trên AutoCAD thật. Tham chiếu Autodesk Document.UnknownCommand (2027), LispWillStart, DocumentCollection events và SendStringToExecute.

### 0.1.39 – Ngôn ngữ & nhóm lệnh
Cài đặt ngôn ngữ Tiếng Việt/English lưu riêng, mở lại giao diện; bản native dùng bản dịch tường minh cho các chuỗi UI, cảnh báo, lỗi và lệnh CAD đã kiểm kê. Tên lệnh/từ khóa CAD, tên layer/block/TAG, dữ liệu người dùng, tiêu đề/cột bảng mặc định V101 được giữ nguyên để đối chiếu LISP/TXT; không dịch dữ liệu bản vẽ. Thu gọn mặc định bốn nhóm lệnh, nút riêng toàn chiều ngang, click/keyboard mở ngay phía dưới. Kiểm thử WPF hai ngôn ngữ với cùng kết quả bảng và lựa chọn. Chưa nghiệm thu trên CAD thực tế.

### 0.1.39 – Nghiệm thu bộ cài lệnh tắt
Kiểm tra bộ cài native vẫn cấm LISP và mọi dấu hiệu định tuyến LISP cũ. Thêm kiểm tra mã nguồn chính xác chỉ có một lệnh gửi trong nhánh native, mục tiêu HGP_ từ danh sách 18 tên cho phép, cùng DWG đang dùng, trạng thái idle và xác nhận; kiểm tra 39 command manifest không có tên trần; cả bốn lựa chọn runtime phải cài/gỡ sạch. Việc dùng SendStringToExecute trong nhánh native chỉ gửi tên lệnh CAD thuộc HGP, không nạp/thực thi Lisp. Không sửa gate CAD AI/MCP.

### 0.1.39 – Thanh lệnh dọc bên phải
Bốn nút riêng trên thanh phải nằm giữa nút tắt và cài đặt; mặc định không nhóm nào mở. Chọn nút để hiển thị nội dung nhóm bên trái, chọn nhóm khác đóng nhóm trước, bấm lại để đóng. Nhãn ngắn VI/EN, tooltip tên đầy đủ và viền trạng thái đang chọn. Không còn bốn hàng tiêu đề dưới TKT. Không thay đổi 18 route, phép tính hoặc bộ cài lệnh tắt. Kiểm thử WPF nút nhóm, tối thiểu 650×420, giao diện VI/EN và điều hướng thực.

### 0.1.39 – Hai nút điều hướng dọc
Khối lượng (TKT) và Mở rộng trên thanh phải gọn 66px, sau đó nút tắt đỏ, Cài đặt dưới cùng. TKT mặc định chỉ hiện chọn đối tượng, tổng số và bảng/cấu hình; Mở rộng là màn riêng gồm bốn nhóm lệnh, từng nhóm mở/thu gọn độc lập. TKT quay lại giữ nguyên tổng số/lựa chọn; cài đặt quay về màn trước. Không thay đổi lệnh, số lượng, công thức, ngôn ngữ, cơ chế lệnh tắt hoặc bộ cài. Kiểm thử thực WPF hai ngôn ngữ, kích thước 540×420, render đúng nội dung đã chọn.

### 0.1.39 – Thanh dọc và nút mở nhóm đồng bộ HCF
Đối chiếu mã HCF exact 75f1b61c6c86b06e4f89d406805724e01cecf0f7 `VxtPaletteView.xaml`: tab 34px, chữ Segoe UI 10.5 SemiBold xoay -90°, không icon theo yêu cầu HGP; tab cao 108px nằm trong phạm vi HCF 99–117px. Viền trái accent 2px khi chọn, nền AccentSoft, stop và gear 34px. Nhóm lệnh dùng card padding10/margin7, tiêu đề 12 SemiBold, cột chevron 24px; Path đóng 6×10, mở 10×6, nét 1.5 bo đầu và màu accent khi mở. Không tự thêm hover làm nhấp nháy. Đủ 18 lệnh, dark/light VI/EN; không đổi backend hay alias safety.

### 0.1.37 – Audit chuyên sâu định lượng và Field
Đối chiếu lại đủ năm nguồn LISP theo SHA256 đã xác minh; sửa BTBL sắp xếp giá trị công thức chưa làm tròn, Field DXF chỉ đọc phần header trước data/cache, đếm đủ slot mất, chặn graph sai/cycle/child không đúng kiểu, OFT không xóa nguồn nếu còn phụ thuộc ngoài phương án, CFE kiểm tra root riêng và CFL/CFB không báo thiếu liên kết khi nguồn chưa đọc đủ. Không thay giao diện HCF. Chi tiết và phạm vi nghiệm thu: AUDIT-0.1.37.md.

### 0.1.39 – FIELDOBJECTS native
Tích hợp lệnh FIELDOBJECTS trong Mở rộng → Kiểm tra và quản lý Field, giữ tên gốc; HGP_FIELDOBJECTS và HGP_NATIVE_FIELDOBJECTS, mặc định shortcut tên gốc OFF. Single nested, Multiple TEXT/MTEXT/INSERT + ATT/TABLE, nguồn Field 331/360 xác minh từ DXF cục bộ, viền xanh nguồn Field/đỏ đối tượng tham chiếu/vàng kết nối, margin viewheight/50, dựa vào toàn bộ góc chiếu DCS với transform nested hợp lệ. Hiển thị TransientManager không ghi DWG, đổi viewport refresh khi chuột di chuyển, Enter/Esc/click để thoát và xóa transient riêng; chưa chứng minh thoát mọi ký tự như grread và host thực tế. 19 lệnh, 41 alias, bản native không nhúng LISP; 5 payload riêng chỉ còn cho transitional build cũ.

0.1.39: sửa tương thích IntegerCollection (không triển khai IDisposable); mỗi hiển thị FIELDOBJECTS yêu cầu sub-drawing mode trống từ TransientManager, không dùng số cố định. Vẫn chỉ xóa Line tạm do HGP tạo riêng.

0.1.40 TEST: FIELDOBJECTS bounded all attempted references (including missing), bounded large attribute selections, parallel-view-only projection and active viewport validation, retained unconfirmed transient cleanup rather than disposing live graphics. See AUDIT-0.1.40.md.

0.1.41 TEST: smoke harness compile import only; same .40 audit.

0.1.42 TEST: preflight Excel rectangular cell capacity before any cell reads, early TKT selection cap, atomic TXT config export. See AUDIT-0.1.42.md.

0.1.43 TEST: five HCF material palettes, light/dark and saved skin. Main host still modal; dockable PaletteSet separate next milestone.

0.1.44 TEST: native edition uses actual Autodesk PaletteSet, auto-hide/close/properties buttons, Left/Right docking. One owned native palette, per-DWG selection state, guarded fixed HGP re-entry. WPF embedded-host test is not AutoCAD host pin verification. Transitional edition stays modal.

0.1.45: embedded WPF regression uses FIELDOBJECTS, a native route in both compile editions.

0.1.46 TEST: compact HCF skin/color mode selectors, follow COLORTHEME when active and idle, persisted manual/auto choice, embedded and skin images rendered directly from WPF with pixel checks. Physical CAD frame/pin still unverified.

0.1.47: dropdown templates own fresh theme brushes; avoid WPF freezing shared live drawing brushes.

0.1.48: palette lifecycle invalidates stale measurements on observed database mutations, refreshes in idle under doc lock, cancels queued actions on other CAD commands, keeps panel disabled during active command, retains navigation and valid scale. Actual host event/undo remains acceptance-required.

0.1.49 TEST: compensated scaled quantity sums; TKT and BTBL totals remain schema/Field-compatible; bounded Field expressions and verified previous source selection.

0.1.50 TEST: native BAS 1.2.1 functionality, adds BASC (one table cell/first Field only), expands BAS/BASD to TEXT/MTEXT, no table selection in BASC. Native 20 commands; transition private original BAS 1.1.8 remains unchanged, new BASC always native.

0.1.51 TEST: preserve original CFE repair mode validation and follow-up error-selection pass using same source selection. No broad repair expansion beyond verified original semantics.

0.1.52 TEST: original Field Manager session options remembered per DWG, quick command does not overwrite CFM action set, CFS input validation and independent cancellation/selection preservation.

### 0.1.65 TEST: Nhận diện AutoCAD khi cài
Setup xác minh acad.exe và version qua HKLM/HKCU 32/64-bit, hiển thị các bản 2013–2027 và tự chọn .NET 8/10 khi rõ ràng. AutoCAD 2025 từ Update 1.4 (25.0.189), 2026 từ Update 1.2 (25.1.179) chọn .NET10. Nếu trạng thái không xác định hoặc nhiều bản cùng đời dùng khác .NET, kiểm tra thủ công; chỉ một runtime mỗi đời trong manifest. Có thể cài trước khi chưa có CAD. Sau cài, kiểm tra SHA256 manifest và 11 DLL với hash đóng trong EXE; cảnh báo bản HGP khác, không tự xóa.

### 0.1.65 TEST: kiểm tra bản đang nạp
Gõ HGP_DIAG để xem phiên bản/build thực tế, đường dẫn assembly, MVID, SHA-256 tệp, manifest và tiêu đề palette hiện tại. Lệnh chỉ đọc, không đổi bản vẽ. HGP đặt lại tiêu đề palette sau khi mở và ở lần idle đầu tiên, vẫn giữ nguyên GUID và cách ghim/dock. Các 43 lệnh cũ giữ nguyên; bổ sung HGP_DIAG, không đăng ký lệnh LISP gốc.

### 0.1.65 TEST: STT bảng Block mẫu
Khi chọn mẫu mới hoặc tự nhận TAG, STT mặc định ở cột đầu tiên, kể cả Block không có TAG STT. BLK vẫn tự đánh số theo STT bắt đầu và sắp xếp; TAG ghi vào Block là tùy chọn. BTBL giữ giá trị TAG STT có sẵn nếu có như lệnh gốc, tự đánh số khi không gán hoặc TAG rỗng. Cấu hình đã lưu (kể cả thứ tự tự chỉnh, hoặc tắt STT) được giữ nguyên khi mở lại đúng mẫu. Chỉ thao tác tự nhận TAG/mẫu mới/khôi phục mặc định đặt lại thứ tự.

Cả hộp Block mẫu và Block ký hiệu mới hiển thị Tiền tố, Hậu tố, STT bắt đầu như C93 của LISP gốc. Giá trị dùng chung với TKT chính, cập nhật vào xem trước, tạo bảng và ký hiệu; Lưu & quay lại mới ghi cấu hình, Hủy không ghi. STT bắt đầu phải là số nguyên dương.

### 0.1.65 TEST: đồng bộ bố trí và sắp xếp
Ba ô STT bắt đầu, Tiền tố, Hậu tố trong cả hai chế độ Block dùng đúng hàng nhập của TKT chính, cùng kích thước, lề, nhãn và thứ tự. Sắp xếp 1 mặc định gần nhất, sắp xếp 2/3 không dùng; vô hiệu hóa các điều khiển phụ khi sắp xếp 1 không dùng nhưng giữ nguyên giá trị đã lưu.

### 0.1.65 TEST: kiểm tra lại nhóm Field và nút palette
Bấm lệnh từ HGP có log F2 xếp hàng/bắt đầu/chạy/kết thúc hoặc hủy rõ ràng; focus đúng bản vẽ, chỉ chuyển lệnh native được phép. CFE/CFA/CFL/CFB/CFS/CFM/APFIELD trả tập chọn qua cùng cơ chế xác minh sau lệnh như BAS/BASC. Chỉ đọc các Field đã xác minh; đối tượng chưa có Field không gọi GetField, không coi lỗi đọc là rỗng. BASC không xóa tập chọn cũ nếu chưa chứng minh ô đầu không có Field. DXF tạm chỉ chạy khi người dùng đồng ý; cảnh báo nếu dữ liệu chưa đủ để kết luận thiếu liên kết.

### 0.1.66 TEST: Audit bố trí và quét lại BTBL
- Dãy nút HCF dọc cách đều; nút chân bảng theo chiều rộng nội dung, nhóm TXT/Excel hai cột; nhãn và ô nhập canh hàng đồng nhất, tránh va chạm tiếng Anh/Việt. Combo dài cắt chữ có tooltip, tiêu đề bảng xuống dòng, ô Field dài có thanh cuộn.
- Kiểm tra WPF thật các skin, kích thước tối thiểu/thường, tiếng Việt/Anh, sáng/tối; ảnh render 125/150% không phải mô phỏng kiểm tra DPI của Windows/AutoCAD host.
- Quét lại BTBL chỉ nhận INSERT có ATT; không mất mẫu đã chọn hoặc tập nguồn cũ khi hủy/không có ATT. Chưa nghiệm thu trên CAD thật.

### 0.1.67 TEST: tăng tốc TKT, Excel và khung Field
- Ghi bảng theo lô, tạm dừng tái tạo bảng đúng V101 rồi khôi phục trong finally, vẫn kiểm Field và giao dịch UNDO đầy đủ. Tìm gần nhất và tránh đè ký hiệu theo chỉ mục chính xác, không đổi thứ tự/tọa độ. Bộ nhớ đệm đo chữ theo phạm vi xuất. Nhật ký F2 đo từng giai đoạn, số ô/Field/ký hiệu và lần dùng lại số đo.
- Excel giữ bảng CAD, workbook mới chưa lưu, đọc GetText như gốc, đọc thay thế khi lỗi; ghi vùng A1/Value2 theo lô, phương án tương thích có giới hạn và lỗi COM chi tiết. Không tự lưu hoặc đóng Excel của người dùng.
- FIELDOBJECTS giữ màu xanh/đỏ/vàng và khoảng viền VIEWSIZE/50, thêm đường viền tương phản theo kích thước khung nhìn, không nhấp nháy theo chuột; giới hạn số đường tạm.

### 0.1.68 TEST candidate (hold)
BTBL chỉ đánh giá giá trị sắp xếp thô của các cột được chọn. Giữ nguyên công thức hiển thị, lỗi công thức, thứ tự gần nhất, dữ liệu và Field. Chưa phát hành; chờ kiểm thử CAD thật.

### 0.1.69 TEST: dựng bảng một lần
CAD2023 868 dòng: phase dựng bảng .67 mất 713 giây, gồm cả bỏ suppress và GenerateLayout. Dùng một lần khôi phục tái tạo theo API Autodesk; đối chiếu kích thước và các liên kết Field sau dựng; log trước từng bước. Chờ thử lại cùng bản vẽ.
