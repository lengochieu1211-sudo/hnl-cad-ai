from pathlib import Path
root = Path(__file__).resolve().parents[1]
numeric = (root / "src/HNL.VXT.UI/Controls/HnlNumericBox.xaml.cs").read_text(encoding="utf-8-sig")
assert "SetCurrentValue(ValueProperty, Clamp(value))" in numeric
assert "if (control._liveUpdating) return;" in numeric
assert "IsUnchangedDisplay(text, _lastRenderedText)" in numeric
assert numeric.index("IsUnchangedDisplay(text, _lastRenderedText)") < numeric.index("TryEvaluate(text, out var value)")
for name in ("VxtCreateEngine.cs", "LayInCadRuntime.cs"):
    src = (root / "src/HNL.VXT.AutoCAD" / name).read_text(encoding="utf-8-sig")
    if name == "LayInCadRuntime.cs":
        src = src.split("internal static void Create()", 1)[1].split("private static Hatch CreateHatch", 1)[0]
    else:
        src = src.split("public static void Execute", 1)[1].split("private static void ValidatePlanMaterializationParity", 1)[0]
    assert src.index("tr.Commit();") < src.index("committed = true;") < src.index("if (committed)")
    tail = src.split("if (committed)", 1)[1]
    assert tail.index("Không bấm Tạo lại") < tail.index("return;")
print("PASS 2 UI/transaction source contracts (runtime WPF/AutoCAD not available)")
