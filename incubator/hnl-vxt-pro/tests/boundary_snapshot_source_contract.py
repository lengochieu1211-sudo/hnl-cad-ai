from pathlib import Path
root=Path(__file__).resolve().parents[1]/"src/HNL.VXT.AutoCAD"
def read(n): return (root/n).read_text(encoding="utf-8-sig")
for n in ("VxtCommands.cs","VxtBoundarySelectionAdapter.cs"):
    t=read(n)
    assert t.index("VxtBoundaryIdentity.ContainsDuplicate(accepted)") < t.index("VxtSelectedBoundaryGuard.Remember(")
assert "existing.Any(current => VxtBoundaryIdentity.Equivalent(current,candidate))" in read("VxtCommands.cs")
guard=read("VxtSelectedBoundaryGuard.cs")
assert "source.Id.IsErased" in guard and "VxtBoundaryIdentity.Equivalent(source.Geometry,now)" in guard
for n in ("VxtCreateEngine.cs","LayInCadRuntime.cs"):
    assert "VxtSelectedBoundaryGuard.RequireModelSpace" in read(n)
p=read("LayInRuntimePlanner.cs")
assert "VxtBoundaryIdentity.Equivalent(session.Boundaries[i],actualOuter)" in p
assert "VxtBoundaryIdentity.SameSet(savedHoles,actualHoles)" in p
f=read("VxtLayoutContextFactory.cs")
assert "VxtSelectedBoundaryGuard.Validate" in f and "settings.UseAvoidance" in f and "invalid>0" in f
assert "SelectedBoundarySources.Clear();" in read("VxtSession.cs")
print("PASS boundary snapshot / MEP / ModelSpace source contracts (not live AutoCAD)")
