# R91–R99 DEV source batch — 16/12/2026
Parent R88.1 f9a7b827008239a3619e66bbcac9c6793ba57085, CI 49747277721 SUCCESS. R89/R90 were evidence reviews, not source releases. User requested functional development rather than vendor contact. Security hold and production installer unchanged.
- R91 isolated credential interaction: mandatory positive caller input edit revision, checked on save/load/forget after one-time approval; six new synthetic assertions. Caller must supply truthful monotonically changed revision, still no native UI/vault integration.
- R92 actual source ReadAloudText.Prepare: retain valid surrogate pairs, drop malformed UTF16, avoid splitting Unicode at length boundary; ten pure helper checks. No speech accuracy/latency or real voice test.
- R93 isolated Modify: re-read all staged targets and no-op rows, reject wrong final layer, noncanonical handles, kind or lock drift; four mock cases. No CAD adapter or real transaction.
- R94 isolated text: deny incompatible owner kinds, reused attribute child and owner/child alias, allow distinct cells and attributes; six mock approval cases. No Field/formula editing.
- R95 isolated Layout: reject inconsistent Model identity; two cases. No native viewport, Sheet Set or Xref editing.
- R96 actual Go quality heuristic: sum wrapped rows per explicit text line, avoid repeated title concatenation; test overlapping and separated multi-line labels. Heuristic only, not exact font metrics, design or construction certification.
- R97 actual Go history validator: enforce raw UTF8 budget before redaction and post-redaction budget; tests shrink bypass, expansion, input immutability and exact limit. No measured latency or token saving.
- R98 explicit compatibility matrix and synthetic exact native manifest bounds. Only 2023/2024 configured; no expanded SDK targets or host tests.
- R99 run existing consolidated source regression with added isolated R92 helper; retain all existing security gates. Exact CI pending at commit.
No vendor contact, no live credentials, no native CAD, no EXE, no release clearance, no MAIN/HCE/HCF changes. R91–R95 and R98 are limited source/prototype work, not completed runtime feature milestones. Prior unresolved incident and actual protected Windows acceptance remain release blockers.
