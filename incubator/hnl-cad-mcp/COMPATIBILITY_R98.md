# R98 compatibility matrix — source/configuration evidence only
| Target | Current configuration | Host acceptance |
|---|---|---|
| AutoCAD 2013–2022 | Base AutoLISP manifest R19.0 minimum, Windows x64; no matching native SDK builds in current matrix | Not tested / not certified |
| AutoCAD 2023 | Native SDK 24.2.0, net48 x64, SeriesMin=SeriesMax=R24.2, lazy command invocation | Not tested at candidate HEAD |
| AutoCAD 2024 | Native SDK 24.3.0, net48 x64, SeriesMin=SeriesMax=R24.3, lazy command invocation | Not tested at candidate HEAD |
| AutoCAD 2025–2027 | No verified native build targets; base manifest is not proof of support | Not tested / not certified |
R98 adds a synthetic staging assertion for the exact two native ranges and base AutoLISP entry. No version expansion, runtime or package publication. Review vendor SDK/host framework and migration requirements before adding targets. Keep native binaries separate by validated version, and test actual installed hosts. Hold unchanged.
