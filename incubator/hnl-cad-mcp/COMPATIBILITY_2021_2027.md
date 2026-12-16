# HNL AI CAD — AutoCAD 2021–2027 compatibility target (2026-12-16)
User narrowed the development goal to AutoCAD 2021–2027. Priority AutoCAD 2023. Scope full AutoCAD Windows x64; no claim for LT, Mac, vertical toolsets or other CAD products. AutoCAD 2013–2020 out of the new native development target. Existing legacy source and historical records retained; do not remove or change installed software.

## Autodesk host framework matrix
| Host | Series | Managed runtime | HNL planned route | Evidence today |
|---|---|---|---|---|
| 2021 | R24.0 | .NET Framework 4.8 | net48 / SDK 24.0 target | Not built or tested |
| 2022 | R24.1 | .NET Framework 4.8 | net48 / SDK 24.1 target | Not built or tested |
| 2023 | R24.2 | .NET Framework 4.8 | existing net48 / 24.2.0 | Configured; exact native build and runtime pending |
| 2024 | R24.3 | .NET Framework 4.8 | existing net48 / 24.3.0 | Configured; exact native build and runtime pending |
| 2025 through 2025.1.3 | R25.0 | .NET 8 | legacy host compatibility assessment; recommend supported update | Not built or tested |
| 2025.1.4 and later | R25.0 | .NET 10 | net10.0-windows candidate, 25.0 SDK matched to host update | Not built or tested |
| 2026 through 2026.1.1 | R25.1 | .NET 8 | legacy host compatibility assessment; recommend supported update | Not built or tested |
| 2026.1.2 and later | R25.1 | .NET 10 | net10.0-windows candidate, 25.1 SDK matched to host update | Not built or tested |
| 2027 | R26.0 | .NET 10 | separate SDK 26.0 candidate | Not built or tested |

Autodesk confirms the 2025/2026 runtime transition in their updated per-release documentation. The 2027 SDK is a binary compatibility break; do not assume one .NET 10 DLL works across all three releases. .NET 8 reached end of support on 2026-11-10; do not install unsupported runtime for a user, silently downgrade, or claim supported security for unpatched hosts. Build target and exact dependency versions must be verified independently.

## Native migration plan
1. Preserve current 2023/2024 source and exact manifest guards. Audit all SDK API usage against 2021/2022, build separate candidates or use a shared oldest-SDK binary only if actual compatibility is established. No regression of 2023.
2. Separate host-independent logic (AI request/validation, chat state, read-only data contracts, UI-independent logic) from Autodesk-dependent Palette and DB adapters. Existing Go engine can remain a shared component subject to release approval.
3. Existing native project targets net48 with System.Web.Extensions (JavaScriptSerializer), System.Speech, System.Security, WinForms/WPF. Investigate compatible JSON serialization and speech/credential dependencies on modern .NET; preserve wire schemas, bounds, error handling, secret redaction and local-only consent. Do not blindly replace serializer or enable credential prototype.
4. Plan exact SDK/runtime build targets and manifest staging per supported host. Year alone insufficient for R25.0/R25.1. Detect installed full product, architecture, release, update and runtime before any future install; unknown or unverified combinations fail closed. Do not assume COM ActiveDocument belongs to requested host when multiple versions run.
5. One eventual installer, shared AI engine, separate validated native plugins as necessary. Test registry discovery, multiple versions, install/repair/uninstall, correct manifest selection, lazy loading, no wrong-version DLL and no forced security changes. A single installer does not mean a single DLL. Current base manifest R19.0 and actual 2023/2024 staging are historical unchanged configuration; not proof of other host support.
6. After separately reviewed security release approval, exact native compilation and actual protected host acceptance for each supported release/update combination: HNLCADAI, HNLCADTEST, HNLCADAUDIT, MCP read inventory, drawing preview/confirm, undo, drawing switch, text/table/layer handling within implemented scope, UI scaling, local voice, API settings, multi-host coexistence, clean uninstall. Record exact CAD update/runtime, logs, hashes and pass/fail; unsupported functions remain explicitly unavailable.

## Official references (retrieved 2026-12-16)
- 2025 managed compatibility: https://help.autodesk.com/cloudhelp/2025/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm
- 2026 managed compatibility: https://help.autodesk.com/cloudhelp/2026/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm
- 2027 managed compatibility (earlier table does not reflect later 2025/2026 updates): https://help.autodesk.com/cloudhelp/2027/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm
- 2027 migration: https://help.autodesk.com/view/OARX/2027/ENU/?guid=OARX-ManagedRefGuide-_NET_Migration_Guide
- 2025.1.4 release notes: https://help.autodesk.com/cloudhelp/2025/ENU/AutoCAD-ReleaseNotes/files/autocad_2025_updates/AUTOCAD_2025_1_4_FIXED_ISSUES.html
- 2026 updates: https://help.autodesk.com/cloudhelp/2026/ENU/AutoCAD-ReleaseNotes/files/AUTOCAD_2026_UPDATES.html

## Status
R104.1 documentation-only target decision. No build, staging, installer, package manifest, runtime, hold or product code change. Actual compatibility remains unverified. SECURITY_RELEASE_HOLD retained; no new EXE, no live product execution, no vendor contact or endpoint exceptions, no MAIN merge, no HCF/HCE changes. R98 compatibility document is historical.
