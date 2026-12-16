# HNL Layout Manager Pro — v2.2.1 DEV (packaging) — 16/12/2026

## Baseline / root cause / impact
- Source local v2.2.0 TEST ZIP SHA256 `10ac342420d8e460efdf2d3fb7d7d7cb9038953d4a7afe29486eb5719fbd8e9c`; baseline SHA256SUMS verified. No Git HEAD for this source.
- v2.2.0 installer compiles on end-user machine and depends on SDK. This is not a FULL installer. Current environment still lacks dotnet and Autodesk references; curl to NuGet and dot.net failed DNS resolution. GitHub connector has no repository creation action; previous searches found no dedicated Layout repo. No changes to shared HNL CAD AI repo or production branches.
- Smallest safe change: package previously compiled target-specific DLLs, with no end-user build or network dependency. CAD plugin remains v2.2.0 byte-identical; packaging revision 2.2.1 only. No UI / geometry / PDF changes. No claim about improvements to CAD speed or PDF correctness.

## Patch
- `installer/compiled.go`, `mode_offline.go`, `mode_bootstrap.go`: target/runtime selection, digest and managed AMD64 PE header validation, offline compile tag.
- `installer/setup_windows.go`: precompiled path bypasses SDK detection and build; validates index and payload before install, refuses missing DLLs, existing bundle behavior unchanged. Bootstrap path retained.
- `scripts/Pack-Offline.py`: source-stamp, build status, unique matrix target, hash, PE header and unexpected DLL gate. FULL requires all 17 variants. Partial explicitly labelled. Source-only payload removed from offline installer.
- `scripts/Get-SourceStamp.ps1`, `Build.ps1`, `Build-NuGet.ps1`: deterministic stamp of four plugin source files in build metadata. Not a digital signature or proof of compiler provenance.
- `.github/workflows/build.yml`: packaging after successful matrix build, Go/Python tests, partial artifact. 2013/14 local SDK builds remain necessary for full matrix.
- `BUILD_OFFLINE_2023.cmd`: developer-machine build path using NuGet and package tool. Requires SDK 10, Python, Go on build machine only. No Autodesk SDK distribution.

## Evidence
- 74/74 existing static and Python-model checks PASS; not actual C# runtime.
- 10/10 Python packager rejection/matrix tests PASS.
- Go 5 top-level tests PASS (11 nested cases; plus three pre-existing top-level tests). Native and Windows Go vet both tags PASS.
- Windows AMD64 Go cross-build both tags PASS. Offline empty-payload smoke binary is internal only, never released. No actual plugin DLL available. Packager with empty artifacts refuses release as designed.
- CAD source (Cad.cs, Core.cs, Panel.cs, HnlLayout.csproj), compatibility matrix and legacy Lisp unchanged. No modifications to other HNL projects.
- C# build, exact CI run, successful DLL packaging, installer Windows runtime, CAD runtime and PDF output NOT VERIFIED. No Golden baseline to compare output with.
- Remaining risks: unsigned installer, existing bundle may need manual removal, standard CAD install path only, source/hash validation is not Authenticode, .NET 2013–2027 real API compatibility untested; visual installer polish and DST pending. No security setting changes.

Status: **WIP / packaging code cross-build PASS / actual DLL build BLOCKED / no FULL installer / Runtime NOT TESTED**.
