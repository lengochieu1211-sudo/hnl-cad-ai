# R44 source candidate – 2026-12-15
Parent eba5f47da243852343c3aaac5519c9064b205a5e (R44 initial probe); its CI 49500043326 4/4 success, but shipped probe was not executed by CI and installer was still labeled R43. R44 follow-up adds explicit probe execution, missing-host rejection, correct R44 installer label, Start Menu shortcuts, and saved DWG gate. Verify this exact commit's CI before claiming PASS. Drive R43 FULL remains last verified complete private delivery until R44 wrapper is independently built and checked. No real AutoCAD/AI client/runtime evidence yet. See R44_AUDIT.md.

CI 49500715003 3/4: Inno built, shipped engine probe failed. Follow-up normalizes Windows PowerShell encoding/output and emits safe failure stage, preserves test strictness. Exact follow-up CI required.
