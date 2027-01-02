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
        sealed class Snapshot {
            public NativeBasCad.Scan Index;public readonly List<FieldOwnerRow> Rows=new List<FieldOwnerRow>();public readonly HashSet<string> Sources=new HashSet<string>(StringComparer.Ordinal),Geometry=new HashSet<string>(StringComparer.Ordinal),Blocks=new HashSet<string>(StringComparer.Ordinal);public readonly Dictionary<string,NativeBasCad.References> Evidence=new Dictionary<string,NativeBasCad.References>(StringComparer.Ordinal);
        }
        static HashSet<string> Scope(Document doc,int scope,NativeBasCad.Scan ix,HashSet<string> allowed,string prompt){
            if(scope==2)return new HashSet<string>(allowed,StringComparer.Ordinal);
            if(scope==1)return new HashSet<string>(ix.Active.Select(H).Where(allowed.Contains),StringComparer.Ordinal);
            var result=doc.Editor.GetSelection(new PromptSelectionOptions{MessageForAdding=prompt});if(result.Status!=PromptStatus.OK||result.Value==null)return null;
            return new HashSet<string>(result.Value.GetObjectIds().Where(id=>!id.IsNull&&id.IsValid).Select(H).Where(allowed.Contains),StringComparer.Ordinal);
        }
        static Snapshot Read(Document doc,DxfFieldGraph graph,bool diagnostics){
            var db=doc.Database;var snap=new Snapshot();using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var ix=NativeBasCad.Index(db,tr);snap.Index=ix;if(ix.Ids.Count>500000)throw new InvalidOperationException(HgpText.T("Bản vẽ quá lớn; chia phạm vi kiểm tra.","Drawing is too large. Divide the audit scope."));
                var queue=new Queue<ObjectId>(ix.Parent.Keys);var seen=new HashSet<ObjectId>();
                while(queue.Count>0){var idObj=queue.Dequeue();if(!seen.Add(idObj))continue;var e=tr.GetObject(idObj,OpenMode.ForRead,false) as Entity;if(e==null)continue;
                    ObjectId parent;bool selectable=ix.Parent.TryGetValue(idObj,out parent);if(!selectable)parent=idObj;string root=H(parent),id=H(idObj),kind=e.GetRXClass().DxfName,name="",tag="",text="";
                    var att=e as AttributeReference;var br=e as BlockReference;if(att!=null){kind="INSERT";tag=att.Tag;text=att.TextString;try{br=tr.GetObject(att.OwnerId,OpenMode.ForRead,false) as BlockReference;}catch{}}
                    if(br!=null){try{var rec=(BlockTableRecord)tr.GetObject(br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord,OpenMode.ForRead);name=rec.Name;}catch{name=br.Name;}if(selectable)snap.Blocks.Add(root);}
                    var dbtext=e as DBText;if(dbtext!=null)text=dbtext.TextString;var mt=e as MText;if(mt!=null)text=mt.Text;if(selectable&&IsGeometry(kind))snap.Geometry.Add(root);
                    AuditFieldState state=AuditFieldState.None;string[] refs=new string[0];int missing=0,fail=0;
                    if(IsSource(kind)||!selectable){if(selectable&&IsSource(kind))snap.Sources.Add(root);var extra=new List<ObjectId>();bool unsupported=false,slotMarker=false;
                        var ml=e as MLeader;if(ml!=null){var data=new StringBuilder();try{
                            if(ml.ContentType==ContentType.MTextContent){using(var m=ml.MText){if(m==null)unsupported=true;else{data.Append(m.Text);var fid=m.GetField();if(!fid.IsNull){extra.Add(fid);slotMarker|=FieldAudit.ErrorMarker(m.Text);}}}}
                            else if(ml.ContentType==ContentType.BlockContent){var def=tr.GetObject(ml.BlockContentId,OpenMode.ForRead,false) as BlockTableRecord;if(def==null)unsupported=true;else foreach(ObjectId aid in def){var ad=tr.GetObject(aid,OpenMode.ForRead,false) as AttributeDefinition;if(ad==null||ad.Constant)continue;try{using(var at=ml.GetBlockAttribute(aid)){if(at==null){unsupported=true;continue;}data.Append(at.TextString).Append('\n');var fid=at.GetField();if(!fid.IsNull){extra.Add(fid);slotMarker|=FieldAudit.ErrorMarker(at.TextString);}}}catch{unsupported=true;}}}
                            text=data.ToString();}catch{unsupported=true;}}
                        var tb=e as Table;if(tb!=null){var data=new StringBuilder();try{if((long)tb.Rows.Count*tb.Columns.Count>100000)unsupported=true;else for(int rr=0;rr<tb.Rows.Count;rr++)for(int cc=0;cc<tb.Columns.Count;cc++){var contents=tb.Cells[rr,cc].Contents;foreach(CellContent item in contents){ObjectId fid=ObjectId.Null;try{fid=item.FieldId;if(!fid.IsNull)extra.Add(fid);}catch{unsupported=true;}try{string value=item.TextString;if(!fid.IsNull)slotMarker|=FieldAudit.ErrorMarker(value);if(data.Length<1048576)data.Append(value).Append('\n');else unsupported=true;}catch{unsupported=true;}}}text=data.ToString();}catch{unsupported=true;}}
                        var read=NativeBasCad.Read(e,ix,tr,extra,false,graph,diagnostics);snap.Evidence[id]=read;if(unsupported)read.Failures++;missing=read.Missing;fail=read.Failures;
                        bool marker=slotMarker||read.HasNative&&tb==null&&FieldAudit.ErrorMarker(text);
                        state=read.HadError?AuditFieldState.Error:(missing>0||fail>0||read.HadSuspect||unsupported||marker)?AuditFieldState.Suspect:read.HasNative?AuditFieldState.Healthy:AuditFieldState.None;
                        refs=read.RawIds.Select(H).ToArray();foreach(var rid in read.Ids)if(!ix.Parent.ContainsKey(rid)&&!seen.Contains(rid))queue.Enqueue(rid);
                    }
                    snap.Rows.Add(new FieldOwnerRow(id,root,kind,name,tag,text,!selectable?"definition":ix.Active.Contains(parent)?"active":"outside",state,refs,missing,fail));
                }tr.Commit();}
            return snap;
        }
        static void Refresh(Document doc,Snapshot snap,HashSet<string> sources){
            var db=doc.Database;var ed=doc.Editor;var ids=snap.Rows.Where(r=>sources.Contains(r.Owner)&&snap.Evidence.ContainsKey(r.Id)).SelectMany(r=>snap.Evidence[r.Id].FieldIds).Distinct().Reverse().ToArray();
            if(ids.Length==0)return;int pass=0,fail=0;using(var tr=db.TransactionManager.StartTransaction()){foreach(var id in ids)try{var f=tr.GetObject(id,OpenMode.ForWrite,false) as Field;if(f==null){fail++;continue;}f.Evaluate((int)FieldEvaluationContext.Demand,db);if(f.EvaluationStatus.Status==FieldEvaluationStatus.Success)pass++;else fail++;}catch{fail++;}tr.Commit();}ed.Regen();ed.WriteMessage(HgpText.T("\nCFE cập nhật Field theo phạm vi: ","\nCFE updated fields in scope: ")+pass+HgpText.T(" thành công, "," succeeded, ")+fail+HgpText.T(" còn lỗi/chưa đọc."," errors/unread."));
        }
        sealed class AuditMemory {public FieldAuditSettings Settings=new FieldAuditSettings();}
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Database,AuditMemory> auditMemory=new System.Runtime.CompilerServices.ConditionalWeakTable<Database,AuditMemory>();
        internal static void Run(Document doc,string entry,bool dark=true){
            var ed=doc.Editor;var priorPick=ed.SelectImplied();var prior=priorPick.Status==PromptStatus.OK&&priorPick.Value!=null?priorPick.Value.GetObjectIds():new ObjectId[0];var memory=auditMemory.GetValue(doc.Database,_=>new AuditMemory());var w=new FieldAuditWindow(entry,dark,memory.Settings);CadApp.ShowModalWindow(w);if(!w.Confirmed||w.Options==null)return;var o=w.Options;
            string invalid=w.ValidateRequest();if(invalid!=null){ed.WriteMessage("\nHGP: "+invalid);return;}memory.Settings=w.Remember(memory.Settings);ObjectId[] repairSources=null;if(w.PreviewRepair){repairSources=NativeRepairPreviewCad.Run(doc,w.RepairMode>=2,dark,w.RepairMode==3,w.SourceScope);if(repairSources==null||w.RepairMode==3)return;}
            if(!(o.Error||o.Duplicate||o.MissingGeometry||o.MissingBlock||o.Filter)){ed.WriteMessage(HgpText.T("\nChưa chọn kiểm tra.","\nNo audit selected."));return;}
            bool deep=w.DeepDxf||w.ErrorRefs;if(o.InternalDuplicate&&!deep){if(System.Windows.MessageBox.Show(HgpText.T("CFA trùng nội bộ cần đếm Field vật lý qua DXF tạm cục bộ. Bật kiểm tra sâu?","CFA internal duplicates require counting physical fields via local temporary DXF. Enable deep audit?"),"HGP CFA",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)==System.Windows.MessageBoxResult.Yes)deep=true;else{o.InternalDuplicate=false;ed.WriteMessage(HgpText.T("\nKhông kiểm tra trùng nội bộ khi chưa đối chiếu DXF.","\nInternal duplicates are not audited until DXF is verified."));}}
            DxfFieldGraph graph=deep?NativeDxfSnapshot.Read(doc):null;var snap=Read(doc,graph,w.Detail||w.ErrorRefs);var ix=snap.Index;
            HashSet<string> sources=new HashSet<string>(snap.Sources,StringComparer.Ordinal);if(o.Error||o.Duplicate||o.Filter){sources=repairSources!=null&&w.SourceScope==0?new HashSet<string>(repairSources.Where(id=>!id.IsNull&&id.IsValid&&!id.IsErased).Select(H).Where(snap.Sources.Contains),StringComparer.Ordinal):Scope(doc,w.SourceScope,ix,snap.Sources,HgpText.T("\nChọn nguồn Field CFE/CFA/CFS: ","\nSelect CFE/CFA/CFS field sources: "));if(sources==null||sources.Count==0){o.Error=o.Duplicate=o.Filter=false;sources=new HashSet<string>();ed.WriteMessage(HgpText.T("\nBỏ qua CFE/CFA/CFS vì không chọn nguồn.","\nCFE/CFA/CFS skipped because no sources were selected."));}}
            HashSet<string> geomSources=null,blockSources=null;if(o.MissingGeometry&&w.SelectedLinks){geomSources=Scope(doc,0,ix,snap.Sources,HgpText.T("\nChọn nguồn Field cho CFL: ","\nSelect CFL field sources: "));if(geomSources==null||geomSources.Count==0){o.MissingGeometry=false;ed.WriteMessage(HgpText.T("\nBỏ qua CFL vì không chọn nguồn.","\nCFL skipped because no sources were selected."));}}if(o.MissingBlock&&w.SelectedBlockLinks){blockSources=Scope(doc,0,ix,snap.Sources,HgpText.T("\nChọn nguồn Field cho CFB: ","\nSelect CFB field sources: "));if(blockSources==null||blockSources.Count==0){o.MissingBlock=false;ed.WriteMessage(HgpText.T("\nBỏ qua CFB vì không chọn nguồn.","\nCFB skipped because no sources were selected."));}}
            HashSet<string> geom=o.MissingGeometry?Scope(doc,w.GeometryScope,ix,snap.Geometry,HgpText.T("\nChọn hình học kiểm tra: ","\nSelect geometry to audit: ")):new HashSet<string>();if(geom==null||o.MissingGeometry&&geom.Count==0){o.MissingGeometry=false;geom=new HashSet<string>();ed.WriteMessage(HgpText.T("\nBỏ qua CFL vì không chọn đích.","\nCFL skipped because no targets were selected."));}
            HashSet<string> block=o.MissingBlock?Scope(doc,w.BlockScope,ix,snap.Blocks,HgpText.T("\nChọn Block kiểm tra: ","\nSelect blocks to audit: ")):new HashSet<string>();if(block==null||o.MissingBlock&&block.Count==0){o.MissingBlock=false;block=new HashSet<string>();ed.WriteMessage(HgpText.T("\nBỏ qua CFB vì không chọn đích.","\nCFB skipped because no targets were selected."));}
            if(w.Refresh&&o.Error){Refresh(doc,snap,sources);graph=deep?NativeDxfSnapshot.Read(doc):null;snap=Read(doc,graph,w.Detail||w.ErrorRefs);ix=snap.Index;}
            var result=FieldAudit.Run(snap.Rows,sources,geom,block,o,geomSources??snap.Sources,blockSources??snap.Sources,w.SelectedLinks,w.SelectedBlockLinks);
            var lookup=ix.Parent.Keys.GroupBy(H,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.Ordinal);var output=new HashSet<ObjectId>();int off=0;
            foreach(var refId in result.Combined){ObjectId id,parent;if(!lookup.TryGetValue(refId,out id)||!ix.Parent.TryGetValue(id,out parent)||!ix.Active.Contains(parent)){off++;continue;}output.Add(parent);}
            if(o.Error||o.Duplicate||o.Filter||o.MissingGeometry&&!result.SkippedGeometryScope||o.MissingBlock&&!result.SkippedBlockScope)ed.SetImpliedSelection(output.ToArray());else{ed.SetImpliedSelection(prior.Where(id=>!id.IsNull&&id.IsValid&&!id.IsErased&&id.Database==doc.Database).ToArray());ed.WriteMessage(HgpText.T("\nKhông có phạm vi kiểm tra hợp lệ; giữ tập chọn ban đầu.","\nNo valid audit scope; original selection retained."));}
            if(result.SkippedGeometryScope)ed.WriteMessage(HgpText.T("\nCFL bỏ qua: nguồn không đủ dữ liệu xác định thiếu liên kết.","\nCFL skipped: insufficient source evidence to identify missing links."));if(result.SkippedBlockScope)ed.WriteMessage(HgpText.T("\nCFB bỏ qua: nguồn không đủ dữ liệu xác định thiếu liên kết.","\nCFB skipped: insufficient source evidence to identify missing links."));
            if(w.Detail||w.ErrorRefs){var effective=FieldAudit.Propagate(snap.Rows);var byId=snap.Rows.GroupBy(r=>r.Id).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.Ordinal);var todo=new Queue<FieldOwnerRow>(snap.Rows.Where(r=>sources.Contains(r.Owner)&&effective[r.Id]!=AuditFieldState.Healthy&&effective[r.Id]!=AuditFieldState.None));var seen=new HashSet<string>(StringComparer.Ordinal);
                while(todo.Count>0){var row=todo.Dequeue();if(!seen.Add(row.Id))continue;NativeBasCad.References read;if(snap.Evidence.TryGetValue(row.Id,out read)){
                        ed.WriteMessage("\n#"+row.Id+" · "+effective[row.Id]+" · "+(row.State==effective[row.Id]?HgpText.T("trực tiếp","direct"):HgpText.T("lỗi từ nguồn liên kết","error from linked source"))+HgpText.T(" · ID còn "," · surviving IDs ")+read.Ids.Count+HgpText.T(" / mất "," / missing ")+read.Missing+HgpText.T(" / chưa đọc "," / unread ")+read.Failures);
                        foreach(var d in read.Diagnostic)ed.WriteMessage("\n  "+d);if(w.ErrorRefs&&graph!=null){var ev=graph.FromOwnerAndRoots(row.Id,read.FieldIds.Select(H));foreach(string h in ev.Fields){var node=graph.Get(h);if(node==null)continue;ed.WriteMessage("\n  Field #"+h+" · con "+node.Children.Count+"/"+node.DeclaredChildren.GetValueOrDefault()+HgpText.T(" · con trỏ "," · references ")+node.References.Count+"/"+node.DeclaredReferences.GetValueOrDefault());foreach(string reference in node.References)ed.WriteMessage("\n    #"+reference+" · "+(graph.Get(reference)==null?HgpText.T("mất / chưa đọc được","missing / unreadable"):HgpText.T("còn","surviving")));}}
                    }foreach(var refId in row.References){FieldOwnerRow linked;if(byId.TryGetValue(refId,out linked)&&effective[linked.Id]!=AuditFieldState.Healthy&&effective[linked.Id]!=AuditFieldState.None)todo.Enqueue(linked);}}
            }
            ed.WriteMessage("\nHGP C# TEST: CFE="+result.Errors.Length+" | CFA="+result.Duplicates.Length+" | CFL="+result.MissingGeometry.Length+" | CFB="+result.MissingBlocks.Length+" | CFS="+result.Filtered.Length+HgpText.T(" | Chọn="," | Selected=")+output.Count+HgpText.T(" | Ngoài layout="," | Outside layout=")+off);
            ed.WriteMessage(graph==null?HgpText.T("\nChỉ đọc Field code/child; chọn kiểm tra sâu DXF để kiểm đếm con trỏ rõ hơn.","\nOnly field codes/children read. Enable deep DXF audit for more precise reference counts."):HgpText.T("\nĐã đối chiếu DXF tạm 331/97 và Field con, không cộng trùng nút vật lý.","\nVerified temporary DXF 331/97 and child fields without double-counting physical nodes."));
        }
    }
}
