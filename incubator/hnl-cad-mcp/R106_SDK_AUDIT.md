# R106 DEV — net48 SDK configuration and compatibility boundary
Parent 213b0763be75b52b60c54f165de2953cb0b44c3f; R105 exact source CI 49762370960 SUCCESS.

## Verified external metadata (2026-12-16)
Autodesk's managed compatibility table lists .NET Framework 4.8 for AutoCAD 2021–2024; the 2021 SDK is within the published supported SDK set of all four releases, but application API use and runtime still need actual testing. NuGet gallery exact packages:
- 2021 / R24.0: AutoCAD.NET 24.0.0 — https://www.nuget.org/packages/AutoCAD.NET/24.0.0
- 2022 / R24.1: AutoCAD.NET 24.1.51000 — https://www.nuget.org/packages/AutoCAD.NET/24.1.51000
- 2023 / R24.2: AutoCAD.NET 24.2.0 — https://www.nuget.org/packages/AutoCAD.NET/24.2.0
- 2024 / R24.3: AutoCAD.NET 24.3.0 — https://www.nuget.org/packages/AutoCAD.NET/24.3.0
These package listings describe net47 references compatible with net48, not actual host runtime or verified package bytes. No SDK download/restore/compile performed. Source: https://help.autodesk.com/cloudhelp/2025/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm .

## Source audit and patch
The SDK project had an unconstrained AcadApiVersion property and a bare NuGet minimum version, potentially resolving a later package rather than the intended exact version. R106 makes the direct AutoCAD.NET package reference exact ([version]), retains ExcludeAssets=runtime, and adds explicit candidate-list and net48/x64 validation in MSBuild configuration. Default remains 24.2.0. The first-wave 2021/2022 candidates are specified but not enabled in the native CI build matrix, staged manifest or installer. No changes to active or nested build workflows, staging, manifest, security hold, actual native C# sources or live loader. Two new Go static XML/source contract tests only; actual MSBuild behavior, dependency lock, reference API completeness and host compatibility not demonstrated.

## Remaining migration findings
- Palette.cs uses System.Web.Script.Serialization.JavaScriptSerializer (four call sites), Control.DeviceDpi, and System.Speech. Modern framework migration needs a deliberate JSON wire contract and UI/speech review, not a simple TFM change. LocalCredentialVault uses ProtectedData; no prototype integration or change to live credentials.
- The historical local compiler route in palette_install_windows.go writes only Palette.cs and references framework csc; the SDK project compiles five source files. Local path discovery checks file presence, not exact host binary/version identity. Its generated manifest in palette_install.go omits HNLCADAUDIT. This route is not the professional Inno configuration-only flow; do not use it for compatibility evidence. Audit and reconcile before any future approved runtime work.
- R105 test-only Universal matrix retained; legacy targets need API/OS/runtime review. The immediate next work is modern JSON/dependency contract assessment. All existing hold conditions retained; no EXE, no actual native compilation, no vendor contact, no MAIN/HCE/HCF changes. Exact source CI pending.
