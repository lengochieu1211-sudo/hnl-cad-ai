# R71 DEV — security evidence fail-closed — 2026-12-16

Parent R70 407838d63d20ea9bdbc0603d2d6d9050cd3be4b6; MAIN at last check 7dab0482ddd4bf6f0a967aa0f377f9d72845e972. R70 historical synthetic evidence 15/15 PASS, overall evidence workflow 49673754256 FAIL at innoextract 1.9. Installer workflow 49673753962 intentionally blocked. No new runtime or installer changes.

## Provenance
Historical installer CI 49548956277 job 152558192015: pre-native staging SHA256 65a9b53d51fc1296bcdf2a6d6808dfe33db4ece27a8a782c75858017a740ccb6 (not the final Engine); final staged Engine SHA256 c645bef854f1649a346feb7888b786716607c7b592b242adc9a956e1b2f5119a; core Setup SHA256 943f5a5e1bffec95e5821b3591c7b0fc1e477a0dabaada29beec5e466805d0a5. CI archive 16884695118 expires 2027-03-15. Latest Drive FULL wrapper file 1FYZrrILMDEIRHF4zrrT2JKD1UELmsRKl metadata SHA256 5c5f4c74635cca7ad87ba8e4c6c72c205ccc40d4aa01789da12aee9a2387e13b; not the core Setup or Engine. Reported incident MD5 9ec74f561585c3a6ceb516459d8b71fd remains uncorrelated.
User reports latest installer no longer deleted by Kaspersky; exact tested binary, event scope and duration unverified. No vendor verdict or independent runtime evidence. Gmail search found no relevant vendor reply. No samples submitted.

## Patch
R70 correlation CLI returned exit 0 even on mismatch. R71 reports candidate-set status and exits nonzero unless all extracted candidates match both indicators. Missing candidates and extractor failure produce explicit JSON; extractor failure still fails CI. Four additional synthetic tests; CI pending. This is evidence hardening, not a fix for the historic parser incompatibility or endpoint detection. No security exclusions, no release bypass, no suspect binary execution. SECURITY_RELEASE_HOLD.json unchanged. Need independent vendor assessment and real protected Windows acceptance, then reviewed release-gate decision. No MAIN merge, no HCE/HCF change. NOT GOLDEN.
