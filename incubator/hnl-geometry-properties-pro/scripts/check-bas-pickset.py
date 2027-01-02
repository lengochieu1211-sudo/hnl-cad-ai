"""Static command registration guard; actual post-command selection needs AutoCAD."""
import pathlib, re
source=(pathlib.Path(__file__).resolve().parents[1]/"src"/"HgpCad.cs").read_text(encoding="utf-8")
aliases=["HGP"]+[prefix+name for prefix in ("HGP_","HGP_NATIVE_") for name in ("BAS","BASC","BASD","HNLSEL","HNLATTSEL")]
for name in aliases:
    fields=re.findall(r'\[CommandMethod\("'+re.escape(name)+r'",([^\]]+)\)\]',source)
    assert len(fields)==1 and all("CommandFlags."+flag in fields[0] for flag in ("Modal","UsePickSet","Redraw")), name
print(f"PASS {len(aliases)} BAS/BASC command routes preserve PickFirst flags")
