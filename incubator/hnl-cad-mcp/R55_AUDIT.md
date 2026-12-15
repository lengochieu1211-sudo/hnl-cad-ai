# R55 — scoped Master Roadmap Part 3 gap analysis
R54 verified. Roadmap sections 3–5, 11, 16: existing 5 tools; native Palette supports planning, selection read and layer measurement; MCP query only exact metadata and text substring; different native/COM measurement capabilities. R55 extends existing query with a bounded typed AND/OR group, string eq/ne/contains/prefix/suffix, number eq/ne/gt/gte/lt/lte/inclusive between, boolean eq/ne. Direct Model only. Unknown properties do not match by negation; unresolved count, incomplete flag. Numeric raw drawing units; optional INSUNITS guard. ACI/lineweight are entity properties, not effective color/style; rotation radians. No raw text output. Bridge source ~12 KB before patch, UTF16+base64 exceeds or approaches Windows process limit; gzip only trusted embedded script, fixed loader, JSON input separate, max argument 28000. Tests roundtrip and actual installed MCP no-host probe, synthetic property evaluation; actual CAD COM not proven.

Gap matrix (capability, Palette/MCP, offline local, permission, evidence):
- Q01 search: Palette selection/summary partial; MCP typed direct Model query partial; read, no real spatial relation or nested layout. Regression synthetic only.
- Q02–Q07 edit, numbering, geometry conversion, block, Field: Palette has limited new geometry/library/preview; MCP create only; no generalized existing-object transaction/revision/undo. Not implemented in R55.
- Q08 quantity: Palette and MCP layer totals partial; read-only offline; no Boolean net area, BOQ or cross-layer data extraction. Q08.01 remains partial, R55 can filter area but not aggregate filtered rows.
- Q09–Q12 Layout/Sheet Set/settings/Xref/files: no generalized query/edit, beyond current scope.
- Q13 audit: Palette drawing summary and approximate annotations partial; no verified zoom/audit fix engine.
- Q14 agent: Palette conversational plan and limited context; no task graph, cross-provider verified state or revision snapshot.
- Q15 security/performance: schema/timeout/mutex/write gate and bounded scans partial; no idempotency, million-object benchmark or recovery. R55 addresses command-length risk only. No 150-case completion claim.
- Future: common native service, exact revision and object set, typed selection, property edit transaction, Field/Boolean/layout/visual verification. Part 1/2 full matrices not independently re-audited here. All new behavior requires actual AutoCAD 2023/2024 acceptance; no Golden. No changes to Voice-R52 pack or R54 install behavior, MAIN, HCE/HCF, private CAD.

Local audit of initial exact source identified unused import in query_predicates.go. Removed it; local equivalent patch Go 246/246 PASS, Windows amd64 cross-build PASS. Reverify exact committed source and CI.
