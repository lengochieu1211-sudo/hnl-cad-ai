# Universal compatibility — 2013–2027
R105 restores the long-term 15-version goal while retaining the first implementation wave 2021–2027, with 2023 as priority. Full AutoCAD Windows x64 only. No LT, Mac, vertical toolset or 32-bit claim. These are planned targets, not certified compatible versions.

## Host matrix
| Year | Series | Autodesk original managed framework | Wave |
|---|---|---|---|
| 2013 | R19.0 | 4.0 | Legacy |
| 2014 | R19.1 | 4.0 | Legacy |
| 2015 | R20.0 | 4.5 | Legacy |
| 2016 | R20.1 | 4.5 | Legacy |
| 2017 | R21.0 | 4.6 | Legacy |
| 2018 | R22.0 | 4.6 | Legacy |
| 2019 | R23.0 | 4.7 | Legacy |
| 2020 | R23.1 | 4.7 | Legacy |
| 2021 | R24.0 | 4.8 | First |
| 2022 | R24.1 | 4.8 | First |
| 2023 | R24.2 | 4.8 | First |
| 2024 | R24.3 | 4.8 | First |
| 2025 | R25.0 | 8 / 10 (1.4+) | First |
| 2026 | R25.1 | 8 / 10 (1.2+) | First |
| 2027 | R26.0 | 10 | First |

These are host framework families, not automatic HNL target-framework or SDK package selections. Actual native project remains net48 for 2023/2024. 2025/2026 require installed update and runtime verification; old .NET 8 hosts have ended supported runtime lifecycle. Legacy versions may need a reduced feature set and supported OS assessment. Do not install old runtimes, lower security settings or silently load a mismatched plugin. Preserve one eventual installer architecture with separate verified native DLLs and common AI core; assess API availability, JSON/speech/UI dependencies and actual host testing. Current manifest/staging unchanged. No native build or EXE while hold remains.

Test-only Go planning matrix covers 15 exact series and explicit known update tuples; not linked into engine, not a registry probe or installer selector. Unverified update branches are rejected in the planning model. No runtime evidence. Prior COMPATIBILITY_2021_2027.md is historical first-wave detail.

References: Autodesk managed compatibility 2027 https://help.autodesk.com/cloudhelp/2027/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm ; updated 2026 table https://help.autodesk.com/cloudhelp/2026/ENU/AutoCAD-Customization/files/GUID-A6C680F2-DE2E-418A-A182-E4884073338A.htm ; 2025.1.4 https://help.autodesk.com/cloudhelp/2025/ENU/AutoCAD-ReleaseNotes/files/autocad_2025_updates/AUTOCAD_2025_1_4_FIXED_ISSUES.html ; 2026 updates https://help.autodesk.com/cloudhelp/2026/ENU/AutoCAD-ReleaseNotes/files/AUTOCAD_2026_UPDATES.html .
