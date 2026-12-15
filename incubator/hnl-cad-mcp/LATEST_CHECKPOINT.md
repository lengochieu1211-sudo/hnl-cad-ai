# R48 candidate – 2026-12-15
Parent R47 3c3be04e4255b95e687e1ea5de5e752031aaa652, CI 49506433868 4/4. R48 measures exact named layers directly in Model, no selection, no AI call, supports area, Hatch-only area and length, total with mm/m conversion and explicit duplicate risk. R48 CI, FULL installer and real AutoCAD runtime pending. Not GOLDEN. Drive R43 checkpoint remains older verified baseline; keep history.

CI 49507486865 failed native compilation due to misplaced exact layer check. Follow-up relocates it into ReadModelSummary; rerun required.
