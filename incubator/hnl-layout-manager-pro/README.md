# Monorepo integration – v2.2.3 DEV

Active repository: `lengochieu1211-sudo/hnl-cad-ai`, branch `research/hnl-layout-manager-pro-dev`. Public source, isolated under `incubator/hnl-layout-manager-pro`. Do not run the old private-repository publication steps in historical notes. Actual CI lives in root `.github/workflows/hnl-layout-*.yml`; nested workflows are standalone templates retained for regression. Never merge MAIN without approval. CAD 2023 first; 2013/2014 still require local SDK references. Runtime pending.

# HNL Tool – Layout Manager Pro v2.2.0 TEST

**Một lệnh LTO – C# PaletteSet – mục tiêu AutoCAD 2013–2027 x64.**

## Bản EXE TEST
`HNL_Layout_Manager_Setup_2_2_0_TEST.exe` là trình cài kiểu build tại máy người dùng, không phải bộ FULL có DLL đã biên dịch. Trình cài đã cross-compile thành PE Windows x64, chưa chạy trên Windows.

1. Máy Windows x64 có AutoCAD bản đầy đủ, cài ở `C:\Program Files\Autodesk\AutoCAD <year>` và .NET SDK 10 x64 chính thức của Microsoft. Có thể cần mạng tới NuGet để tải reference assemblies. Không tự tải SDK hay thay đổi Windows Security/AutoCAD Security.
2. Đóng tất cả AutoCAD. Không nạp đồng thời Lisp LTO cũ; nếu có bundle Layout cũ, di chuyển nó ra ngoài ApplicationPlugins trước, giữ nguyên HCF/HCE/AI CAD.
3. Chạy EXE, xác nhận các phiên bản được tìm thấy. Log thể hiện phiên bản được bỏ qua. Tất cả mục tiêu đã phát hiện phải build thành công mới bắt đầu chép bundle.
4. Bundle riêng theo năm ở `%APPDATA%\Autodesk\ApplicationPlugins\HNL.LayoutManager.TEST.<year>.bundle`; không ghi đè bundle cũ. Mở CAD, thử `LTO` trên bản sao DWG. AutoCAD có thể yêu cầu xác nhận nạp plugin unsigned theo chính sách sẵn có; không hạ SECURELOAD hoặc tắt antivirus.
5. Nếu có lỗi, xem file log tại `%LOCALAPPDATA%\HNL\LayoutManager\Logs`. Để gỡ TEST, đóng AutoCAD rồi di chuyển hoặc xóa chính xác thư mục `HNL.LayoutManager.TEST.<year>.bundle` của năm cần gỡ. Không xóa các bundle HNL khác. Cài lại yêu cầu gỡ bundle TEST trước.

**Giới hạn:** chỉ nhận diện đường dẫn CAD mặc định, không LT/32-bit; không phát hành DLL hoặc ký số trong mốc này. Không bảo đảm mọi năm biên dịch thành công. AutoCAD 2025/26 phải có runtimeconfig nhận diện rõ .NET 8/10. Nếu cấu hình không rõ, bỏ qua thay vì đoán. Trường hợp có nhiều phiên bản, lỗi chép bundle sau khi đã chép một phần sẽ được ghi rõ trong log; không xóa cài đặt đã có.

## PaletteSet
Nền tối, chữ sáng, vàng HNL, nút bo góc, nhóm Hồ sơ / Tăng tốc / Xuất PDF; cùng một danh sách Layout. Giữ tất cả nút v2.1.0, không sửa lõi CAD/PDF. Khung ngoài của PaletteSet do AutoCAD quản lý. Chưa xem được UI chạy thực tế, chưa đối chiếu DPI và kích thước dock trên các đời CAD.

## Build source
`installer/` chứa Go source và payload C# trùng byte với `src/`. Build EXE bằng Go 1.23: `GOOS=windows GOARCH=amd64 CGO_ENABLED=0 go build -trimpath -o HNL_Layout_Manager_Setup_2_2_0_TEST.exe .` (chạy trong thư mục installer, biến môi trường cú pháp bash).
`BUILD_CAD_2023.cmd`, `scripts/Build-Installed.ps1`, `scripts/Build-NuGet.ps1` và workflow cũ vẫn có trong source. Xem `README_v2_1_0_BASELINE.md` về kiến trúc lõi và hạn chế trước đây. Các script cũ chỉ được cập nhật version, không phải cài đặt FULL tự động.

## Nghiệm thu tiếp theo
Build DLL đúng SDK 2023; mở LTO, thử 32 Layout, chuyển DWG, đóng/mở palette, cân bằng/nhanh/ít RAM và restore, đo trước/sau, xuất PDF gộp/tách, đối chiếu trang/khổ giấy/tỷ lệ/CTB với Publish gốc; thử tên tiếng Việt, Cancel, undo, không ghi đè. Sau đó build/kiểm thử 15 đời (17 target runtime) và đóng gói bộ cài FULL có DLL sẵn. Không đánh dấu Golden trước khi đủ bằng chứng.

## Packaging update 2.2.1 DEV
The plugin source and UI are unchanged from 2.2.0. `BUILD_OFFLINE_2023.cmd` is for a Windows **build machine**, not the end-user PC. Requires .NET SDK 10, Python and Go and network access to NuGet. Use a clean extracted folder. After actual DLL builds, `python scripts/Pack-Offline.py --artifacts out --out release` generates a precompiled partial TEST installer. `--full` enforces 17 targets (2013–2027 plus two runtime variants). Do not ship the empty offline smoke executable; no DLL/installer release is included in this source archive. Installer Windows and CAD runtime remain pending. Existing bootstrap path remains as a development alternative; do not load legacy Lisp LTO together with .NET LTO.

## 2.2.2 DEV — CAD 2023 first
Start with `BUILD_OFFLINE_2023.cmd` on a Windows development machine with .NET SDK 10, Python, Go; requires access to NuGet. User's eventual offline installer does not need SDK. For GitHub: private repository `lengochieu1211-sudo/hnl-layout-manager-pro` proposed. `PUBLISH_PRIVATE_GITHUB.cmd` is an optional helper for Git + authenticated GitHub CLI; run only from a fresh extracted source directory, and only if the repo does not already exist. On dev push, the 2023 workflow will build and upload TEST artifacts if all steps pass; expanded matrix workflow remains manual. No GitHub CI has executed yet. Do not install an empty-payload exe; use only a real artifact with compiled DLL and verified build stamp. Read CHECKPOINT.md and AUDIT.md.

## v2.2.3 DEV — HCF branding
The EXE icon uses the original HCF logo, from GitHub `lengochieu1211-sudo/hnl-cad-ai` at commit `be3e4c86f0bfbe3485a6dda4873aa3e98d0ad8bd`, file `incubator/hnl-vxt-pro/installer/assets/HNL-VXT-EXE-Logo.png`, blob `e1ac66d7f1c5b3721605713d3663f9fdab6aeaa5`. The ICO has 16, 24, 32, 48, 64, 128, 256px frames (256 upscaled). Pack-Offline generates resource COFF and reads back exact RT_ICON/RT_GROUP_ICON bytes before accepting any installer. Plugin version remains 2.2.0 to preserve compiled source compatibility. The bootstrap build remains SDK-dependent; no compiled CAD DLL or FULL installer is claimed. The icon refers to the EXE file, not a new installer UI or CAD ribbon.

## CI handoff (same product version 2.2.3)
If the owner creates the empty private repository on GitHub first, do not add README, license, or .gitignore. The publication helper now accepts that exact private repository only if both branch and tag lists are empty; it also retains the create-new-repository path. Run `PUBLISH_PRIVATE_GITHUB.cmd` from a fresh extraction with Git and authenticated GitHub CLI. No force push. If any existing branch/tag is present, stop and inspect. Actual CI, compiled DLL, and full installer remain pending.

## HCF Appearance TEST (2026-12-25)

The native WinForms palette retains all 27 Layout/optimization/PDF actions and their
original CAD command/queue logic. The palette uses HCF-style blue controls, a
right-hand vertical Hồ sơ/Tăng tốc/Xuất PDF rail, collapsible tool group, a scrollable
sheet grid, and a lower gear for local appearance settings. Five color materials
are available (Cổ điển, Liquid Glass, Liquid Glass Premium, Titanium Graphite,
Frosted Light), with font size 90–120% and compact/comfortable spacing. These are
lightweight WinForms surfaces, **not** native DWM backdrop or blur. Preferences
are stored under the current Windows user's Layout-only appearance key and do
not alter DWG, CAD system variables, filter, selection, or sheet order.

UI smoke links the same presentation class and tests it in a real Windows
WinForms fixture host, separate from AutoCAD. The installed AutoCAD palette,
publish command and PDF acceptance remain runtime-pending.

## Deep audit candidate (2026-12-25)
The offline 2015–2027 PARTIAL TEST build has 15 targets; 2013/2014 remain pending. New v2 job XML stores DWG fingerprint + Layout handle, legacy requires explicit confirmation. Refresh retains missing rows, checks new ones only on deliberate selection. PDF verification is conservative: classic xref/EOF and actual page-tree count, log presence, source hash checks. Xref streams, hybrid, incremental and encrypted PDFs remain unverified and the job is kept for manual inspection. Content rendering/scale/log semantics still need AutoCAD runtime acceptance. Profile/display restore is session-only; native mid-job cancel remains pending. No main/production changes.

## Isolated Legacy ports TEST (2026-12-25)
Six groups, 38 buttons, with eleven native command routes: RNL, TKL, CLM, SAP, PSL, APT, TAOKHUNG, CVP1, CVP2, MS2PS, DMBV. Click buttons; CAD geometry selection remains interactive. TKL supports rectangular model frames and an existing one-viewport layout template. CLM imports Model only as block (not Layout import); MS2PS supports plain 2D basic geometry and rectangular top-view, nonrotated viewport only. TCD/APSSM and complete parity with source LISP are pending. CAD runtime NOT tested. This branch is isolated TEST, no MAIN/PROD.

## Isolated deeper audit successor
Legacy palette dispatch uses a one-shot ticket bound to document object/path/command; stale, duplicate or direct internal requests are rejected. Native action completion clears busy and refreshes active DWG only without rebinding renamed missing selections. Viewport scale batch preserves on/off and lock state; missing selected layouts fail preflight; thick frame polyline rejected. Runtime AutoCAD undo/cancel still requires acceptance.

## Supplemental isolated TEST
41 buttons, 14 legacy routes using one-shot drawing tickets. Added CLMCHECK read-only external DWG layout/symbol collision report (does NOT import layouts), TCDCHECK read-only rectangular/top-view detail geometry preflight (does NOT create or change geometry), DMBVCSV UTF-8 BOM CSV with spreadsheet formula-escape and create-only output. No full CLM/TCD/APSSM/DST/Excel edit parity. Native CAD runtime pending; no hidden/split Layout concept in this candidate.
