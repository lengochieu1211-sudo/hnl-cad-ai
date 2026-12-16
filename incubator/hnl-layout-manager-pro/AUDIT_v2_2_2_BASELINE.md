# HNL Layout Manager Pro v2.2.2 DEV — 16/12/2026
## Root cause and scope
- SHA256SUMS of v2.2.1 verified; ZIP integrity PASS. CAD source, embedded payload and fallback Lisp byte-identical. No repository/head for this local project. GitHub listing of 10 accessible user repos contained no Layout project; connector has no create-repository action. Browser GitHub not signed in. Direct DNS for NuGet/dot.net/GitHub fails, no dotnet or Autodesk SDK. No changes to any existing GitHub repository.
- Build workflow required all 15 package variants to succeed before any partial installer could be packaged. One old/new SDK failure blocks the priority 2023 installer. Local batch also collected all previous out builds; stale/duplicate artifacts can block packaging. NuGet version strings used minimum-version semantics rather than exact bounds.
## Patch (smallest scope)
- .github/workflows/cad2023.yml: independent DEV push/manual/PR Windows job, core tests, Go tests, pack tests, single-target compile and package. build.yml: expanded matrix remains available on manual dispatch. No fake DLLs or empty installers released.
- scripts/Build-First2023.ps1, BUILD_OFFLINE_2023.cmd: use only fresh output from Build-NuGet.ps1, unique release dir, require real package result.
- scripts/Build-NuGet.ps1: exact NuGet version range. AutoCAD.NET 24.2.0 verified on Autodesk's NuGet page. 2025/26 updated package pins checked via public NuGet listing. No package actually restored here.
- .gitattributes/.gitignore: retain hashed source bytes across checkout and ignore generated output. Pack-Offline.py: packaging revision name only.
- scripts/Publish-PrivateGitHub.ps1, PUBLISH_PRIVATE_GITHUB.cmd: optional developer-side private repo bootstrap, checks account and refuses existing target/local repo. Requires existing Git and GitHub CLI, sign-in and Git author configuration; NOT executed or Windows-tested. Proposed repo name is a decision for this project, not a created repo. No passwords requested.
## Evidence
- baseline manifest + ZIP integrity PASS; byte comparison of src, installer/payload, legacy PASS.
- 74/74 static and model tests PASS; 10/10 pack tests PASS; 10/10 CI static tests PASS. Go test both build tags PASS, go vet both tags PASS, Windows AMD64 cross-compile both tags PASS (internal empty-payload offline binary removed). Both workflow YAML parsed (not Actions execution). See tests/*.txt.
- Actual C# build and CoreTests, PowerShell execution, GitHub CI, verified DLL, offline installer package and Runtime CAD: NOT RUN/BLOCKED. No signed FULL EXE. No comparison to Runtime Golden.
- Risks: NuGet restore and actual managed API compile still unverified; 2013/14 reference builds still require matching SDK; installation UI/compatibility, PDF page count/order, speed, DST remain unverified. No claim of speed gains. No change to geometry or PDF core.
Status: WIP / local static+Go PASS / CAD build BLOCKED / no Runtime Golden.
