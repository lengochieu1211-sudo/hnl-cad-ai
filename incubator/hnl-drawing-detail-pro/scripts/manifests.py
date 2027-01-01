from pathlib import Path
from xml.etree import ElementTree as ET
import sys
root=Path(sys.argv[1]); stamp=sys.argv[2]
dest=root/'artifacts'/'manifests'; dest.mkdir(parents=True,exist_ok=True)
for a in ('8','10'):
 for b in ('8','10'):
  app=ET.Element('ApplicationPackage',SchemaVersion='1.0',AppVersion='0.1.3',ProductCode='{9DB5847D-CB5B-4F93-A064-672A920C2021}',UpgradeCode='{190B35AA-2BF9-404D-ADE6-24310A456D1C}',Name='HNL Drawing Detail Pro TEST')
  ET.SubElement(app,'CompanyDetails',Name='HNL Tool')
  for flavor,lo,hi in [('2013-2014','R19.0','R19.1'),('2015-2016','R20.0','R20.1'),('2017','R21.0','R21.0'),('2018','R22.0','R22.0'),('2019-2020','R23.0','R23.1'),('2021-2024','R24.0','R24.3'),('2025-net'+a,'R25.0','R25.0'),('2026-net'+b,'R25.1','R25.1'),('2027','R26.0','R26.0')]:
   components=ET.SubElement(app,'Components',Description='HDP '+flavor)
   ET.SubElement(components,'RuntimeRequirements',OS='Win64',Platform='AutoCAD*',SeriesMin=lo,SeriesMax=hi)
   entry=ET.SubElement(components,'ComponentEntry',AppName='HNL.HDP.'+flavor,Version='0.1.3',ModuleName='./Contents/'+flavor+'/HNL.HDP.AutoCAD.dll',AppDescription='HNL Drawing Detail Pro TEST • '+stamp,LoadOnCommandInvocation='True')
   cmds=ET.SubElement(entry,'Commands',GroupName='HNL.HDP.Commands')
   ET.SubElement(cmds,'Command',Global='HDP',Local='HDP')
   assert (root/'artifacts'/'bridges'/flavor/'HNL.HDP.AutoCAD.dll').is_file(), flavor
  ET.indent(app,space='  ')
  ET.ElementTree(app).write(dest/('PackageContents-'+a+'-'+b+'.xml'),encoding='utf-8',xml_declaration=True)
