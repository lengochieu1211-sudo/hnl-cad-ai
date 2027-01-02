from pathlib import Path
from xml.etree import ElementTree as ET
import sys, hashlib
root=Path(sys.argv[1]); stamp=sys.argv[2]; native=len(sys.argv)>3 and sys.argv[3]=="native"; title="HNL Geometry Properties Pro C# NATIVE TEST" if native else "HNL Geometry Properties Pro TEST"
dest=root/'artifacts'/'manifests'; dest.mkdir(parents=True,exist_ok=True)
for a in ('8','10'):
 for b in ('8','10'):
  app=ET.Element('ApplicationPackage',SchemaVersion='1.0',AppVersion='0.1.64',ProductCode='{F041FA9B-7C10-4B4C-B7E6-2579C37DD604}',UpgradeCode='{8821B0C1-379B-45CB-BAC4-A5B71E746E9E}',Name=title)
  ET.SubElement(app,'CompanyDetails',Name='HNL Tool')
  for flavor,lo,hi in [('2013-2014','R19.0','R19.1'),('2015-2016','R20.0','R20.1'),('2017','R21.0','R21.0'),('2018','R22.0','R22.0'),('2019-2020','R23.0','R23.1'),('2021-2024','R24.0','R24.3'),('2025-net'+a,'R25.0','R25.0'),('2026-net'+b,'R25.1','R25.1'),('2027','R26.0','R26.0')]:
   components=ET.SubElement(app,'Components',Description='HGP '+flavor)
   ET.SubElement(components,'RuntimeRequirements',OS='Win64',Platform='AutoCAD*',SeriesMin=lo,SeriesMax=hi)
   entry=ET.SubElement(components,'ComponentEntry',AppName='HNL.HGP.'+flavor,Version='0.1.64',ModuleName='./Contents/'+flavor+'/HNL.HGP.AutoCAD.dll',AppDescription=title+' • '+stamp,LoadOnCommandInvocation='True')
   if native: entry.set('LoadOnAutoCADStartup','True')
   cmds=ET.SubElement(entry,'Commands',GroupName='HNL.HGP.Commands')
   for command in ["HGP","HGP_DIAG","HGP_TKT","HGP_CFE","HGP_CFA","HGP_CFL","HGP_CFB","HGP_CFS","HGP_CFM","HGP_APFIELD","HGP_HNLATTSEL","HGP_BASD","HGP_BASC","HGP_BAS","HGP_HNLSEL","HGP_LFM","HGP_LF","HGP_AFM","HGP_AF","HGP_BF","HGP_OFT","HGP_FIELDOBJECTS","HGP_NATIVE_FIELDOBJECTS","HGP_NATIVE_AF","HGP_NATIVE_AFM","HGP_NATIVE_LF","HGP_NATIVE_LFM","HGP_NATIVE_BF","HGP_NATIVE_BAS","HGP_NATIVE_HNLATTSEL","HGP_NATIVE_HNLSEL","HGP_NATIVE_BASD","HGP_NATIVE_BASC","HGP_NATIVE_TKT","HGP_NATIVE_CFM","HGP_NATIVE_APFIELD","HGP_NATIVE_CFE","HGP_NATIVE_CFA","HGP_NATIVE_CFL","HGP_NATIVE_CFB","HGP_NATIVE_CFS","HGP_NATIVE_OFT","HGP_NATIVE_CFE_PREVIEW","HGP_NATIVE_EXCEL"]:
    ET.SubElement(cmds,'Command',Global=command,Local=command)
   assert (root/'artifacts'/'bridges'/flavor/'HNL.HGP.AutoCAD.dll').is_file(), flavor
  ET.indent(app,space='  ')
  ET.ElementTree(app).write(dest/('PackageContents-'+a+'-'+b+'.xml'),encoding='utf-8',xml_declaration=True)

# Build-time hashes compiled into the installer (not an editable on-device hash list).
def digest(path): return hashlib.sha256(path.read_bytes()).hexdigest()
verify=["procedure VerifyInstalledPayload;", "begin"]
for a,b,func in [('8','8','Is88'),('10','8','Is108'),('8','10','Is810'),('10','10','Is1010')]:
 verify.append(f"  if {func} then VerifyInstalledFile(ExpandConstant('{{app}}\\PackageContents.xml'),'{digest(dest/('PackageContents-'+a+'-'+b+'.xml'))}');")
flavors=['2013-2014','2015-2016','2017','2018','2019-2020','2021-2024','2025-net8','2025-net10','2026-net8','2026-net10','2027']
for flavor in flavors:
 dll=root/'artifacts'/'bridges'/flavor/'HNL.HGP.AutoCAD.dll'
 verify.append(f"  VerifyInstalledFile(ExpandConstant('{{app}}\\Contents\\{flavor}\\HNL.HGP.AutoCAD.dll'),'{digest(dll)}');")
verify.append("end;")
(root/'artifacts'/'installer-verify.iss').write_text('\n'.join(verify)+'\n',encoding='ascii')
