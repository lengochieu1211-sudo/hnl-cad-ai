using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal static class NativeFieldAuditCad {
        static bool IsSource(string kind){return new[]{"TEXT","MTEXT","MULTILEADER","INSERT","ACAD_TABLE"}.Contains(kind,StringComparer.OrdinalIgnoreCase);}
        static bool IsGeometry(string kind){return new[]{"LINE","LWPOLYLINE","POLYLINE","MLINE","SPLINE","CIRCLE","ELLIPSE","HATCH","REGION"}.Contains(kind,StringComparer.OrdinalIgnoreCase);}
        static string H(ObjectId id){return id.Handle.ToString();}
        static HashSet<string> Scope(Document doc,int scope,NativeBasCad.Scan ix,HashSet<string> allowed,string prompt){
            if(scope==2)return new HashSet<string>(allowed,StringComparer.Ordinal);
            if(scope==1)return new HashSet<string>(ix.Active.Select(H).Where(allowed.Contains),StringComparer.Ordinal);
            var result=doc.Editor.GetSelection(new PromptSelectionOptions{MessageForAdding=prompt});if(result.Status!=PromptStatus.OK||result.Value==null)return null;
            return new HashSet<string>(result.Value.GetObjectIds().Where(id=>!id.IsNull&&id.IsValid).Select(H).Where(allowed.Contains),StringComparer.Ordinal);
        }
        internal static void Run(Document doc,string entry,bool dark=true){
            var db=doc.Database;var ed=doc.Editor;var w=new FieldAuditWindow(entry,dark);CadApp.ShowModalWindow(w);if(!w.Confirmed||w.Options==null)return;
            if(w.PreviewRepair){NativeRepairPreviewCad.Run(doc,true,dark);return;}
            var o=w.Options;if(!(o.Error||o.Duplicate||o.MissingGeometry||o.MissingBlock||o.Filter)){ed.WriteMessage("\nChưa chọn kiểm tra.");return;}
            bool deep=w.DeepDxf;if(o.InternalDuplicate&&!deep){if(System.Windows.MessageBox.Show("CFA trùng nội bộ cần kiểm đếm Field vật lý qua DXF tạm cục bộ. Bật kiểm tra sâu?","HGP CFA",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)==System.Windows.MessageBoxResult.Yes)deep=true;else{o.InternalDuplicate=false;ed.WriteMessage("\nKhông kiểm tra trùng nội bộ khi chưa đối chiếu DXF.");}}
            DxfFieldGraph graph=deep?NativeDxfSnapshot.Read(doc):null;NativeBasCad.Scan ix;var rows=new List<FieldOwnerRow>();var sourceNames=new HashSet<string>(StringComparer.Ordinal);var geomNames=new HashSet<string>(StringComparer.Ordinal);var blocks=new HashSet<string>(StringComparer.Ordinal);
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                ix=NativeBasCad.Index(db,tr);if(ix.Parent.Count>500000)throw new InvalidOperationException("Bản vẽ quá lớn cho kiểm tra toàn bộ ở C# TEST; dùng lệnh gốc.");
                foreach(var pair in ix.Parent){var e=tr.GetObject(pair.Key,OpenMode.ForRead,false) as Entity;if(e==null)continue;
                    string root=H(pair.Value),id=H(pair.Key),kind=e.GetRXClass().DxfName,name="",tag="",text="";
                    var att=e as AttributeReference;var br=e as BlockReference;if(att!=null){kind="INSERT";tag=att.Tag;text=att.TextString;br=tr.GetObject(pair.Value,OpenMode.ForRead,false) as BlockReference;}
                    if(br!=null){try{var rec=(BlockTableRecord)tr.GetObject(br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord,OpenMode.ForRead);name=rec.Name;}catch{name=br.Name;}blocks.Add(root);}
                    var dbtext=e as DBText;if(dbtext!=null)text=dbtext.TextString;var mt=e as MText;if(mt!=null)text=mt.Text;
                    if(IsGeometry(kind))geomNames.Add(root);
                    AuditFieldState state=AuditFieldState.None;string[] refs=new string[0];
                    if(IsSource(kind)){
                        sourceNames.Add(root);var extra=new List<ObjectId>();bool unsupported=false;
                        var ml=e as MLeader;if(ml!=null){var data=new StringBuilder();try{
                            if(ml.ContentType==ContentType.MTextContent){using(var m=ml.MText){if(m==null)unsupported=true;else{data.Append(m.Text);var fid=m.GetField();if(!fid.IsNull)extra.Add(fid);}}}
                            else if(ml.ContentType==ContentType.BlockContent){var def=tr.GetObject(ml.BlockContentId,OpenMode.ForRead,false) as BlockTableRecord;if(def==null)unsupported=true;else foreach(ObjectId aid in def){var ad=tr.GetObject(aid,OpenMode.ForRead,false) as AttributeDefinition;if(ad==null||ad.Constant)continue;try{using(var at=ml.GetBlockAttribute(aid)){if(at==null){unsupported=true;continue;}data.Append(at.TextString).Append('\n');var fid=at.GetField();if(!fid.IsNull)extra.Add(fid);}}catch{unsupported=true;}}}
                            text=data.ToString();}catch{unsupported=true;}}
                        var tb=e as Table;if(tb!=null){var data=new StringBuilder();try{if((long)tb.Rows.Count*tb.Columns.Count>100000)unsupported=true;else for(int rr=0;rr<tb.Rows.Count;rr++)for(int cc=0;cc<tb.Columns.Count;cc++){var contents=tb.Cells[rr,cc].Contents;foreach(CellContent item in contents){try{var fid=item.FieldId;if(!fid.IsNull)extra.Add(fid);}catch{unsupported=true;}try{if(data.Length<1048576)data.Append(item.TextString).Append('\n');else unsupported=true;}catch{unsupported=true;}}}text=data.ToString();}catch{unsupported=true;}}
                        var read=NativeBasCad.Read(e,ix,tr,extra,false,graph);
                        state=read.HadError?AuditFieldState.Error:(read.Missing>0||read.Failures>0||read.HadSuspect||unsupported)?AuditFieldState.Suspect:read.HasNative?AuditFieldState.Healthy:AuditFieldState.None;
                        refs=read.RawIds.Select(H).ToArray();
                    }
                    rows.Add(new FieldOwnerRow(id,root,kind,name,tag,text,ix.Active.Contains(pair.Value)?"active":"outside",state,refs));
                }tr.Commit();
            }
            HashSet<string> sources=new HashSet<string>(sourceNames,StringComparer.Ordinal);
            if(o.Error||o.Duplicate||o.Filter||w.SelectedLinks||w.SelectedBlockLinks){sources=Scope(doc,w.SourceScope,ix,sourceNames,"\nChọn nguồn Field: ");if(sources==null)return;}
            HashSet<string> geom=o.MissingGeometry?Scope(doc,w.TargetScope,ix,geomNames,"\nChọn hình học kiểm tra: "):new HashSet<string>();if(geom==null)return;
            HashSet<string> block=o.MissingBlock?Scope(doc,w.TargetScope,ix,blocks,"\nChọn Block kiểm tra: "):new HashSet<string>();if(block==null)return;
            var result=FieldAudit.Run(rows,sources,geom,block,o,w.SelectedLinks?sources:sourceNames,w.SelectedBlockLinks?sources:sourceNames);
            var lookup=ix.Parent.Keys.GroupBy(H,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.Ordinal);var output=new HashSet<ObjectId>();int off=0;
            foreach(var refId in result.Combined){ObjectId id,parent;if(!lookup.TryGetValue(refId,out id)||!ix.Parent.TryGetValue(id,out parent)||!ix.Active.Contains(parent)){off++;continue;}output.Add(parent);}
            if(output.Count>0)ed.SetImpliedSelection(output.ToArray());
            ed.WriteMessage("\nHGP C# TEST: CFE="+result.Errors.Length+" | CFA="+result.Duplicates.Length+" | CFL="+result.MissingGeometry.Length+" | CFB="+result.MissingBlocks.Length+" | CFS="+result.Filtered.Length+" | Chọn="+output.Count+" | Ngoài layout="+off);
            ed.WriteMessage(graph==null?"\nChỉ đọc Field code/child; chọn kiểm tra sâu DXF để kiểm đếm con trỏ rõ hơn.":"\nĐã đối chiếu DXF tạm 331/97 và Field con; đã đọc các nội dung ô Table và MLeader Attribute; kết quả vẫn cần nghiệm thu trên CAD thật.");
        }
    }
}
