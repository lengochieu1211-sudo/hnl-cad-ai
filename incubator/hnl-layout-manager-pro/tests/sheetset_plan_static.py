from pathlib import Path
import re
root=Path(__file__).resolve().parents[1]
core=(root/'src/Core.cs').read_text(encoding="utf-8")
panel=(root/'src/Panel.cs').read_text(encoding="utf-8")
s=core[core.index('internal sealed class SheetSetItem'):]
p=panel[panel.index('internal static class SheetSetNativeProbe'):]
assert 'new UTF8Encoding(false,true)' in s and '16*1024*1024' in s
assert 'nativeVerified",false' in s and 'PreviewOnly' in s
assert 'File.Move(temp,final)' in s and 'FileMode.CreateNew' in s and 'FileHash(DstPath)!=DstSha' in s
assert not any(x in s for x in ('LockDb(', 'UnlockDb(', 'SetNumber(', 'SetTitle(', 'File.Replace(', 'File.Copy(DstPath'))
assert 'LoadTypeLibEx(exact[0],2,out lib)' in p and 'GetDocumentation' in p and 'AcSmComponents"+major' in p
assert not any(x in p for x in ('Activator.CreateInstance','TypeLibConverter','RegAsm','OpenDatabase','LockDb','UnlockDb'))
assert 'case "sheetSetPlan": OpenSheetSetPlan()' in panel and 'case "sheetSetProbe":' in panel
assert 'AddAction(6,"sheetSetPlan"' in panel and 'AddAction(6,"sheetSetProbe"' in panel and 'new UiButton[11]' in panel
assert (root/'src/Core.cs').read_bytes()==(root/'installer/payload/Core.cs').read_bytes()
assert (root/'src/Panel.cs').read_bytes()==(root/'installer/payload/Panel.cs').read_bytes()
print('PASS: Sheet Set dedicated group, UTF-8 bounds, duplicate/fingerprint checks, preview-only XML create-only, nonactivating exact TLB probe; runtime pending')
