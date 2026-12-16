# HNL Layout Manager Pro — v2.2.3 DEV branding audit

## Root cause / impact
Prior v2.2.0 bootstrap EXE has empty PE resource directory. No embedded Windows icon. v2.2.2 source likewise had no icon resource. Patch only installer branding and package validation; no changes to CAD/PDF/PaletteSet source or embedded C# payload (directory diff: identical).

## Patch
- Original HCF asset from repo `lengochieu1211-sudo/hnl-cad-ai`, exact source commit `be3e4c86f0bfbe3485a6dda4873aa3e98d0ad8bd`, path `incubator/hnl-vxt-pro/installer/assets/HNL-VXT-EXE-Logo.png`. Git blob verified `e1ac66d7f1c5b3721605713d3663f9fdab6aeaa5`.
- `installer/assets`: PNG and resized ICO (7 frames, 16–256 px, no logo redesign; 256 upscaled).
- `scripts/Installer-Icon.py`: deterministic AMD64 resource object generator and PE resource verification. Source asset hashes pinned. `installer/hnl_icon_windows_amd64.syso`: checked-in generated object.
- `scripts/Pack-Offline.py`: regenerates resource before build, rejects EXE with missing/mismatched icon before publishing. Both CAD 2023 and matrix pipelines exercise the gate. Installer package label 2.2.3; plugin/payload version remains 2.2.0. Updated log banner, static tests and CI test invocations. No changes to install behavior.

## Actual tests
- Python static/model regression: 74/74 PASS.
- Pack tests 10/10 PASS, CI static checks 10/10 PASS, icon unit tests 6/6 PASS.
- Go tests bootstrap + offline tag and Go vet both configurations: PASS on Linux host.
- Cross-build Windows amd64 BOOTSTRAP TEST: PASS.
- Readback PE resource bytes: RT_ICON 7 frames and RT_GROUP_ICON exact match PASS. No Windows Explorer/UI runtime verification.
- SHA256 bootstrap EXE: `6a5af2a65b704d562f77afa9642c70d730f63bf26ebed54f8168e9a6e64dbcf8`.
- DLL build / GitHub CI / FULL packaging / AutoCAD runtime: NOT RUN; previous SDK/repo blocker remains. No changes to external repositories. Not Golden.

## Remaining risk
Original PNG is 128px; 256px frame is upscaled. Branding matches HCF asset, not necessarily the separate HNL AI CAD icon variant. EXE resource is verified, but Windows display, installer UI and palette/ribbon icon have not been validated. Bootstrap EXE still requires SDK and installed CAD; unsigned TEST, not FULL. Full packaging must pass DLL gate before distribution.
