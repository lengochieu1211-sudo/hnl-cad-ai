from pathlib import Path
root=Path(__file__).resolve().parents[1]/'src/HNL.VXT.AutoCAD'
def read(n):return (root/n).read_text(encoding='utf-8-sig')
p=read('VxtTransientPreview.cs')
c=read('VxtCommands.cs')
l=read('HnlVxtCommands.cs')
assert 'SelectionSubDrawingMode = 192' in p and 'SubDrawingMode = 190' in p
assert 'TransientSubMode = 191' in read('LayInCadRuntime.cs')
assert 'TrackedDrawableCount => _drawables.Count + _selectionDrawables.Count' in p
show=p[p.index('internal void ShowBoundarySelection('):p.index('private void ClearCore()')]
assert 'ReferenceEquals(doc, document)' in show and 'ReferenceEquals(doc.Database, db)' not in show
assert 'ClearSelectionCore();' in show and 'if (_selectionDrawables.Count == 0)' in show
assert 'line.Closed = true;' in show and 'Color.FromRgb(255, 153, 0)' in show
assert 'AddTransient(' in show and 'RetireDrawable(drawable)' in show and 'survivors.Add(drawable)' in show
assert 'AppendEntity' not in show and 'SetImpliedSelection' not in show and 'SetSystemVariable' not in show
assert '_documentTransitionQuarantine.AddRange(_selectionDrawables)' in p
assert 'ClearSelectionCore();\n                ClearCore();' in p
point=c[c.index('public void PickBoundaryPoint()'):c.index('// Keep legacy preview behavior')]
assert point.index('acceptedHoleGroups.Add(holes)')<point.index('ShowBoundarySelection(doc, accepted, acceptedHoleGroups)')<point.index('selectionCommitted = true')
assert 'if (!selectionCommitted && provisionalShown)' in point and 'previous.BoundaryHoleGroups' in point
assert c.count('ShowBoundarySelection(doc, session.Boundaries, session.BoundaryHoleGroups)')>=3
assert 'ShowBoundarySelection(doc, current.Boundaries, current.BoundaryHoleGroups)' in c
assert 'ShowBoundarySelection(doc, session.Boundaries, session.BoundaryHoleGroups)' in read('LayInCadRuntime.cs')
assert 'VxtTransientPreview.Instance.Clear();\n            LayInCadRuntime.ClearPreview();' in l
print('PASS: provisional and accepted selection feedback, safe transient lifecycle, both modes; native AutoCAD visual acceptance still pending.')
