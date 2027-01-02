# Audit 0.1.53: Field destination and actual-host acceptance
Parent 1d84d4029e72677d7bced7843079126516c3996f. Continued review of supplied private originals (no publication/execution).
## Concrete defects corrected
- AF/AFM/LF/LFM/BF point-to-table used every TABLE in current space, including invisible/Off/Frozen layers. Hidden table could accidentally be edited or block visible target with overlap. Skip invisible tables and globally or viewport-frozen layers; reject ambiguous visible overlap, explicitly reject locked target layer before mutation. Manually selected cell must still pass the same visibility check. No hidden table changes.
- BASC already ignored globally hidden TABLEs but not viewport-frozen layers. Use the identical helper. If an active floating viewport cannot be resolved, fail closed rather than selecting hidden linked geometry. Autodesk managed API references: Editor.CurrentViewportObjectId and Viewport.GetFrozenLayers.
- README front matter incorrectly described obsolete 18-command private LISP wrapper as current. Updated primary route to native standalone 20 commands and 43 prefixed aliases; historical transition instructions retained with label. No change to default OFF original-command fallback.
- Pure regression enumerates all 16 visibility combinations; bridge SDK compilation verifies API surface only, not actual host rendering or picking.
## Actual-host acceptance matrix (NOT RUN)
Use a disposable copied DWG, model + layout with floating viewport, original LISP in separate session for comparison (never dual overwrite alias). Record CAD version, unit/precision, sample input, expected and actual output, undo results, screenshot or log. CAD/Excel host unavailable in CI. Existing 30-case DXF acceptance kit remains baseline.
| ID | Command | Host scenario / expected |
|---|---|---|
| 01 | HGP/TKT | model 1000×2000mm rectangle, count 1, area 2m² and closed length 6m at .001; distinct IDs, open/closed, units, stale totals and document switch; original TKT TBL/BLK/BT, source add/remove, grouping, formulas, totals, sort, names, reset/TXT roundtrip |
| 02 | TKT | BTBL real sample dynamic TAGs, missing/constant/duplicate TAG, formula and field on/off, annotation placement, saved independent config; Excel rectangular output selected tables including merged cells, no source overwrite |
| 03 | CFM/APFIELD | 5 checked modes, separate geometry/block scopes, cancel one then remaining modes complete, union correct, remembered options per drawing, no writes unless explicitly requested |
| 04 | CFA | repeated field leaf in one owner and multiple owners, MLeader/ATT/Table, no double-count shared root, exact owner selection |
| 05 | CFE | audit, preview, confirmed manual scope, picked single cell content, stale root or evaluator fails atomically, clear old 0-ID only with proof; grouped Undo and refresh compared with original |
| 06 | CFL | selection and all scopes, geometry not referenced, chain on/off, incomplete graph skip with diagnostic, exclude same-block links, layouts |
| 07 | CFB | same as links plus exact/effective dynamic name, TAG filters, all matching attrs, missing/tagless blocks |
| 08 | CFS | each 5 object types, Field/duplicate status, contains/exact/start/end, case, AND/OR, invalid empty query/type guard, real TABLE text behavior |
| 09 | BAS/HNLATTSEL/HNLSEL | INSERT/ATT/TEXT/MTEXT mixed set, preselect, All/TAG, native/XData priority, owner mapping, cancel restores PICKFIRST |
| 10 | BASD | diagnostics same mixed set, missing pointers, no geometry mutation |
| 11 | BASC | first-content Field only, merged/rotated UCS cell, blank clear, cancel restores prior and OSMODE, table hidden/off/global-frozen/viewport-frozen must not hit, overlay two visible tables fails, no whole TABLE output |
| 12 | AF | area format and units, circle/region/hatch/open curves, Select/Previous, point/Text/MText/ATT/Block/MLeader/TABLE; update source and reevaluate linked Field |
| 13 | AFM | raw area, add/subtract including same source cancels contribution; skip/cancel subtraction; target retry |
| 14 | LF | arc/circle/line/2D+3D polyline, converted length and live update, all targets |
| 15 | LFM | raw length and subtract/skip/cancel; exact format and undo |
| 16 | BF | count normal/mirrored/scaled/dynamic insert, live Field; no dependence on scale factor for contribution |
| 17 | AF/AFM/LF/LFM/BF | hidden/invisible/Off/Frozen/viewport-frozen TABLE under cursor must not mutate; visible/hidden overlap only visible target; visible/visible overlap no write; locked TABLE no write; free-point MText |
| 18 | OFT | positive/negative distance, Through, side choice and branches, OFFSETDIST behavior, repeated offset, verify source handle replaced in all direct/compound/nested Fields, unrelated links intact |
| 19 | OFT | source persistent reactors/XData/Xrecord, associative hatch/nonField dependencies, unknown graph, cancel, undo, rollback on evaluator failure; explicit refuse unproven relation, preserve source |
| 20 | FIELDOBJECTS | Single nested Text/ATT/TABLE, Multiple, 3 colors and connectors, zoom/pan redraw, no source mutation, EraseTransient cleanup after Enter/Esc/click; compare original any-key exit (not equivalent), perspective and cross-instance ambiguity explicitly refuse/skip |
| 21 | all aliases | old LISP installed: original commands remain untouched; HGP_* always native; optional old-name unknown-only confirmation OFF default; enable one and all, decline, doc switch, no late collision overwrite |
| 22 | all UI | pin/dock/autohide, 5 skins × VI/EN, Follow AutoCAD, active document/idle/pending reentrancy, min panel, cancel/close, install/uninstall and restart |
Remaining known behavioral constraints: FIELDOBJECTS arbitrary-key termination is not implemented (no global hook/input injection); perspective and ambiguous cross-instance nested outlines unsupported, and OFT complex unproven references refused rather than lost. Source audit cannot prove actual CAD evaluator, rendering, COM, Undo or host compatibility. No 100% claim; no PROD.
