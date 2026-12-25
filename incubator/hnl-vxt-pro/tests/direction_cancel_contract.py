from pathlib import Path
root=Path(__file__).resolve().parents[1]/'src/HNL.VXT.AutoCAD'
def read(n): return (root/n).read_text(encoding='utf-8-sig')
c=read('VxtCommands.cs')
p=c[c.index('public void RectangleDirectionMode()'):c.index('[CommandMethod("VXTPICKMAINBLOCK"')]
assert p.index('var pendingGroups')<p.index('pendingGroups.Add(group)')<p.index('session.Regions.Clear()')
assert p.index('session.BoundaryRegionGroups.Clear()')>p.index('pendingGroups.Add(group)')
assert 'if (second.Status == PromptStatus.Cancel) return;' in p
assert 'first.Value.TransformBy(ucsToWcs)' in p and 'second.Value.TransformBy(ucsToWcs)' in p
assert 'session.ConfirmedManualDirectionMode = MainDirectionMode.RectangleRegions' in p
assert 'if (!accepted)' in p and 'không lưu vùng đang nhập' in p
assert 'VxtWorkflowEligibility.NeedsFurringStartSide(session.Settings)' in p
assert 'pathPoints[0].DistanceTo(pathPoints[1]) <= 1.0' in c
assert 'ConfirmedManualDirectionMode = MainDirectionMode.TwoPoints' in c
assert 'ConfirmedManualDirectionMode = MainDirectionMode.PolylinePath' in c
for f in ('VxtCommands.cs','VxtSession.cs','VxtBoundarySelectionAdapter.cs','VxtHostBridge.cs','LayInCadRuntime.cs'):
    assert 'ConfirmedManualDirectionMode = null' in read(f)
ctx=read('VxtLayoutContextFactory.cs')
assert 'session.ConfirmedManualDirectionMode != settings.MainDirection' in ctx
assert 'HasCompleteManualRegionGroups(' in ctx
co=read('VxtLegacyParityCoordinator.cs')
assert 'if (!PromptManualHangerDirections(doc, session, settings))' in co
assert 'không tạo đối tượng.' in co
assert 'pendingSides.Add(far);' in co and co.index('pendingSides.Add(far);')<co.index('session.BoundaryFurringFromFarEdges.AddRange(pendingSides)')
assert 'out bool reverse' in co
assert 'if (result.Status != PromptStatus.OK && result.Status != PromptStatus.None) return false;' in co
print('PASS: atomic HCN/XP prompts, cancel Ty creation, per-DWG confirmed direction and WCS scope (source only).')
