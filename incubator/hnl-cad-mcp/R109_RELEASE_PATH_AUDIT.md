# R109 — release-priority source hardening
Parent R108 035bc961bbfc0e0381ef4e366df07810e6bbd791, exact source CI 49768085296 SUCCESS. User prioritizes a working EXE over optional expansion. This replaces the planned R109 legacy SDK task for now.

## Finding and change
installSelectedFrom remained reachable via --install, --install-selected, the bare executable's Y prompt, and the historical setup-tag wrapper. It compiled Palette.cs locally using framework csc and installed/copied payload; SDK build includes five sources, so this stale route is not equivalent to the reviewed professional Inno path. It also offered an all-client default. Retire the old entry at the common function before any filesystem, process or profile discovery; keep invalid mask behavior. Explicit legacy CLI commands fail, unrecognized commands fail, and bare executable outside its installed path no longer prompts for self-install. Retain installed UI and config-only --configure-mcp, standard CAD/MCP paths. Historical helpers remain in source for review/tests but no production Go call site invokes compilePalettes. No changes to existing Inno, native C# code, AV settings, executable packaging or hold. Intentional removal of obsolete fallback install function, not of the professional installer. No proof this route caused Kaspersky detection; not an attempt to alter detection or classify a false positive.

## Validation
Two new Go tests: all eight valid masks and wrappers stop before touching an isolated temporary profile, AST checks no Go call to legacy compiler and CLI source contract. Existing invalid mask, Inno/transaction/MCP tests retained. Exact CI pending. No actual product execution or native build.

## Release status
Incident HNL-CAD-R58-P0 unresolved; historical final Engine SHA256 c645bef854f1649a346feb7888b786716607c7b592b242adc9a956e1b2f5119a and endpoint reported MD5 9ec74f561585c3a6ceb516459d8b71fd not correlated. No independent classification or protected Windows acceptance. SECURITY_RELEASE_HOLD.json remains unchanged. No further vendor contact requested. Do not run or redistribute affected binaries, restore quarantined file, add exclusions or bypass gates. Review evidence and candidate acceptance before release. No MAIN merge, no HCF/HCE change. Universal target 2013–2027 retained; real CAD 2023/2024 first.

R109.1: initial R109 Linux CI 49770815533 failed at test compilation because go/token import conflicted with existing package identifier token in ui.go. Alias import gotoken, no product changes or test relaxation. Exact CI pending.
