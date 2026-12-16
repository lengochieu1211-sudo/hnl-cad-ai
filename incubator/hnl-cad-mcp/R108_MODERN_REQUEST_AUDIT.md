# R108 — modern request and SDK compatibility experiment
Parent 8212d756b60131c291d1a05d49e2077f912ff37e, verified R107 CI 49766223914 SUCCESS.

## SDK metadata reviewed 2026-12-16
| Release | Reference package examined | Package target | Host framework |
|---|---|---|---|
| 2025 | AutoCAD.NET 25.0.1 | net8.0 | .NET 8 before 2025.1.4; .NET 10 transition at 2025.1.4 |
| 2026 | AutoCAD.NET 25.1.0 | net8.0 | .NET 8 before 2026.1.2; .NET 10 transition at 2026.1.2 |
| 2027 | AutoCAD.NET 26.0.0 | net10.0 | .NET 10; binary compatibility break, recompile separately |

Metadata only: these are examined package versions, not necessarily latest, approved package pins or evidence of matching updated host assemblies. No restore or native compilation. NuGet computed compatibility does not establish AutoCAD API compatibility. Autodesk 2027 migration notes require Windows Desktop framework reference and separate recompile; do not load a 2025/2026 DLL in 2027. Retain exact update/runtime acceptance. .NET 8 end-of-support remains a boundary, no installation of unsupported runtime.

References:
- https://www.nuget.org/packages/AutoCAD.NET/25.0.1
- https://www.nuget.org/packages/AutoCAD.NET/25.1.0
- https://www.nuget.org/packages/AutoCAD.NET/26.0.0
- https://help.autodesk.com/view/OARX/2027/ENU/?guid=OARX-ManagedRefGuide-_NET_Migration_Guide
- https://help.autodesk.com/view/ACD/2025/ENU/index.html?guid=AUTOCAD_2025_UPDATES
- https://help.autodesk.com/cloudhelp/2026/ENU/AutoCAD-ReleaseNotes/files/AUTOCAD_2026_UPDATES.html

## R108 isolated request side
Existing Palette serializes request via JavaScriptSerializer while Go enforces 65536 bytes without attachment and 1500000 with attachment. Existing selection confirmation compares serialized list strings; library definitions key by ID and serialized paths. Add a test-only System.Text.Json candidate with strict Unicode, primitive/container whitelist, finite numbers, bounded recursion/nodes/characters, actual UTF8 output byte caps. Same-session snapshots retain array/order and detect changed coordinates/handles; library key length-prefix plus serialized paths. No cross-runtime cache or approval migration. These are conservative candidate behaviors; default encoder may expand Unicode/base64 and reject earlier than legacy, numeric formatting may differ. No claim of legacy byte parity. Fixture checks 21 assertions (verify actual logs), and emits only a fixed synthetic Demo request to a temporary file for a Go in-process interoperability test. Does not execute an installed product, send network requests, use actual CAD data or keys. Temporary test fixture cleaned. No integration into Palette/installer, no new product DLL or EXE. CI uses runner pwsh runtime only, not both actual .NET 8/10 hosts. Actual runtime and SDK acceptance pending.

R109 legacy SDK/API audit, R110 update-aware detection remain. Preserve existing security hold, MAIN/HCE/HCF, no further vendor contact. Exact source CI pending.
