"""Static command registration guard; actual post-command selection needs AutoCAD."""
import pathlib, re
source=(pathlib.Path(__file__).resolve().parents[1]/"src"/"HgpCad.cs").read_text(encoding="utf-8")
aliases=["HGP"]+[prefix+name for prefix in ("HGP_","HGP_NATIVE_") for name in ("BAS","BASC","BASD","HNLSEL","HNLATTSEL")]
for name in aliases:
    fields=re.findall(r'\[CommandMethod\("'+re.escape(name)+r'",([^\]]+)\)\]',source)
    assert len(fields)==1 and all("CommandFlags."+flag in fields[0] for flag in ("Modal","UsePickSet","Redraw")), name
print(f"PASS {len(aliases)} BAS/BASC command routes preserve PickFirst flags")

native=(pathlib.Path(__file__).resolve().parents[1]/"src"/"NativeBasCad.cs").read_text(encoding="utf-8")
for check in ("CommandEnded+=Ended","CommandWillStart+=CancelCommand","CommandCancelled+=CancelCommand","ImpliedSelectionChanged+=Changed","CadApp.Idle+=OnIdle","CadApp.Idle-=OnIdle","PostPicksetPolicy.Check","using(doc.LockDocument())","ed.SetImpliedSelection(expected)","tr.GetObject(id,OpenMode.ForRead,false)"):
    assert check in native,check
assert "ApplySelection(ed," not in native
print("PASS managed BAS/BASC one-shot post-command selection route")
