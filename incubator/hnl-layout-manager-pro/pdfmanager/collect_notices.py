"""Collect installed distribution license/notice files and provenance for packaging."""
from importlib.metadata import distribution
from pathlib import Path
import shutil
root=Path("notices")
for name in ("pypdf","pypdfium2","Pillow"):
    d=distribution(name)
    dest=root/name
    dest.mkdir(parents=True,exist_ok=True)
    (dest/"METADATA.txt").write_text(d.read_text("METADATA") or "", encoding="utf-8")
    for f in d.files or ():
        if any(word in str(f).lower() for word in ("license","notice","copying","copyright")):
            source=Path(d.locate_file(f))
            if source.is_file():
                target=dest / str(f).replace("..","_").replace("/","_").replace("\\","_")
                shutil.copyfile(source,target)
