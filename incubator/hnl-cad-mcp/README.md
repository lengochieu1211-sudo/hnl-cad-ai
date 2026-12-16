# HNL Tool – CAD MCP Pro V0.4.6 TEST / DEV

## Current status — SECURITY RELEASE HOLD

Incident HNL-CAD-R58-P0 is unresolved. This source is not a released installer, a clean malware verdict, or Runtime Golden. Do not build, package, distribute or execute affected product binaries during the hold. Do not change endpoint protection, add exclusions, or submit samples without reviewed authorization. See SECURITY_RELEASE_HOLD.json, R69–R71 security audits, R88_RELEASE_REVIEW.md and RUNTIME_ACCEPTANCE_R88.md. Read START_HERE and LATEST_CHECKPOINT for exact candidate identity and verified CI; older audit files are historical.

## Scope and compatibility

- Universal development target: full AutoCAD for Windows x64, 2013–2027, priority 2023; first implementation wave 2021–2027, legacy wave 2013–2020. See COMPATIBILITY_UNIVERSAL.md for the planned host/update matrix. Actual native configuration remains AutoCAD 2023 (24.2.0), 2024 (24.3.0), net48. The planned targets are not certified compatible versions. R106 pins exact SDK reference versions and limits net48 project candidates to 2021–2024. The actual CI native matrix and packaging remain 2023/2024; 2021/2022 are not restored, compiled, or tested. See R106_SDK_AUDIT.md.
- R49–R104 bounded MCP query, measurement and inventory are read-only except the existing separately guarded drawing creation tool. Direct ModelSpace query coverage; no full DWG export, no geometry union, no nested/Xref traversal. R104 inventory modes: layouts, xrefs, layers (lock/on/freeze), blocks (definitions excluding layout and Xref records), dim_styles, text_styles, linetypes (names only). No editability claim, font/path access, Sheet Set or reference resolution. R104 verified only by source and synthetic collections, not actual COM hosts.
- R84–R86 Modify, Text/MText/ATT/Table and layout rename contracts are isolated mocks, not live CAD tools. Field, formula, Sheet Set and linked data remain protected, not implemented for editing.
- R83/R87 voice and chat changes have source/isolated CI evidence only. Live speech, latency, token use and GUI quality unverified. Credential interaction prototype not integrated.
- Keep HCF/HCE unchanged. Never back up secrets or personal drawing data.

## Source verification during hold

Use repository-root workflow .github/workflows/hnl-cad-mcp-source-regression.yml. It runs Go regression on Linux/Windows, vet, synthetic Python security/staging and isolated Windows fixtures. These do not establish actual native compilation, product runtime, installer or safety clearance.

Repository-root installer workflow .github/workflows/hnl-cad-mcp-pro.yml intentionally fails its security gate while SECURITY_RELEASE_HOLD.json exists; source snapshot remains available. The nested workflow under this subtree is a historical standalone template, not the active monorepo workflow; it also enforces the hold. Historical build instructions and installer names are not release authorization. Only a separately reviewed release decision may change the hold.

R109 retires the legacy self-install entry (including the historical setup-tag wrapper), local compiler invocation and implicit installation on bare executable launch outside its installed location. Unknown commands fail closed. The professional Inno config-only path remains unchanged; no new installer or permission to execute an affected binary. Historical source helpers remain for regression/provenance.

Historical provenance and prior tests are retained in Git history and R-series audits. No Golden or EXE until all applicable release criteria and actual host acceptance are documented.
