# R111 follow-up — installer engine integrity before launch (20/12/2026)

Parent 650bc231b9be8f768f00f398dad26a7f53fc1ff1; source CI 50575784076 SUCCESS. Source review of current candidate only, not historical R58 incident investigation. Current installer invokes a temporary extracted engine during preflight and the installed engine during uninstall, optional voice setup and MCP configuration. The old code could reuse the temporary file if already present without checking bytes, and did not verify the installed file immediately before invoking it. No observed tampering or real exploit is claimed.

Change: embed the SHA256 of the exact staged engine from the Inno Setup preprocessor, and compare against the actual file before each of the four launches. Fail closed on missing/unreadable/mismatched bytes; no optional actions if installed engine mismatch. Uninstall refuses to invoke a mismatched engine and may need reviewed safe removal/repair. Preserve the existing installer version/name, scopes, user tasks, normal release hold, workflow and endpoint protection. Preserve the BOM. No advice on antivirus bypass. SHA256 integrity is not a signature, malicious-code verdict, trusted build attestation, or protection against a concurrent same-user replacement between checking and launch. Post-copy mismatch prevents optional setup but does not roll back files already copied by Inno. No product binary compiled/executed; no EXE or Golden.

Official Inno Setup docs checked for the preprocessor GetSHA256OfFile, Pascal GetSHA256OfFile (raises exception on failure; introduced in Inno 6.1), CompareText and UninstallSilent. Actual installer compilation/smoke and compatibility with available compiler still pending. The guard requires an Inno compiler supporting those functions. References:
- https://jrsoftware.org/is6help/topic_getsha256offile.htm
- https://jrsoftware.org/ishelp/topic_isxfunc_getsha256offile.htm
- https://jrsoftware.org/files/is6.1-whatsnew.htm
- https://jrsoftware.org/ishelp/topic_isxfunc_uninstallsilent.htm

Eight new static Go subtests verify staged hash, failure guard, four call sites, single Exec sink and post-copy guard ordering. Static tests cannot prove runtime integrity. Source CI must be verified at resulting commit. No MAIN/HCE/HCF change. User authorization to open release lock remains recorded but does not close unresolved review conditions.
