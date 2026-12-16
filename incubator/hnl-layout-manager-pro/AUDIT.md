# CI handoff – v2.2.3 DEV (no product version bump)
## Root cause and scope
GitHub target `lengochieu1211-sudo/hnl-layout-manager-pro` returned HTTP 404 on authenticated lookup. Existing publication helper refused any existing repo, including an empty one created manually. Local `dotnet`, `pwsh`, Autodesk DLLs are absent; curl to api.nuget.org returned DNS error 6. Official AutoCAD.NET 24.2.0 exists and targets net47, compatible with net48. Source integrity: baseline SHA256SUMS verified.
## Patch
`scripts/Publish-PrivateGitHub.ps1` accepts only exact owner/private empty target, checks paginated branch and tag lists, refuses nonempty or unverifiable targets, uses non-force push, verifies exact DEV HEAD after publishing. New repository path retained. README and 9 static guard tests added. No CAD, PDF, installer, icon, SDK matrix or workflow changes. No external repository writes.
## Evidence
Baseline rerun: static/model 74/74, package 10/10, icon 6/6, CI static 10/10, Go test and Go vet for bootstrap/offline both pass on Linux (Go test cached). Existing EXE icon verification: 7 frames. New publication guard tests 9/9 (static only). Recursive diff of src and installer against v2.2.3 baseline: identical. PowerShell/GitHub upload script runtime NOT tested; no C# DLL build, CI run, Windows/AutoCAD runtime or FULL EXE. No project Git HEAD established. Original unsigned bootstrap EXE is not FULL.
## Next gate
Create an empty private repo only, or use local GitHub CLI helper. Once accessible, verify private repo, push DEV, verify exact HEAD, run first CAD 2023 workflow and inspect artifact; only then run matrix. 2013–2014 still require matching installed CAD SDKs/reference DLLs. Do not modify HCF/HCE/AI CAD repositories. WIP/BLOCKED, not Golden.
