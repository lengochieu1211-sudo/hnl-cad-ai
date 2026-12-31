from pathlib import Path
r=Path(__file__).resolve().parents[1]/"src"/"HNL.CeilingEstimator.AutoCAD"
cad=(r/"HceCadResources.cs").read_text(encoding="utf-8")
ui=(r/"HcePaletteUi.cs").read_text(encoding="utf-8")
profile=(r/"HceLegacyProfile.cs").read_text(encoding="utf-8")
cmd=(r/"Commands.cs").read_text(encoding="utf-8")
checks=[
("canonical symbol names",all(x in profile for x in ("HNL_HCE_LABEL","HNL_HCE_TABLE","HNL_TEXT","HNL_TABLE"))),
("no unused DimStyle creation", "new DimStyleTableRecord" not in cad and "DimStyleTable.Add" not in cad),
("output defaults unchanged", 'public string LabelLayer = string.Empty;' in profile and 'public string TableLayer = string.Empty;' in profile),
("explicit layer only", 'if (string.IsNullOrWhiteSpace(name)) return ObjectId.Null;' in cad and 'if (!layerId.IsNull) label.LayerId = layerId;' in cmd and 'if (!tableLayerId.IsNull) table.LayerId=tableLayerId;' in cmd),
("confirm and active document guard", 'editor.GetKeywords(prompt)' in cad and 'answer.StringResult!="Create"' in cad and 'Application.DocumentManager.MdiActiveDocument!=doc' in cad),
("no overwrite existing symbols",all(x in cad for x in ('if(layers.Has(target)){existing.Add(target);return;}','if(fonts.Has(HceResourceNames.TextStyle))existing.Add','if(styles.Contains(HceResourceNames.TableStyle))existing.Add'))),
("clone source formats", 'original.Clone() as TextStyleTableRecord' in cad and 'original.Clone() as TableStyle' in cad and 'PostTableStyleToDatabase' in cad),
("native transaction new records only",cad.count('tr.AddNewlyCreatedDBObject')==3 and 'tr.Commit();' in cad and 'LayerId=' not in cad),
("no database current-style write",all(x not in cad for x in ('database.Clayer=','database.Textstyle=','database.Tablestyle=','SetSystemVariable','Erase('))),
("new output layer validation",all(x in cad for x in ('layer.IsDependent','layer.IsLocked','layer.IsFrozen','layer.IsOff'))),
("selected layer snapshot and outdated",all(x in ui for x in ('candidate.LabelLayer=','candidate.TableLayer=','profile.LabelLayer=candidate.LabelLayer','profile.TableLayer=candidate.TableLayer','settings.LabelLayer','settings.TableLayer','settings.TableTextStyle','settings.CadTableStyle'))),
("no resource creation on UI readback", 'private void RefreshOutputLayers' in ui and 'CommandButton("Tạo tài nguyên HNL","HCESTYLE",false)' not in ui and 'CommandMethod("HCESTYLE", CommandFlags.Modal)' in cmd),
]
for n,passed in checks:print(("PASS" if passed else "FAIL")+" "+n)
assert all(p for _,p in checks)
print(f"{len(checks)}/{len(checks)} source contract checks; native CAD database execution not tested.")
