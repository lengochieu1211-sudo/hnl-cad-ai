"""Focused source contracts and numerical contrast checks; not CAD/WPF runtime."""
from pathlib import Path
import re
import xml.etree.ElementTree as ET

root=Path(__file__).resolve().parents[1]
cad=root/"src/HNL.VXT.AutoCAD"
ui=root/"src/HNL.VXT.UI"
def read(p): return p.read_text(encoding="utf-8-sig")

cmd=read(cad/"VxtCommands.cs")
assert "Không xác định được vùng chứa điểm đã chọn" in cmd
assert "boundary = loops\n                        .OrderByDescending" not in cmd
manual=read(cad/"VxtManualExistingEngine.cs")
segment=manual[manual.index("private static int AppendManualHangers"):manual.index("private static IReadOnlyList<Point2> HangerPointsOnResolvedAxis")]
assert "if (settings.UseAvoidance)" in segment
assert segment.count("VxtLayoutContextFactory.AddExtents(")==2
assert "entity.OwnerId != modelSpace.ObjectId" in segment
assert "resolved.Length <= 1e-8)" in segment and "Hãy chọn lại XC" in segment
assert "invalid>0" in read(cad/"VxtLayoutContextFactory.cs")
assert "RequirePlanarHatch(hatch);" in read(cad/"LayInCadRuntime.cs")
assert "RequirePlanarHatch(hatch);" in read(cad/"LayInRuntimePlanner.cs")
assert "hatch.Elevation" in read(cad/"LayInCadRuntime.cs")

xaml=read(ui/"Views/VxtPaletteView.xaml")
ET.fromstring(xaml)
primary=xaml[xaml.index('<Style x:Key="PrimaryButton"'):xaml.index('<Style x:Key="CompactButton"')]
assert "PrimaryActionText" in primary and "PrimaryHoverText" in primary and 'Property="IsMouseOver"' in primary
enh=read(ui/"Views/VxtPaletteEnhancer.cs")
init=read(ui/"Views/VxtPaletteView.xaml.cs")
for name in ("PrimaryActionText","PrimaryHoverText"):
    assert name in enh and name in init
# All foreground/background colors used by supported accents in both themes.
def luminance(hexcolor):
    x=[int(hexcolor[i:i+2],16)/255 for i in (1,3,5)]
    x=[c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4 for c in x]
    return sum(a*b for a,b in zip(x,(.2126,.7152,.0722)))
for color in ("#22D3EE","#22C55E","#A855F7","#F97316","#38BDF8","#0284C7","#323941","#EEF4F8"):
    l=luminance(color); old=1.05/(l+.05); new=max((l+.05)/.05,old)
    assert new>=4.5
    print(f"{color}: white {old:.2f}:1 -> adaptive {new:.2f}:1")
# Full static XAML command inventory, including two shared Create style bindings.
concealed="\n".join(read(p) for p in (ui/"ViewModels").glob("VxtPaletteViewModel*.cs"))
layin=read(ui/"ViewModels/LayInCeilingViewModel.cs")
bindings=re.findall(r'(?:Command="\{Binding\s+|Property="Command"\s+Value="\{Binding\s+)([A-Za-z0-9_.]+)',xaml)
for name in set(bindings):
    prop=name.split(".")[-1]
    assert re.search(r'public\s+ICommand\s+'+re.escape(prop)+r'\s*\{',concealed+"\n"+layin),name
print(f"PASS: {len(bindings)} XAML command occurrences, {len(set(bindings))} unique names; XML parse and source guards.")
