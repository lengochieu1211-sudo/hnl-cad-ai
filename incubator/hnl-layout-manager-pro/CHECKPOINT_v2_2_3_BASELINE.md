# v2.2.3 DEV — HNL Layout Manager Pro
Base: v2.2.2 DEV source ZIP. No Git repo/exact project HEAD established; HCF artwork exact HEAD is recorded in AUDIT.md. CAD and PDF source unchanged. Target 2013–2027 remains pending runtime.

New: HCF icon embedded in Windows x64 bootstrap EXE, PE icon bytes verified (7 frames). Offline package build now blocks if logo does not match. Local tests pass; no FULL EXE until real DLL build. Plugin version stays 2.2.0.

Next: create separate private `hnl-layout-manager-pro`, publish DEV source, run CAD 2023 CI, verify DLL, generate FULL/partial installer as appropriate, test Windows Explorer icon + CAD LTO runtime. Keep HCF/HCE/AI CAD repos untouched. Status WIP.
