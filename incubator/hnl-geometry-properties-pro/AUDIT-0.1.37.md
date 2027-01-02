# HGP 0.1.37 — audit kỹ thuật, 02/01/2027
Baseline exact HEAD 91d68e2bed097a514536a3d29e4309c3913b9362 (0.1.36). TEST only. No PROD, no CAD AI/MCP changes, no originals or transformed Lisp in repository. UI HCF 0.1.36 retained.

## Original inputs verified read-only
| Input | Exact bytes | SHA256 | Original entries |
|---|---:|---|---|
| TKT | 180782 | 3bfc0008b138aeff573285a133918f60bb977b22a9e1d5feae2db58003a063bf | TKT |
| Field Manager | 143277 | ec8275383c29db25e8f47527fcb720df1640cb59a312358ac1e23474b1edb7f5 | CFE, CFA, CFL, CFB, CFS, CFM, APFIELD |
| BAS | 19387 | 829dc850da8ca87dd06cf303002ae29f4c93840bf41646e9555341a6fdf31d04 | HNLATTSEL, BASD, BAS, HNLSEL |
| Length/Area | 12869 | 56e9788c54b5373aba1ad39b655ce7c9ab35feb30d09a45a9cc99acce790e766 | LFM, LF, AFM, AF, BF |
| OFT | 8621 | 10d5bb70000c865496d15e8a740d66ad345b68ab9229334519a3177ae2b6946d | OFT |

## Resolved findings
| Severity | Evidence and correction | Regression |
|---|---|---|
| High | OFT accepted every persistent reactor classified as FIELD even when absent from the proven relink plan. It could therefore erase geometry with an unaccounted dependent field. Require reactor membership in actual root/children graph covered by relink, reject if cache/data references the source separately. Existing metadata and transaction checks remain. | Exact covered field set, metadata handle fixtures. Actual reactor/object erase test still host-only. |
| High | DXF FIELD parser interpreted pointers after the field expression header as child/expression links. Original Field Manager stops before data/cache codes 93/6/7; Autodesk FIELD DXF docs confirm header 90/360/97/331 and later cache/data. Keep later handle values separate, never use them as expression links. Reject structurally inconsistent, cyclic, shared hard-owned child, non-Field child graphs for mutation proof. Distinct valid targets per physical node for duplicate audits, but count each missing slot. | Header/cache adversarial fixture; missing slots with repeated handle; over-declared/under-declared cases, cycle, non-Field child, root coverage. |
| High | CFE previously supplied full owner dictionary graph to a specific Text/MText Field repair, mixing unrelated root evidence. Verify owner membership; analyze only identified root, reject invalid structure and excess physical refs. Table exact slot remains separate. | Shared/cyclic/malformed structure assertions plus existing strict additive/table/BF proof. Real evaluator/rollback still host-only. |
| Medium-high | Deep BAS/CFM override could clear valid managed observations if graph invalid or no native root identified. Preserve managed observations, mark suspect/read failure, never interpret malformed graph as confirmed. CFL/CFB now skip missing-link classification if chosen source or chain has failed reads; incomplete Table/MLeader reads enter failure count, and internal duplicate audit avoids unproven raw row. | Incomplete source fixture proves no false missing results while CFE still flags suspect; existing chain/duplicate/filter/selection fixtures retained. |
| Medium | BTBL custom formula sort used F4 preview strings; original uses raw numeric value and empty sort key on failed formula. Sort raw numeric value without rounding; retain F4 display and #ERR. | Ascending and descending 1.00001/1.00004 rows both display 1.0000 but order by true value; invalid formula retains #ERR. |
| Low | Division-by-zero message lacked English switch; now localized. | Existing invalid formula checks. |

Primary technical documentation: [Autodesk FIELD DXF](https://help.autodesk.com/view/ACD/2025/ENU/?guid=GUID-51B921F2-16CA-4948-AC75-196198DD1796). No external code copied.

## Parity/host follow-through matrix
| Area | Reviewed and retained | Still requires real host |
|---|---|---|
| TKT | 91-key config import/export resets, original modes, unit k/k²/k³, finite input, geometric sort vs Field property, duplicate handle dedupe, sort ties, label placement, STT/Layer, independent column/custom TAG configuration | Geometry classes, CAD decimal display and quantity format, style/annotation placement, source edit refresh, generated Table and undo |
| BTBL/BLK | Actual raw formula sort, TAG matching, sample mapping, duplicate-tag rejection, exact effective name checks, preview, separate reset, nonoverlap annotation plan | Dynamic/anonymous blocks and attribute instances, live table fields and range totals, source changes, cancellation |
| Excel | Bounds, batch Value2 assignment, Unicode text and formula-injection guard, preserve input and running workbook, COM release | Actual Office versions, user-owned session, display values |
| AF/LF/AFM/LFM/BF | Allowed property and mode, plus/minus set dedupe, exact token references, previous per DWG, source highlighting/cleanup, output mode and cancellation guards | Actual COM properties, all Field evaluator modes, direct Text/MText/ATT/MLeader/Table and rotated UCS, undo/locked layer |
| BAS/BASD/HNLATTSEL/HNLSEL | Top-level owner selection, TAG matching, active layout, XData fallback only without native Field, invalid pointer diagnostic | Real block definition/instance/anonymous/dynamic selection and pickset preservation |
| CFM/CFE/CFA/CFL/CFB/CFS/APFIELD | Source/target scopes, exact physical Field node graph, cycles, error propagation, TAG filter, duplicate target/owners, unprovable reads no missing-link assertion, restricted preview/repair | Actual Tables and compound Field, all slots, evaluator and readback, undo; physical background DXF export, cancellation refresh |
| OFT | Explicit curve branches, source unchanged until proven, exact expression pointer replacement, metadata handling, reject unknown reactors/cache dependencies, evaluate/transaction rollback | Through and offset geometry, nested child/compound fields, actual persistent reactor IDs, non-Field dependencies, DXF cache and Undo; do not rely on synthetic model |
| Settings and shortcuts | Locale and alias persistence, optional exact HGP_ dispatch after unknown+confirm+active DWG+idle, strict no bare registration/PGP/LISP changes, HCF UI unchanged | Existing real LISP, later load, PGP/ARX resolver, command events after restart and multi-DWG |

Actual installed AutoCAD/Excel not available on the worker. Compilation against all supported SDKs and synthetic/native WPF tests do not demonstrate 100% original host parity. Run copied DWG cases in NATIVE-READ-ME.md and add: Field with cached ID separate from expression, damaged header counts, two fields in one owner, source with dependent field not in root graph, BTBL near-equal raw formula values; check no geometry removed for unproven OFT. Unsupported/unproven paths remain explicitly fail-closed. No final release claim.
