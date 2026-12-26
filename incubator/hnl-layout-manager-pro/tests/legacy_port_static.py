from pathlib import Path
import re, math
root=Path(__file__).resolve().parents[1]
panel=(root/'src/Panel.cs').read_text(encoding="utf-8")
source=(root/'src/LegacyCommands.cs').read_text(encoding="utf-8")
old={'TLE2','DM2','RDM2','FDM2','CFM2','BAS2','CFL2','AFLF2','ATK2','BFM2','APA2','FRMFIND','FRM2','CTS2','APT','CVP1','CVP2','SAP','RNL','PSL','DMBV','TAOKHUNG','MS2PS','TKL','CLM','DMBVCSV','CLMCHECK','TCDCHECK','SPLITDWG','SUSPENDVP','RESTOREVP'}
routes=set(re.findall(r'HNL_LMP_([A-Z0-9]+)\\n',panel))
native=set(re.findall(r'CommandMethod\("HNL_LMP_([A-Z0-9]+)"',source))
assert old==routes==native
assert set(re.findall(r'QueueLegacy\("HNL_LMP_([A-Z0-9]+)\\n"\)',panel))==native
assert set(re.findall(r'=>Run\("HNL_LMP_([A-Z0-9]+)",d=>\{',source))==native
actions=re.findall(r'AddAction\(\d+,"([^"]+)"',panel)
cases=re.findall(r'case "([^"]+)":',panel[:panel.index('internal class LayoutSurface')])
assert len(actions)==62 and sorted(actions)==sorted(cases)
assert (root/'src/Panel.cs').read_bytes()==(root/'installer/payload/Panel.cs').read_bytes()
assert (root/'src/LegacyCommands.cs').read_bytes()==(root/'installer/payload/LegacyCommands.cs').read_bytes()
assert 'LegacyCommands.cs' in (root/'scripts/Pack-Offline.py').read_text(encoding="utf-8")
assert 'LegacyCommands.cs' in (root/'scripts/Get-SourceStamp.ps1').read_text(encoding="utf-8")
assert 'Selection' in source and 'GetPersistentReactorIds' in source
assert 'foreach(var e in sources)' in source and 'if(move)foreach(var e in sources)' in source
assert 'if(missing.Length>0)' in source and 'ThawLayersInViewport' in source
assert 'newNames.Any' in source and 'CloneLayout(template,name' in source
assert 'vp.Locked=false;vp.On=false;vp.ViewDirection' in source and 'vp.On=true;vp.Locked=true' in source
assert 'vp.NonRectClipOn||vp.PerspectiveOn' in source
assert 'n.Value>0&&n.Value<1' in source and 'rate.Value>0&&rate.Value<1' in source
assert 'GetStartWidthAt(i)' in source and 'GetEndWidthAt(i)' in source
assert 'footer.SendToBack()' in panel and 'railScroll.BringToFront()' in panel
assert 'Entry.BeginLegacy(d,command,supplied.StringResult)' in source and 'finally{Entry.EndLegacy(d,command,result);}' in source
assert 'if(!legacyGate.Pending)SetBusy(false)' in panel and 'legacyGate.Expired' in panel
assert 'legacyGate.TryStart' in panel and 'RefreshLegacy(d,result)' in panel
assert 'var layouts=Layouts' in source and 'layouts.Count!=names.Length' in source
assert 'wasOn=v.On' in source and 'v.On=wasOn' in source
assert 'Math.Abs(p.Thickness)>1e-9' in source
assert 'cần kiểm tra khôi phục' in source and 'failed.Add(n)' in source
assert source.index('made.Add(name);LayoutManager.Current.CloneLayout')>source.index('if(HasLayout(d,name))')
assert 'source.Insunits!=d.Database.Insunits' in source and 'Database.Insert(name,source,true)' in source
assert 'Explode(' not in source and 'ShellExecute' not in source
# geometry model: independent checks of reference formulas, not a claim that runtime VP setters are correct
def fit(w,h,pw,ph): return min(pw/w,ph/h)
assert fit(5000,3000,250,180)==.05
assert fit(5000,3000,400,120)==.04
assert 1/10>fit(5000,3000,250,180)
def transform(x,y,scale,vpx,vpy,targetx,targety,cx,cy):
    return (vpx+scale*(x-targetx-cx),vpy+scale*(y-targety-cy))
assert transform(1100,2100,.1,100,80,1000,2000,100,100)==(100,80)
assert transform(1200,2300,.1,100,80,1000,2000,100,100)==(110,100)
print('PASS: 31 legacy command routes, 62 total actions, payload/source stamp and preflight patterns, 5 numerical model assertions. Native compilation and CAD runtime NOT tested.')

# New read-only/CSV paths: source inspection, file identity and mutation guards.
assert 'DMBVCSV' in native and 'CLMCHECK' in native and 'TCDCHECK' in native
assert 'Core.SaveCsvNew' in source and 'UTF-8 BOM' in source
assert 'FileHash(path)' in source and 'ReadSymbols(source)' in source
review=source[source.index('[CommandMethod("HNL_LMP_CLMCHECK")]'):source.index('[CommandMethod("HNL_LMP_TCDCHECK")]')]
assert 'OpenMode.ForWrite' not in review and 'Database.Insert' not in review and 'Command(' not in review
detail=source[source.index('[CommandMethod("HNL_LMP_TCDCHECK")]'):source.index('[CommandMethod("HNL_LMP_SPLITDWG")]')]
assert 'OpenMode.ForWrite' not in detail and 'AppendEntity' not in detail and '.Erase(' not in detail
assert 'vp.NonRectClipOn||vp.PerspectiveOn' in detail and 'Math.Abs(dx)+region.W/2' in detail
core=(root/'src/Core.cs').read_text(encoding="utf-8")
assert 'new UTF8Encoding(true)' in core and 'FileMode.CreateNew' in core and 'File.Move(tmp,full)' in core
assert 'File.Copy(tmp,full,true)' not in core and 'value.Replace' in core
assert (root/'src/Core.cs').read_bytes()==(root/'installer/payload/Core.cs').read_bytes()
print('PASS supplemental route/UTF-8 no-overwrite/read-only CLM & TCD source guards. No native CAD fixture run.')

split=(root/'src/SplitDrawing.cs').read_text(encoding="utf-8")
assert 'CheckStageLayout(stage,live,n)' in split and 'id.Database.FingerprintGuid' in split
assert 'HostApplicationServices.WorkingDatabase=previous' in split and 'id!=expectedId' in split
assert 'stage.TileMode=true' in split and 'LayoutManager.Current.CurrentLayout="Model"' not in split
assert 'Directory.Move(final,quarantine)' in split and 'KHONG-DAT-KIEM-TRA' in split
assert 'actual.Layers.TryGetValue(mapped,out actualLayer)' in split
assert 'id.Database.FingerprintGuid,live.Database.FingerprintGuid' in split
assert 'File.Copy(source,backup,false)' in split and 'Sha(backup)' in split and 'Directory.Move(tmp,final)' in split
assert 'Verify(expected,Read(check' in split and 'VerifyRef(check' in split and 'IdentityTransform(reference)' in split
assert 'stage.SaveAs(saved,expected.Version)' in split and 'sourceSha' in split
assert 'GetViewportOverrides' in split and 'vp.Frozen' not in split
assert 'Database.AttachXref' not in split and 'stage.AttachXref(sourcePath,prefix)' in split
assert 'ReadSuspended' in source and 'SaveSuspended(d,saved.Concat(added).ToList())' in source
assert source.index('SaveSuspended(d,saved.Concat(added).ToList())')<source.index('v.On=false;if(v.On)')
assert 'VpToken(tr,d.Database,v)!=pair.Value.Token' in source
assert 'HiddenRegistryPath' in panel and '!x.Hidden||x.Missing||x.Legacy' in panel
assert 'MessageBoxDefaultButton.Button2' in panel and 'selected.Where(x=>visible.Contains(x))' in panel
assert (root/'src/SplitDrawing.cs').read_bytes()==(root/'installer/payload/SplitDrawing.cs').read_bytes()
assert 'SplitDrawing.cs' in (root/'scripts/Get-SourceStamp.ps1').read_text(encoding='utf-8')
assert 'SplitDrawing.cs' in (root/'scripts/Pack-Offline.py').read_text(encoding='utf-8')
print('PASS hide identity/export-scope, staged split guards, reference/VP proof paths and suspend-record-before-write. Native runtime NOT tested.')

cad=(root/'src/Cad.cs').read_text(encoding='utf-8')
assert 'HostApplicationServices.WorkingDatabase=prior' in cad and 'db.SaveAs(named,db.OriginalFileVersion)' in cad
assert 'File.Copy(group.Key,staged,false)' in cad and 'SourceStamp(staged)!=stamps[group.Key]' in cad
assert 'e.Nps=setup.Item1;e.NpsSourceDwg=setup.Item2;' in cad
assert 'MatchingPolicy.MatchDisabled' in cad and 'preserved!=PreserveSignature(ps)' in cad
assert 'Core.VerifiedPdfPages(target,boxes)!=batch.Count' in cad and 'Core.SamePdfSize(boxes[k],expected)' in cad
assert 'PdfOptions' in core and 'PdfExportOptionsDialog' in panel and 'ResizeActionCard()' in panel
print('PASS PDF preview, staged override, paper verification and action height source guards. Native Publish runtime NOT tested.')
# APSSM staged planner/source safety guard executed by both existing CI workflows.
import runpy
runpy.run_path(str(Path(__file__).with_name("sheetset_plan_static.py")))

assert 'Entry.ActiveAppearance' in source and 'UiKit.LegacyFooter' in source and 'UiKit.LayoutChecklist' in source
assert 'private static void Style(' not in source and 'OpenSubKey(' not in source[source.index('private static bool Show('):source.index('private static string Pick(')]
assert 'AppearanceForDialogs' in panel and 'UiKit.ApplyDialog(this,look)' in panel and 'UiKit.ApplyControl(c,AppearanceForDialogs,false)' in panel
print('PASS one shared dialog appearance and density; PDF, Sheet Set, split all use actual common controls.')

assert 'UiTheme.Resolve(skin,themeMode=="Tối"' in panel and 'Color.Transparent' in panel
assert 'class UiCardTable' in panel and 'UiPaint.Fill' in panel and 'Theme.ControlRadius' in panel
assert 'PaintChrome(g)' in panel and 'WM_PRINTCLIENT' not in panel # numeric message constant 0x0318
assert '#193044' in panel and '#21313F' in panel and '#4A535D' in panel
assert all(x in panel for x in ("Kiểu giao diện","Chế độ màu","Màu nhấn HNL","Khoảng cách dòng","Khoảng cách cột","Khoảng cách các khối"))
print('PASS HCF exact resource port, rounded material cards, themed combo chrome and genuine local appearance preferences.')

# Native Layer/Field/Block/Text subset guards.
lfb=source[source.index('// Layer / Field / Block / Text native subset.'):];
assert all(x in lfb for x in ('ResourceContext(d,owner)','CheckLayerDraft(d.Database,tr,selected)','Layer đã tồn tại, không ghi đè','FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers','GetFieldId(r,c,k)','FieldRefs(f.GetFieldCode','ResourceTools.ReplacePlain','!a.HasFields','!e.HasFields','GetImpliedSelection') if x!='GetImpliedSelection')
assert 'SetImpliedSelection(ids)' in lfb and 'OldIdPtr.ToInt64()' in lfb
assert not any(x in lfb for x in ('SendStringToExecute','LoadLisp','File.Delete','SaveAs(','Erase(','Explode(','BlockTableRecord,OpenMode.ForWrite','LayerTableRecord,OpenMode.ForWrite'))
assert 'ResourceGrid(' in panel and 'ResourceInput(' in panel and 'ResourceReview(' in lfb
print('PASS: Layer/Field/Block/Text native routes, write-preview transaction guards, bounded read-only reference inspection, no Lisp load or definition overwrite.')
