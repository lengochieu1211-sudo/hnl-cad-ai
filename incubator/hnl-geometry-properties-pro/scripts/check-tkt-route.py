"""Static route guards; SDK build and in-host tests are separate."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]/"src"
bridge=(root/"HgpCad.cs").read_text(encoding="utf-8")
cad=(root/"NativeTktCad.cs").read_text(encoding="utf-8")
assert 'route=="TKT"?ids.ToArray():null' in bridge
assert 'window.LegacyCommand=="TKT"?ids.ToArray():null' in bridge
assert 'NativeTktCad.Run(doc,dark,scale,measuredSource,updateMeasured)' in bridge
assert 'TktSessionPolicy.Initial(measuredSource,()=>{var implied=ed.SelectImplied()' in cad
assert 'var ids=mainIds.ToList();var src=mainSource;' in cad
assert 'mainIds=ids.ToList();if(updateMeasured!=null)updateMeasured(mainIds.ToArray());' in cad
assert 'TktSessionPolicy.WithHighlight' in cad
print("PASS HGP measured-source handoff / explicit source and independent BTBL routes")
