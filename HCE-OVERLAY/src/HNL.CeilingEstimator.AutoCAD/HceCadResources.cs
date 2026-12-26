using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

namespace HNL.CeilingEstimator.AutoCAD
{
    /// <summary>Optional CAD resource creation. No existing symbol mutation. No Core involvement.</summary>
    internal static class HceCadResources
    {
        // Blank is backward-compatible; explicitly selected layer must be usable.
        internal static ObjectId ResolveOutputLayer(Database database, Transaction tr,string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return ObjectId.Null;
            var layers=(LayerTable)tr.GetObject(database.LayerTableId,OpenMode.ForRead);
            if(!layers.Has(name))throw new InvalidOperationException("HCE không tìm thấy Layer đã chọn: "+name);
            var layer=(LayerTableRecord)tr.GetObject(layers[name],OpenMode.ForRead);
            if(layer.IsDependent||layer.IsLocked||layer.IsFrozen||layer.IsOff)
                throw new InvalidOperationException("Layer HCE phải bật, không khóa, không đóng băng, không phụ thuộc Xref: "+name);
            return layers[name];
        }

        internal static void CreateFromSelectedBases()
        {
            var doc=Application.DocumentManager.MdiActiveDocument;
            if(doc==null)return;
            if(HcePaletteService.IsCalculating||HceLegacyProfiles.IsQueued(doc.Database)){doc.Editor.WriteMessage("\nHNL Tool - HCE đang tính; chưa tạo tài nguyên.");return;}
            var database=doc.Database;var editor=doc.Editor;
            var selected=HceLegacyProfiles.For(database).Clone();
            string Base(string x,string fallback)=>string.IsNullOrWhiteSpace(x)?fallback:x;
            try {
                var prompt=new PromptKeywordOptions("\nHNL Tool - Tạo CHỈ các mục còn thiếu trong DWG "+doc.Name+
                    ": "+HceResourceNames.LabelLayer+" (từ "+Base(selected.LabelLayer,"Layer hiện hành")+"), "+
                    HceResourceNames.TableLayer+" (từ "+Base(selected.TableLayer,"Layer hiện hành")+"), "+
                    HceResourceNames.TextStyle+" (từ "+Base(selected.TableTextStyle,"CTEXTSTYLE")+"), "+
                    HceResourceNames.TableStyle+" (từ "+Base(selected.CadTableStyle,"CTABLESTYLE")+"). "+
                    "Giữ nguyên mọi tên trùng và không tự chọn kiểu mới; không đổi Layer/Style hiện hành, không thêm DimStyle vì HCE không vẽ Dim. ");
                prompt.Keywords.Add("Create","Tao","Tạo");
                prompt.Keywords.Add("Cancel","Huy","Hủy");
                prompt.AllowNone=true;
                var answer=editor.GetKeywords(prompt);
                if(answer.Status!=PromptStatus.OK||answer.StringResult!="Create")return;
                if(Application.DocumentManager.MdiActiveDocument!=doc||doc.Database.UnmanagedObject!=database.UnmanagedObject)
                    throw new InvalidOperationException("DWG đã đổi; hủy tạo tài nguyên.");
                var created=new List<string>();var existing=new List<string>();
                using(var tr=database.TransactionManager.StartTransaction())
                {
                    var layers=(LayerTable)tr.GetObject(database.LayerTableId,OpenMode.ForRead);
                    CreateLayer(database,tr,layers,HceResourceNames.LabelLayer,selected.LabelLayer,created,existing);
                    CreateLayer(database,tr,layers,HceResourceNames.TableLayer,selected.TableLayer,created,existing);

                    var fonts=(TextStyleTable)tr.GetObject(database.TextStyleTableId,OpenMode.ForRead);
                    if(fonts.Has(HceResourceNames.TextStyle))existing.Add(HceResourceNames.TextStyle);
                    else {
                        var baseId=database.Textstyle;
                        if(!string.IsNullOrWhiteSpace(selected.TableTextStyle)){
                            if(!fonts.Has(selected.TableTextStyle))throw new InvalidOperationException("TextStyle nguồn không còn: "+selected.TableTextStyle);
                            baseId=fonts[selected.TableTextStyle];
                        }
                        var original=(TextStyleTableRecord)tr.GetObject(baseId,OpenMode.ForRead);
                        if(original.IsDependent)throw new InvalidOperationException("Không sao chép TextStyle phụ thuộc Xref.");
                        // Clone selected complete native record: preserve fonts/BigFont/fixed height/width/oblique.
                        using(var copy=original.Clone() as TextStyleTableRecord ?? throw new InvalidOperationException("Không sao chép được TextStyle nguồn.")){
                            if(!copy.ObjectId.IsNull)throw new InvalidOperationException("Bản sao TextStyle vẫn thuộc DWG.");
                            copy.Name=HceResourceNames.TextStyle;
                            fonts.UpgradeOpen();fonts.Add(copy);tr.AddNewlyCreatedDBObject(copy,true);
                            created.Add(HceResourceNames.TextStyle);
                        }
                    }

                    var styles=(DBDictionary)tr.GetObject(database.TableStyleDictionaryId,OpenMode.ForRead);
                    if(styles.Contains(HceResourceNames.TableStyle))existing.Add(HceResourceNames.TableStyle);
                    else {
                        var baseId=database.Tablestyle;
                        if(!string.IsNullOrWhiteSpace(selected.CadTableStyle)){
                            if(!styles.Contains(selected.CadTableStyle))throw new InvalidOperationException("TableStyle nguồn không còn: "+selected.CadTableStyle);
                            baseId=styles.GetAt(selected.CadTableStyle);
                        }
                        var original=(TableStyle)tr.GetObject(baseId,OpenMode.ForRead);
                        // Native cloned TableStyle preserves cell styles and formatting. Never approximate via new defaults.
                        using(var copy=original.Clone() as TableStyle ?? throw new InvalidOperationException("Không sao chép được TableStyle nguồn.")){
                            if(!copy.ObjectId.IsNull)throw new InvalidOperationException("Bản sao TableStyle vẫn thuộc DWG.");
                            var id=copy.PostTableStyleToDatabase(database,HceResourceNames.TableStyle);
                            if(id.IsNull)throw new InvalidOperationException("Không đăng ký được TableStyle HNL.");
                            tr.AddNewlyCreatedDBObject(copy,true);created.Add(HceResourceNames.TableStyle);
                        }
                    }
                    tr.Commit();
                }
                editor.WriteMessage("\nHNL Tool - Tài nguyên mới: "+(created.Count==0?"không có":string.Join(", ",created))+
                    ". Giữ nguyên tồn tại: "+(existing.Count==0?"không có":string.Join(", ",existing))+
                    ". Chọn tài nguyên muốn dùng tại HCE; bảng/mã cũ giữ nguyên.");
                HcePaletteService.RefreshResourcesAfterCommand();
            }
            catch(System.Exception ex){editor.WriteMessage("\nHNL Tool - Hủy tạo tài nguyên HCE: "+ex.Message);}
        }

        private static void CreateLayer(Database db,Transaction tr,LayerTable layers,string target,string source,List<string> created,List<string> existing)
        {
            if(layers.Has(target)){existing.Add(target);return;}
            var baseId=string.IsNullOrWhiteSpace(source)?db.Clayer:ResolveOutputLayer(db,tr,source);
            var origin=(LayerTableRecord)tr.GetObject(baseId,OpenMode.ForRead);
            if(origin.IsDependent)throw new InvalidOperationException("Không sao chép Layer phụ thuộc Xref.");
            using(var copy=new LayerTableRecord{
                Name=target, Color=origin.Color, LinetypeObjectId=origin.LinetypeObjectId,
                LineWeight=origin.LineWeight, IsPlottable=origin.IsPlottable
            }){
                if(!layers.IsWriteEnabled)layers.UpgradeOpen();
                layers.Add(copy);tr.AddNewlyCreatedDBObject(copy,true);created.Add(target);
            }
        }
    }
}
