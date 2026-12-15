# R35 — architecture / acceptance matrix (15/12/2026)
Baseline d8dea164d10121428c9c68d19ae1debec9834e88 (R34, 221 Go tests, 4/4 CI, no host Golden). User requirements: 20 use cases, 30 T01–T30 tests, 100-point evidence rubric. This is a first source audit of the MCP incubator, not an exhaustive security certification or runtime acceptance. No score assigned without host evidence.

## Architecture and gaps
- main.go MCP stdio: three tools cad_info/cad_layers/cad_draw; schema checks, 100 primitive cap. bridge_windows.go serializes COM calls with named mutex and 90s timeout; bridge.ps1 validates saved DWG authorization/30min and identity, compensating deletes and undo mark, but timeout/host interruption can leave partial work. COM mutex does not coordinate native Palette. P0 unified host execution, document identity and revision/operation receipts; never replay a timeout blindly.
- ai.go/palette.go: provider adapters, deadlines, fixed endpoints, JSON validation, redaction; model output not arbitrary code. Context bounded 5 turns, no durable design graph; attachment limited image/text, no PDF vector parser. No measured provider token/cost dashboard. P1 typed intent registry, explicit capability negotiation, compact scene summaries and tool result feedback. P2 PDF/vision calibrated inputs.
- native_geometry.go/drafting_recipe.go/polygon_grid.go/staggered_boards.go: deterministic 2D geometry, bounded 100 input/512 expanded for ceiling/15000 vertices. No general batch task graph, actual panel polygons, framing, hanger/MEP, 3D, arbitrary edit. P1 chunked preview/apply with receipts and cancellation checkpoints; do not simply raise limits.
- cad_plan.go/house_proposal.go/two_floor_proposal.go/office_proposal.go: bounded presets, not general design. R29 office_stage + Palette DWG Xrecord A01/C01 only, identity not geometry fingerprints, manual next command. P1 shared design model and revision-aware staged tasks, P2 general architecture and specialty modules.
- Palette.cs: document/layer/unit guard, modal apply/transaction and readback, optional layout separate from Model commit; UI cancellation for planning, no confirmed cancellation/rollback of large native apply. R34 pinned input/settings; actual dock/DPI/IME pending. P0 host acceptance; P1 controlled edit preview with stale checks and explicit Undo.
- DrawingAudit.cs: direct block count plus inventory audit; existing selection only bounds/40 for cloud. R35 local entity/type/layer stats, closed area and finite length selected, explicit scope, no network or write. No union/net area, overlap repair, nested quantities or ATT extraction. Bounded synchronous scan; latency/cancel on large DWGs not proven. P1 typed read tools and fixture-based acceptance; P2 semantic relationships and safe edits.
- Installer net48 SDK 2023/2024; other 2013–2027 compatibility not demonstrated. No claims of actual host runtime. P0 test 2023 with separate test DWG, preserve backup, check title/DPI/UNDO/selection/cloud and recovery; P2 supported year matrix.

## T01–T30 (source capability, not runtime PASS)
|ID|Current source capability / remaining acceptance|Priority|
|---|---|---|
|T01|Partial fixed small house; general dimensions/rooms and coordinated drawings lacking|P1|
|T02|Partial two-floor preset; no complete four-floor common graph|P2|
|T03|No general three-floor villa design|P2|
|T04|No school design module|P3|
|T05|No warehouse design module|P3|
|T06|No hotel eight-floor module|P3|
|T07|Fixed 25x40 schematic A01/C01; independent REV00 DXF not product runtime|P1|
|T08|Polygon exposed grid/staggered seams only, no integrated full framing/MEP/BOM|P1|
|T09|No general 30-detail generation/catalog|P2|
|T10|Reusable static door blocks; no 100-block catalog|P2|
|T11|100/512 limits, no 10000 native batch executor|P1|
|T12|R35 bounded local counts, 50000 synthetic aggregation test; real DWG benchmark pending|P0|
|T13|No house 3D|P3|
|T14|No framing 3D|P3|
|T15|Image attachment supported on selected providers; no calibrated image-to-CAD acceptance|P2|
|T16|No PDF vector/raster import pipeline|P2|
|T17|R35 local read summaries + R34 audit/selection; no semantic understanding|P1|
|T18|5-turn bounded memory, no existing-object editing or 20-turn graph|P1|
|T19|Read-only audit; no safe repair executor|P1|
|T20|Optional single layout/viewport; no PDF export acceptance|P2|
|T21|Worker timeout/cancel; no multi-stage resume or cloud disconnect host acceptance|P0|
|T22|Cancel planning; native mid-apply cancel not tested|P0|
|T23|COM UndoMark/native transaction; no verified bulk Undo/Redo|P0|
|T24|Timeout warns partial state; no crash recovery/receipt verification|P0|
|T25|Provider adapters/model catalog; actual provider switching not verified|P0|
|T26|Input/output/history caps, no actual token budget dashboard|P1|
|T27|Document/layer/unit/auth checks; stale revision + cross-client coordination missing|P0|
|T28|R35 direct selected measurements; cloud snapshot max40 bounds, no selected editing|P1|
|T29|SDK 2023/24 compilation only; 2013–27 unverified|P0|
|T30|R29 two manual phases; no autonomous task DAG|P1|

## External architecture references (review only, no code reused)
- https://github.com/debug23win/autocad-mcp — Apache-2.0 as repository declares; typed native inspection, previews and agent tools.
- https://github.com/U-C4N/Autocad-MCP — MIT as repository declares; structured tool groups and separate COM/headless backends.
- https://github.com/neka-nat/freecad-mcp — MIT as repository declares; explicit model operations via MCP, different CAD kernel. No assumption of AutoCAD compatibility.
- Autodesk managed transaction and area APIs: https://help.autodesk.com/cloudhelp/2026/ENU/OARX-DevGuide-Managed/files/GUID-50FD6118-B2D1-4313-A7D6-830794DFDEFA.htm ; https://help.autodesk.com/cloudhelp/2026/CSY/OARX-DevGuide-Managed/files/GUID-B931C746-6FCF-4E89-9C71-62C2C0C86A9A.htm
These references inform architecture only; pin revision and inspect actual LICENSE/NOTICE before importing anything. No new dependency or copied code.

## R35 targeted patch
Use existing local dispatcher before AI to support exact common read intents: Phân tích bản vẽ này; Thống kê theo layer; Thống kê đối tượng vùng chọn; Tính diện tích vùng chọn; Tính chiều dài vùng chọn. Area supports CAD-reported Hatch/Region and selected closed supported curves; group by type, no net union or topology validation. Length uses finite supported curves' actual parameter-distance APIs; no bounding-box guess, no duplicate removal. mm/m conversion only for explicit INSUNITS, otherwise native units. Counts grouped by type or layer, direct Model entities (includes references, not expanded). Local read no AI, no write, 250000 scan / 2000 groups / bounded report. Distinct unsupported, out-of-scope and failed counters. 50k synthetic accumulator case in WinForms test script, not CAD throughput. Synchronous DB scan not yet cancellable, no actual host/cloud acceptance. No HCF/HCE/MAIN changes, no full-agent claim.
