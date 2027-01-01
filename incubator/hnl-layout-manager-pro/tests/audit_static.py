"""Static and independent model checks, NOT C# compilation or AutoCAD tests."""
from pathlib import Path
import csv, re, hashlib, xml.etree.ElementTree as ET
root=Path(__file__).resolve().parents[1]
passed=[]
def check(name,expr):
    assert expr,name
    passed.append(name); print('PASS | '+name)
files={x.stem:x.read_text(encoding='utf-8') for x in (root/'src').glob('*.cs')}
# Strip ordinary strings, chars and comments before checking pairs; not a parser.
for name,s in files.items():
    stripped=re.sub(r'//[^\n]*|/\*.*?\*/|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'','',s,flags=re.S)
    stack=[]; pairs={')':'(',']':'[','}':'{'}; good=True
    for c in stripped:
        if c in '([{':stack.append(c)
        elif c in pairs:
            if not stack or stack.pop()!=pairs[c]:good=False;break
    check(name+' balanced delimiters',good and not stack)
panel,cad,core=files['Panel'],files['Cad'],files['Core']
check('LTO and LMP alias + internal publish dispatch', re.findall(r'\[CommandMethod\("([^"]+)"',panel)==['HNL_LTO_PUBLISH_INTERNAL','LMP','LTO'] and 'CommandFlags.NoHistory' in panel)
check('native modeless PaletteSet', 'new PaletteSet(' in panel and 'palette.Add(' in panel and 'palette.Visible=true' in panel)
check('Idle dispatch rejects wrong/busy document','doc!=Cad.Active||!Core.Cmp.Equals(queuedPath,Cad.DocPath(doc))||!doc.Editor.IsQuiescent' in panel)
check('document lock for active actions','using(d.LockDocument())a(d)' in panel)
check('document close forgets display backup','Cad.Forget(e.Document.Database)' in panel)
check('document switch refresh guarded','!projectMode&&Cad.Active!=null' in panel)
check('no DCL modal dashboard','new Form(' not in panel[panel.index('internal class LayoutSurface'):] and 'ShowModalDialog' not in panel[panel.index('internal class LayoutSurface'):])
check('hidden selection confirmation','Layout ẩn riêng' in panel and 'chỉ xuất Layout đang hiện' in panel and 'MessageBoxButtons.YesNoCancel' in panel)
check('backup external profile changes protected','!Same(old,rec.Last)' in cad and '!Same(old,p.Value.Last)' in cad)
check('CAD geometry not created or erased',not any(x in cad+panel for x in ['AppendEntity(','Erase(','DeleteLayout(','RenameLayout(']))
check('plot styles update only', 'l.ShowPlotStyles=false' in cad and 'l.ShowPlotStyles=true' in cad)
check('benchmark restores original tab','finally { if(!Core.Cmp.Equals(LayoutManager.Current.CurrentLayout,original))' in cad)
check('closed DWG read-only path','FileOpenMode.OpenForReadAndAllShare' in cad and cad.count('SaveAs(')==1 and 'db.SaveAs(named,db.OriginalFileVersion)' in cad and 'File.Copy(group.Key,staged,false)' in cad)
check('export validates current setup','Core.SameSetup(s,n)' in cad)
check('export rejects unsaved DWG','GetSystemVariable("DBMOD")' in cad and 'IsSavedPath(path)' in cad)
check('PC3/CTB inventory audit','GetPlotDeviceList()' in cad and 'GetPlotStyleSheetList()' in cad)
check('mixed PC3 conservative gate','Distinct(Core.Cmp).Count()!=1' in cad)
check('publish foreground restored','finally{ A.SetSystemVariable("BACKGROUNDPLOT",old); }' in cad)
check('unique output job','Guid.NewGuid()' in cad and 'File.Exists(target)' in cad)
check('PDF structural page count preflight','Core.VerifiedPdfPages(target,boxes)!=batch.Count' in cad and 'xref/số trang' in cad)
check('no overwrite project','FileMode.CreateNew' in core)
check('XML DTD prohibited','DtdProcessing.Prohibit' in core and 'XmlResolver = null' in core)
check('relative project paths rejected','!Path.IsPathRooted(path)' in core)
check('project refresh does not re-add explicitly removed rows','fresh.Where(x=>!excluded.Contains(x.Key))' in panel)
check('Unicode native C#','Quản lý hồ sơ' in panel)
mat=list(csv.DictReader((root/'compatibility.csv').open()))
check('exact 15 year entries',[int(x['year']) for x in mat]==list(range(2013,2028)))
check('15 distinct release numbers',len({x['series'] for x in mat})==15)
check('2013 and 2014 net40',all(x['framework']=='net40' for x in mat[:2]))
check('2021–2024 net48',all(x['framework']=='net48' for x in mat[8:12]))
check('2025/26 runtime variants',all(x['framework']=='net8.0-windows' and x['updatedFramework']=='net10.0-windows' for x in mat[12:14]))
check('2027 net10',mat[-1]['framework']=='net10.0-windows')
csproj=ET.parse(root/'src/HnlLayout.csproj').getroot()
check('Autodesk refs not copied',all(x.findtext('Private')=='false' for x in csproj.iter('Reference') if x.attrib['Include'].startswith('Ac')))
script=(root/'scripts/Build.ps1').read_text()
check('build gate before manifest',script.index('if($LASTEXITCODE -ne 0)')<script.index('<ApplicationPackage'))
check('manifest exact series','SeriesMin="$series" SeriesMax="$series"' in script)
check('no disabling CAD security',not any(x in script for x in ['SECURELOAD','TRUSTEDPATHS','ExecutionPolicy Bypass']))
check('legacy SHA256 unchanged',hashlib.sha256(next((root/'legacy').glob('*.lsp')).read_bytes()).hexdigest()=='2d9ccbf11517223b1809a11e7d9b7f59703198be09cf9dddf0cc781e0464e72f')
# Independent behavioral model of queue merge/filter. Does not execute C#.
old=[(i,i%3!=0) for i in range(32,0,-1)];fresh=list(range(2,34));allset=set(fresh);nextrows=[]
for i,b in old:
    if i in allset: nextrows.append((i,b));allset.remove(i)
for i in fresh:
    if i in allset: nextrows.append((i,not old));allset.remove(i)
check('model 32 rows after refresh',len(nextrows)==32)
check('model reverse order retained',nextrows[:31]==old[:31])
check('model new row unselected',nextrows[-1]==(33,False))
check('model deletion gone',all(i!=1 for i,b in nextrows))
visible={i for i,b in nextrows if i%2==0};updated=[(i,False if i in visible else b) for i,b in nextrows]
check('model filter preserves hidden choices',all(b==dict(nextrows)[i] for i,b in updated if i not in visible))
check('model visible deselect',all(not b for i,b in updated if i in visible))
check('model hidden selected detected',any(b and i not in visible for i,b in updated))
check('default metadata-only scan', 'private bool countViewports;' in panel and 'Cad.Scan(d.Database,Cad.DocPath(d),countViewports)' in panel)
check('viewport scan explicit opt-in', 'countViewports=true;try{RefreshAll();}finally{countViewports=false;}' in panel)
check('open direct layout dictionary', 'dict.GetAt(sheet.Name)' in cad and 'Cad.OpenSheet(x,s)' in panel)
check('same layout does not switch again', 'if(!Core.Cmp.Equals(LayoutManager.Current.CurrentLayout,sheet.Name))' in cad)
check('refresh keeps focused sheet by key','Core.Cmp.Equals(s.Key,selected.Key)' in panel)
check('publish separate document command', 'QueuePublish(()=>{' in panel and 'Cad.Publish(sel,dest,options.Separate,options,out completed)' in panel and 'HNL_LTO_PUBLISH_INTERNAL' in panel)
check('publish ticket not replayed', 'string.Equals(result.StringResult,publishTicket,StringComparison.Ordinal)' in panel and 'Guid.NewGuid().ToString("N")' in panel)
check('publish context expiration', 'DateTime.UtcNow>publishDeadline' in panel and 'publishDoc!=Cad.Active' in panel)
check('publish validates in regular command context', 'rows=Validate(rows,true,!options.Overrides)' in cad and 'if(commandContext)return Scan' in cad)
check('DSD edit whole config line, not whole file re-encode', 'Core.DisableDsdPrompt(File.ReadAllBytes(dsd))' in cad and 'Buffer.BlockCopy(data' in core and 'count!=1' in core)
check('media validated by device without changing layout', 'new PlotSettings(false)' in cad and 'GetCanonicalMediaNameList(ps)' in cad and 'SetPlotConfigurationName(ps,s.Device,s.Media)' in cad)
check('export checks selected sheets only','CheckDevices(selected)' in cad and 'CheckDevices(fresh.Values)' not in cad)
check('dispose caller-owned PlotConfig', 'using(var cfg=PlotConfigManager.SetCurrentConfig' in cad)
nuget=list(csv.DictReader((root/'scripts/nuget-map.csv').open()))
check('15 official-package targets for 13 years',len(nuget)==15 and {int(x['year']) for x in nuget}==set(range(2015,2028)))
check('NET10 update versions pinned', {(x['year'],x['version']) for x in nuget if x['variant']=='net10'}=={('2025','25.0.2'),('2026','25.1.1')})
check('NuGet package compile path and no auto-copy', 'CadNugetVersion' in (root/'src/HnlLayout.csproj').read_text() and csproj.findtext('.//CopyLocalLockFileAssemblies')=='false')
workflow=(root/'.github/workflows/build.yml').read_text()
check('CI 15 matching matrix entries', {(int(y),v) for y,v in re.findall(r'\{year: (\d+), variant: (\w+)\}',workflow)}=={(int(x['year']),x['variant']) for x in nuget})
check('CI gate requires Core tests first', 'needs: core' in workflow and 'dotnet run --project tests/CoreTests.csproj' in workflow)
check('no runtime success claimed by build scripts', 'Runtime=PENDING' in (root/'scripts/Build-NuGet.ps1').read_text() and 'Runtime=PENDING' in script)
check('2013/14 use local reference path', not any(x['year'] in ('2013','2014') for x in nuget) and 'Build.ps1' in (root/'scripts/Build-Installed.ps1').read_text())
# Independent byte-level behavior model, not execution of the C# implementation.
def model_patch(data,encoding,bom=b''):
    yes='PromptForDwfName=TRUE'.encode(encoding);no='PromptForDwfName=FALSE'.encode(encoding)
    lf='\n'.encode(encoding);cr='\r'.encode(encoding); step=2 if encoding.startswith('utf-16') else 1
    matches=[]
    for i in range(len(bom),len(data),step):
        if i!=len(bom) and not any(i>=len(t) and data[i-len(t):i]==t for t in (cr,lf)):continue
        for token in (yes,no):
            e=i+len(token)
            if data[i:e]==token and (e==len(data) or any(data[e:e+len(t)]==t for t in (cr,lf))):matches.append((i,e))
    if len(matches)!=1:raise ValueError('ambiguous')
    i,e=matches[0];return data[:i]+no+data[e:]
for enc,bom in [('utf-8',b''),('utf-8',b'\xef\xbb\xbf'),('utf-16-le',b'\xff\xfe'),('utf-16-be',b'\xfe\xff'),('cp1252',b'')]:
    a=bom+'DWG=C:\\café.dwg\r\nPromptForDwfName=TRUE\r\nX=1'.encode(enc)
    b=bom+'DWG=C:\\café.dwg\r\nPromptForDwfName=FALSE\r\nX=1'.encode(enc)
    check('model DSD preserves bytes '+enc+str(bool(bom)),model_patch(a,enc,bom)==b and model_patch(b,enc,bom)==b)
for bad in (b'X=1',b'PromptForDwfName=TRUE\nPromptForDwfName=FALSE',b'DWG=PromptForDwfName=TRUE'):
    try:model_patch(bad,'ascii');rejected=False
    except ValueError:rejected=True
    check('model rejects missing/duplicate/non-line DSD option '+str(bad),rejected)
check('HCF appearance themes present', all(x in panel for x in ['Cổ điển','Liquid Glass','Liquid Glass Premium','Titanium Graphite','Frosted Light']))
check('native rail and settings overlay', 'rail.Dock=DockStyle.Right' in panel and 'gear.Dock=DockStyle.Bottom' in panel and 'dashboard.Visible=!value;settings.Visible=value' in panel)
check('collapsible action groups preserve command routing', 'SetCollapsed(!collapsed)' in panel and 'ActionRequested' in panel and 'DispatchAction(string key)' in panel)
check('exact 63 actions mapped to handlers', sorted(re.findall(r'AddAction\(\d+,"([^"]+)"',panel))==sorted(re.findall(r'case "([^"]+)":',panel[:panel.index('internal class LayoutSurface')])))
check('appearance only uses LMP local preferences', 'Software\\HNL Tool\\LayoutManager\\Appearance' in panel and 'Registry.CurrentUser.CreateSubKey(SettingsKey)' in panel)
check('no aliased button clipping region', 'b.Region=' not in panel and 'SmoothingMode.AntiAlias' in panel)
check('installer bootstrap UI source exact', (root/'src/Panel.cs').read_bytes()==(root/'installer/payload/Panel.cs').read_bytes())
check('smoke compiles the same native shell', 'HNL_LAYOUT_UI_SMOKE' in (root/'tests/UiSmoke.csproj').read_text() and '../src/Panel.cs' in (root/'tests/UiSmoke.csproj').read_text())
check('appearance font objects retained across repeated skin switches', 'contentFonts.TryGetValue(fontPct,out ownedFont)' in panel and 'foreach(var f in contentFonts.Values)f.Dispose()' in panel and 'old.Dispose()' not in panel)
check('native dropdown dark content overrides Windows white field', 'internal sealed class UiOption : ComboBox' in panel and 'DrawMode=System.Windows.Forms.DrawMode.OwnerDrawFixed' in panel and 'e.Graphics.FillRectangle(brush,e.Bounds)' in panel)
check('narrow settings title gets full residual width', 'settingsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100))' in panel and 'settingsHeader.ColumnStyles[1].Width=(int)(34*scale)' in panel)
check("PDF companion fixed Program Files path, no shell or CAD mutation", all(x in panel[panel.index("private void OpenPdfManager()"):panel.index("private void OpenSheetSetPlan()")] for x in ["Environment.SpecialFolder.ProgramFiles","PDF Manager TEST","HNL-PDF-Manager.exe","UseShellExecute=false","File.Exists(path)"]) and 'AddAction(2,"pdfManager","Quản lý PDF",true)' in panel)
check("PDF handoff complete-job only and no shell", 'completed=null;var verifiedFiles' in cad and cad.index('verifiedFiles.Add(target)')>cad.index('!File.Exists(log)') and 'completed=verifiedFiles.ToArray()' in cad and 'ClearPdfHandoff();' in panel and 'if(completed!=null&&completed.Length>0)' in panel and 'Core.PdfManagerArguments(lastPublished)' in panel and 'Arguments=args,UseShellExecute=false' in panel)
check("PDF handoff document identity and bounded import arguments", 'ReferenceEquals(lastPublishedDoc,Cad.Active)' in panel and 'if(lastPublishedDoc==d)ClearPdfHandoff()' in panel and 'args.Length+full.Length+3>28000' in core and 'File.Exists(path)' in core)
print(f'\n{len(passed)}/{len(passed)} PASS – static and Python model only. No C# compilation, CI or CAD runtime.')
