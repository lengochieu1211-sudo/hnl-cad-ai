from pathlib import Path
import re
root=Path(__file__).resolve().parents[1] / 'src'
a=(root/'HNL.VXT.AutoCAD/VxtCommands.cs').read_text(encoding='utf-8-sig')
b=(root/'HNL.VXT.AutoCAD/VxtLegacyParityCoordinator.cs').read_text(encoding='utf-8-sig')
for s in (a,b):
    for duplicate in ('[Ngang/Doc]', '[Trai/Phai]', '[Duoi/Tren]', '[Yes/No]'):
        assert duplicate not in s, duplicate
    for k,d in [('Duoi','Dưới'),('Tren','Trên'),('Trai','Trái'),('Phai','Phải')]:
        assert f'Keywords.Add("{k}", "{k}", "{d}")' in s
    assert 'Keywords.Default = "Duoi"' in s and 'Keywords.Default = "Trai"' in s
    assert 'value == "Phai" || value == "Tren"' in s
assert 'Keywords.Add("Doc", "Doc", "Dọc")' in a
assert 'Keywords.Default = "Ngang"' in a
assert '(key == "Doc" || key == "Vertical") ? 90.0 : 0.0' in a
assert 'Keywords.Add("Doc", "Vertical", "Vertical")' in a
assert 'Keywords.Add("Ngang", "Horizontal", "Horizontal")' in a
assert 'Keywords.Add("Co", "Co", "Có")' in b and 'Keywords.Add("Khong", "Khong", "Không")' in b
assert 'settings.AutoShadowline ? "Co" : "Khong"' in b
assert 'Keywords.Add("Yes", "Yes", "Yes", false, true)' in b
assert 'Keywords.Add("No", "No", "No", false, true)' in b
print("PASS: Vietnamese keyword prompts, single auto-generated choice list, keyboard keys and defaults preserved (source only).")
