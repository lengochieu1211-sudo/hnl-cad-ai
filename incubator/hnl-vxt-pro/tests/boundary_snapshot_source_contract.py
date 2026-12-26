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

# Point-picked detached loops require fresh native trace when dirty, never a sentinel reset alone.
point=read("VxtCommands.cs")
assert "acceptedSeeds.Add(seed)" in point and "session.RememberPointPick(doc,acceptedSeeds)" in point
assert "ed.TraceBoundary(seed.UcsPoint,true)" in point and "VxtPointPickTopology.Equivalent" in point
assert "seed.SameContext(doc.Editor)" in point and "snapshot.Created" in point
assert "Application.DocumentManager.IsApplicationContext" in guard and "VerifyPointPick(doc,session,pointPick)" in guard
assert guard.index("if(!equivalent)") < guard.index("session.RememberPointPick(doc,pointPick.Seeds)")
assert "pointPick.Created" in guard
assert "MarkCreated()" in read("VxtCreateEngine.cs") and "MarkCreated()" in read("LayInCadRuntime.cs")
assert "RequireModelSpace(doc.Database,tr)" in guard

# Managed Database wrappers may vary: same live Document + native DB + BlockTable identity only.
assert "pointPick.MatchesDocument(doc)" in guard
assert "snapshot.MatchesDocument(doc)" in point
