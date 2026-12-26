from pathlib import Path
root=Path(__file__).resolve().parents[1]/"src"
def read(name):return (root/name).read_text(encoding="utf-8-sig")
cad="HNL.VXT.AutoCAD/"
core="HNL.VXT.Core/Preview/"
for name in (cad+"VxtLayoutContextFactory.cs",cad+"LayInRuntimePlanner.cs"):
    assert "VxtRegionOverlapGuard.Validate(" in read(name)
monitor=read(cad+"VxtPointPickSnapshot.cs")
for e in ("ObjectModified","ObjectAppended","ObjectUnappended","ObjectReappended","ObjectErased"):
    assert e+" +=" in monitor and e+" -=" in monitor
assert "IsStale=true" in monitor and "StartTransaction" not in monitor
session=read(cad+"VxtSession.cs")
assert session.count("ClearPointPickSnapshot();")>=3
guard=read(cad+"VxtSelectedBoundaryGuard.cs")
assert guard.index("pointPick.IsStale") < guard.index("session.SelectedBoundarySources.Count==0")
assert "session.ClearPointPickSnapshot();" in guard
assert "session.RememberPointPick(doc,acceptedSeeds)" in read(cad+"VxtCommands.cs")
assert "session.ClearPointPickSnapshot()" in read(cad+"LayInCadRuntime.cs")
assert "session.PointPickSnapshot!=null" in read(cad+"LayInRuntimePlanner.cs")
bridge=read(cad+"VxtHostBridge.cs")
assert 'Send(session.HasBoundary || HasManualDimensionSources(session) ? "HNLVXTPREVIEW " : "HNLVXTCLEARPREVIEW ")' in bridge
assert 'Send(session.HasBoundary ? "HNLCFLAYINPREVIEW " : "HNLCFLAYINCLEAR ")' in bridge
assert "ReferenceEquals(Application.DocumentManager.MdiActiveDocument, _pendingPreviewDocument)" in bridge
assert "CancelPendingPreview();" in bridge and "PausePreviews()" in bridge
assert guard.index("VerifyPointPick(doc,session,pointPick)") < guard.index("session.RememberPointPick(doc,pointPick.Seeds)")
print("PASS overlap/point-pick source contracts; native DWG event behavior requires AutoCAD runtime.")

# Managed Database wrappers may vary: same live Document + native DB + BlockTable identity only.
assert "pointPick.MatchesDocument(doc)" in guard
assert "snapshot.MatchesDocument(doc)" in read(cad+"VxtCommands.cs")
assert "db.UnmanagedObject" in monitor and "_blockTable==db.BlockTableId" in monitor
assert "VxtPointPickSnapshot(Database db):this(db,null,null)" in monitor
assert "ReferenceEquals(doc.Database" not in guard
