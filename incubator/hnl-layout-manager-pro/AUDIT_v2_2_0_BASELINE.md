# Audit v2.2.0 TEST – 16/12/2026

## Baseline và phạm vi
Source chuẩn là ZIP v2.1.0 DEV (không có exact Git HEAD). SHA256 thực đo của ZIP: `55b07264d601d60c98d538aaaf5033b646aad12f60bf90898fad334e60588f83`. Manifest SHA256SUMS v2.1.0: toàn bộ 20 mục xác minh OK. Không sử dụng lại SHA256 ghi trong checkpoint cũ vì khác ZIP hiện tại. Không sửa repo HNL CAD AI/HCF/HCE/TKL.

Root cause của tình trạng chưa có bộ cài: v2.1.0 chỉ có script build và bundle thủ công, môi trường này thiếu dotnet và Autodesk DLL; NuGet DNS không phân giải được. UI v2.1.0 dồn nhiều nút xuống cùng khu vực. Patch nhỏ: nhóm 3 tab, style tối vàng, nút bo góc; thêm installer Go dùng SDK tại máy người dùng, build trước khi cài. Không thay thuật toán Layout, CAD, DSD, PDF.

## Changed files
- `src/Panel.cs`: layout, style, grouped actions; `PanelView` constructor / `AddGroup` / `Btn` / `RoundButton`.
- `src/HnlLayout.csproj`, `scripts/Build.ps1`: version 2.2.0.
- `installer/`: Go source, tests, embedded payload matching source; local SDK check, CAD series and runtime check, separate year bundle, no overwrite, log, confirmation, process check.
- README, audit, checkpoint, static and Go results. Legacy Lisp, Cad.cs, Core.cs, compatibility.csv: byte-identical.

## Evidence
- Baseline static + independent Python model: 74/74 PASS after UI change. Not C# execution.
- Go tests: 3/3 PASS (matrix + XML per year, runtime selection, reject malformed matrix). Go vet native + Windows target PASS.
- Windows x64 EXE cross-compile PASS. PE file verified; no installer process executed on Windows.
- Byte parity Cad.cs/Core.cs/legacy/matrix PASS; embedded payload parity PASS; all action labels remain PASS. Not a CAD runtime regression.
- C# build: BLOCKED (missing dotnet/Autodesk SDK; NuGet DNS failed). CI not run, no new repo/branch. No actual PDF output, Windows installation, speed comparison, DPI/visual or runtime verification.
- No automatic security weakening, no Autodesk binaries packaged, no source modification to other HNL tools.

## Remaining risk / gate
Unsigned EXE and future DLL; possible SmartScreen/security review. Installer requires SDK 10 + CAD installed in default path, possible restore network. AutoCAD 2013–2027 support is a target, not certification; native shell and autoloader behavior untested. DLL build failure blocks install. CAD/PDF Golden not established. Native PaletteSet host frame cannot be styled like custom WPF window. Real SSM DST, bulk Page Setup and full offline installer still pending.

Status: **WIP / EXE bootstrap BUILD PASS / CAD DLL BLOCKED / Runtime NOT TESTED**.

EXE SHA256: `93ad204fe12e4d631085729b5fe353fe5f3c6449d4fdb92fe7a8e7a553366b5e`
