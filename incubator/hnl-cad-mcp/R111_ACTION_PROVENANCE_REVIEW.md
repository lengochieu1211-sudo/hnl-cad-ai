# R111 DEV — direct Actions provenance — 22/12/2026

Parent 8dea709b0d126137aa6eeee8606680c63f6d87d7. Scope: two HNL CAD MCP workflows only. Addresses one supply-chain preassessment item (SR-06).

| Official upstream repo | Previous ref | Resolved commit SHA |
|---|---|---|
| actions/checkout | v4 | 11d5960a326750d5838078e36cf38b85af677262 |
| actions/setup-dotnet | v4 | 67a3573c9a986a3f9c594539f4ab511d57bb3ce9 |
| actions/setup-go | v5 | 40f1582b2485089dde7abd97c1529aa768e1baff |
| actions/upload-artifact | v4 | ea165f8d65b6e75b540449e92b4886f43607fa02 |
| actions/download-artifact | v4 | d3f86a106a0bac45b974a628896c90dbdf5c8093 |
| actions/setup-python | v5 | a26af69be951a213d495a4c3e4e4022e16d87065 |

Resolved via official repository's identical tag comparison. Checkout, setup-go and upload-artifact also match logs of parent source CI jobs 157246367759 and 157246369280. Other three verified as current official tag targets, not as executed in the held installer job. Direct pins preserve original major-tag versions; they are not vulnerability clearance. No upstream actions automatically updated. All installer job dependencies, gate logic, build commands, permissions, source artifact paths, and incident marker unchanged. Source CI adds a direct-ref format contract, not transitive dependency enforcement.

Remaining: transitive action/dependency provenance, runner images, Go/.NET/Python resolved versions, NuGet dependency lock and verification, Inno Setup package/publisher verification, installed executable/DLL trust, actual approved build and endpoint/CAD acceptance. No independent security disposition, no EXE, no Golden. No R58 investigation or vendor contact.

Reference: GitHub Secure use reference https://docs.github.com/en/actions/reference/security/secure-use and NIST SSDF https://csrc.nist.gov/pubs/sp/800/218/final .
