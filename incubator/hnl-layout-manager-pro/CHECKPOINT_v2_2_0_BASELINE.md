# HNL Layout Manager Pro – continuation
Version: 2.2.0 TEST, 16/12/2026. Source local ZIP, no Git HEAD. No other repo changed. Setup is Go Windows x64 bootstrap, not FULL DLL installer. Core CAD and PDF unchanged byte-for-byte from v2.1.0. 74/74 static+model, 3/3 Go, Windows target Go vet/build PASS. DLL and AutoCAD runtime blocked/not tested.

Next: compile C# on Windows runner with exact AutoCAD 2023 SDK and test LTO on copied 32-layout drawing, publish output and compare. Fix compile/runtime only where needed, then expand 15-year matrix and package offline installer with precompiled DLLs (no SDK on end user machine), then UI polish / DST. Save checkpoint and artifacts in dedicated Drive folder when available.
