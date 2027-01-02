# HGP 0.1.68 TEST candidate — BTBL selected-key optimization

Base: ce99340c964105561b8fab8e7b1e4a4871bbc82a (0.1.67). Isolated candidate, hold delivery. No PROD or raw LISP publication.

## Verified source-level issue
BTBL previously evaluated all nine possible raw sort-column values on every row, including hidden formulas even when default nearest order used none. The original V101 nearest path does not require keyed raw formula evaluation. Precompute selected distinct valid key indices once; evaluate only needed values, retaining raw precision, existing key validation, nearest/tie order, group layer, preview and export formula validation/evaluation. A visible formula still produces #ERR and blocks creation.

## Regression
Zero callbacks for default nearest, one callback per distinct active key, stable nearest and equal rounded formula display with #ERR, hidden unused formula does not affect export. Existing keyed/raw precision checks remain. Existing full CI is required; physical AutoCAD/Excel comparison is pending.

## Deferred
Do not change CAD source read/transaction/COM measurement path without host timing. Same per-entity measurement helper and consolidated snapshot are separately staged only, not in this commit. .67 timings requested before further host optimization.
