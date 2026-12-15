# R51 source candidate – 2026-12-15
Parent R50 771e4082b65607ce7f32e77c9ac0f69f5627bbd6; CI 49515342957 4/4, core build verified. R51 hides attachment hint when empty, keeps attachment routes and consent, moves help to tooltip; reduces painted corner diameters and gives antialiased edge room inside native region. Actual AutoCAD appearance pending. Independent offline Vietnamese STT/TTS not implemented yet. R49 remains latest verified FULL Drive delivery until new packaging. No Golden.

R51 first CI 3/4: native SDKs passed, standalone binary region regression failed. Follow-up replaces binary clipping with parent background composition, tests gradient and four corners. Re-run exact HEAD before delivery.

Exact-source local Go compile found a missing statement separator in TestCompactUiR51. Corrected the test syntax, no relaxation of assertions. Final exact HEAD CI and regression required.
