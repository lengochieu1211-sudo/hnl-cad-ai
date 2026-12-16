# R88 — acceptance matrix (planning only; no product execution during HOLD)
Status terms: source PASS is not native build or runtime PASS. Tests below are future acceptance criteria only after appropriate reviewed authorization and safe candidate selection. Do not run R58 or any unapproved candidate. No antivirus exceptions, no secrets or real project drawings in evidence. Use synthetic DWGs on protected Windows.

| Area | Current evidence | Required acceptance |
|---|---|---|
| Security incident | R69–R71 historical static evidence; identity and verdict unresolved | Correlate exact reported artifact, independent vendor assessment, remediation review if needed; documented release authority |
| Build / installation | held; prior historical runs only | Exact candidate native SDK builds, installer provenance and hash, install/repair/uninstall on protected Windows, no unwanted startup or client config changes |
| AutoCAD 2023 / 2024 | SDK configuration, not current build or host validation | Separate host tests per version: start HNLCADAI, clean install, unload/restart, preview/apply/undo with synthetic DWG |
| AutoCAD 2013–2022 / 2025–2027 | no certified coverage | Explicit supported SDK/runtime/architecture matrix and per-version tests; do not infer from 2023/2024 |
| Chat / AI | bounded history and synthetic adapters | Vietnamese follow-up, no repeated questions where sufficient data, cancel, provider/model change, drawing switch and same-document edits; measure latency and payload sizes with consent |
| Voice | isolated UI and adapter checks | Microphone accuracy, partial transcript, stop/cancel, playback, no cross-document response; record timings without personal audio |
| API credential | isolated vault/interaction | Review native integration first, masked UI, explicit save/load/forget, provider isolation and no plaintext logs/backups |
| Drawing creation | source contracts | Preview exact geometry, units, layers, dimensions, confirmation, undo and error recovery; no autosave |
| Read-only query | bounded mocked query | Known counts/area/length, coverage warnings, selection consent, no mutation, no external Xref reads |
| R84 Modify | isolated contract | Implement reviewed native adapter first; exact object identity, document lock, stale revision, transaction rollback |
| R85 Text / MText / ATT / Table | isolated plain-text contract | Implement adapter first; compare actual styles, content and ownership, preserve fields/formulas or deny; no rich/field editing claim |
| R86 Layout / Sheet Set / Xref | read-only inventory + isolated rename | Implement dependency discovery and reviewed native adapter first; no DST/Xref edits unless specifically supported and tested |
| UI | source/isolated helpers | DPI scaling, dark contrast, keyboard focus, preview panel, no clipping, cancellation responsiveness |

Evidence for each test: exact commit, candidate SHA256, AutoCAD/Windows version, endpoint protection enabled (no exclusions), synthetic fixture identity, expected/observed result, PASS/FAIL/BLOCKED, sanitized logs/screenshots. A PASS requires actual evidence. No credential values, personal file paths or customer DWGs. Record failure and retain history. Release decision requires all documented SECURITY_RELEASE_HOLD.json conditions, independent review and actual host acceptance; do not modify marker automatically.
