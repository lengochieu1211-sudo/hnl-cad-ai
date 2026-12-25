from pathlib import Path
root=Path(__file__).resolve().parents[1]/"src"
def read(name):return (root/name).read_text(encoding="utf-8-sig")
cad="HNL.VXT.AutoCAD/"
core="HNL.VXT.Core/Preview/"
for name in (core+"VxtMultiBoundaryPlanBuilder.cs",cad+"LayInRuntimePlanner.cs"):
    assert "VxtRegionOverlapGuard.Validate(" in read(name)
monitor=read(cad+"VxtPointPickSnapshot.cs")
for e in ("ObjectModified","ObjectAppended","ObjectUnappended","ObjectReappended","ObjectErased"):
    assert e+" +=" in monitor and e+" -=" in monitor
assert "IsStale=true" in monitor and "StartTransaction" not in monitor
session=read(cad+"VxtSession.cs")
assert session.count("ClearPointPickSnapshot();")>=3
guard=read(cad+"VxtSelectedBoundaryGuard.cs")
assert guard.index("session.PointPickSnapshot.IsStale") < guard.index("session.SelectedBoundarySources.Count==0")
assert "session.ClearPointPickSnapshot();" in guard
assert "session.RememberPointPick(doc.Database)" in read(cad+"VxtCommands.cs")
assert "session.ClearPointPickSnapshot()" in read(cad+"LayInCadRuntime.cs")
assert "session.PointPickSnapshot!=null" in read(cad+"LayInRuntimePlanner.cs")
print("PASS overlap/point-pick source contracts; native DWG event behavior requires AutoCAD runtime.")
