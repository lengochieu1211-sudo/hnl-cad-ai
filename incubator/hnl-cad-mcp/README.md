# HNL Tool – CAD MCP Pro V0.4.6 TEST

## Baseline
ZIP 0.4.5 verified SHA256 `718e82515810bb9fb248e34d38f542a83a9944f49f41005af299ebacb6669709`.
HCF reference HEAD `02ff90c5b351d07f0b4f42a5fe9148849bdd6036`; CAD AI v2.8.2 integration HEAD `094a019586a968fc1ca0896bd835ea21fdfc263d`; read-only reference, not MCP source.

## Patch
Inno Setup now offers optional, unchecked Claude Desktop / Gemini CLI / Codex tasks. Post-install invokes a config-only command on the installed engine, never the legacy compiler installer. Preserve existing conflicting entries, back up local configuration on changes; no key in cloud backup. Close AI clients first. Uninstall preserves client config; remove only the hnl_cad entry manually if needed. Native installation stays independent of optional configuration failures. Added clean Windows smoke for actual installed engine Demo and MCP tools/list, not a real AI or CAD test. Existing AutoCAD 2023/2024 SDK gates and HCF logo unchanged.

## Build / runtime
Linux: Go 70/70 (including subtests), vet PASS, 6/6 synthetic staging, Windows x64 Engine cross-build and 7 icon resources verified. No .NET DLL / ISCC build or Windows runtime performed. Build on Windows with Go 1.23+, Python 3.9+, .NET 8 SDK, Inno Setup 6: `./scripts/build-professional-installer.ps1`. Workflow `.github/workflows/cad-mcp-test.yml` builds separately on SDK 24.2.0 and 24.3.0, validates hashes, installs/repairs/uninstalls, and publishes artifact if successful. Expected setup `dist/HNL_CAD_MCP_Pro_Setup_0.4.6_TEST.exe`. Do not distribute engine as setup.

Test: close AutoCAD and AI clients, install, open AutoCAD 2023, run HNLCADAI, Demo plan/apply then real model list and probe; verify object handles, undo, switch DWG, Vietnamese UI. No auto-save, no disable security. Runtime Golden not granted.

R49 external MCP adds cad_measure_layer: exact layer, count/area/length, optional Hatch-only area; use cad_info drawing identity. No write authorization, no selection changes. COM support is narrower than native Palette, 25000 Model entities / 60s scan budget; report partial results, not net area. Actual CAD host acceptance pending.
