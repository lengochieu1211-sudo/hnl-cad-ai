using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal static class NativeBasCad {
        internal sealed class Scan {
            public readonly Dictionary<ulong,ObjectId> Ids=new Dictionary<ulong,ObjectId>();
            public readonly Dictionary<string,ObjectId> Handles=new Dictionary<string,ObjectId>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<ObjectId,ObjectId> Parent=new Dictionary<ObjectId,ObjectId>();
            public readonly HashSet<ObjectId> Active=new HashSet<ObjectId>();public int Failures;
            public void Known(DBObject e){ulong token=unchecked((ulong)e.ObjectId.OldIdPtr.ToInt64());if(token!=0)Ids[token]=e.ObjectId;Handles[e.Handle.ToString()]=e.ObjectId;}public void Add(DBObject e,ObjectId parent,bool active){Known(e);Parent[e.ObjectId]=parent;if(active)Active.Add(parent);}
        }
        internal sealed class References {
            public readonly HashSet<ObjectId> Ids=new HashSet<ObjectId>();public readonly List<ObjectId> RawIds=new List<ObjectId>();public readonly List<ObjectId> FieldIds=new List<ObjectId>();public readonly List<string> Diagnostic=new List<string>();public int Missing,Failures,ManagedWarnings;public bool HasNative,HadError,HadSuspect;
        }
        internal static Scan Index(Database db,Transaction tr,bool tolerate=false){
            var x=new Scan();var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
            foreach(ObjectId bid in bt)try{var btr=(BlockTableRecord)tr.GetObject(bid,OpenMode.ForRead);bool selectable=btr.IsLayout,active=bid==db.CurrentSpaceId;
                foreach(ObjectId id in btr)try{
                    var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null||e.Database!=db)continue;if(!selectable||e is AttributeDefinition||e is Vertex||e is SequenceEnd)x.Known(e);else x.Add(e,id,active);
                    var block=e as BlockReference;if(block!=null)foreach(ObjectId aid in block.AttributeCollection)try{var att=tr.GetObject(aid,OpenMode.ForRead,false) as AttributeReference;if(att!=null&&att.Database==db){if(selectable)x.Add(att,id,active);else x.Known(att);}}catch(Autodesk.AutoCAD.Runtime.Exception){if(!tolerate)throw;x.Failures++;}
                }catch(Autodesk.AutoCAD.Runtime.Exception){if(!tolerate)throw;x.Failures++;}
            }catch(Autodesk.AutoCAD.Runtime.Exception){if(!tolerate)throw;x.Failures++;}return x;
        }
        internal static References Read(DBObject owner,Scan x,Transaction tr,IEnumerable<ObjectId> extra=null,bool xdata=true,DxfFieldGraph graph=null,bool diagnostic=false,bool exactRoot=false,bool basOnly=false){
            var r=new References();var q=new Queue<ObjectId>();var seen=new HashSet<ObjectId>();bool rootReadFailed=false,observedNativeRoot=false;
            if(!exactRoot)try{
                if(!owner.ExtensionDictionary.IsNull){var dict=tr.GetObject(owner.ExtensionDictionary,OpenMode.ForRead) as DBDictionary;if(dict!=null&&dict.Contains("ACAD_FIELD")){q.Enqueue(dict.GetAt("ACAD_FIELD"));r.HasNative=true;observedNativeRoot=true;}}
                if(!r.HasNative&&owner.HasFields){var root=owner.GetField();if(!root.IsNull){q.Enqueue(root);r.HasNative=true;observedNativeRoot=true;}}
            }catch(System.Exception ex){r.Failures++;r.HasNative=true;rootReadFailed=true;if(diagnostic)r.Diagnostic.Add("Root #"+owner.Handle+": "+ex.Message);}
            if(extra!=null)foreach(var id in extra)if(!id.IsNull){q.Enqueue(id);r.HasNative=true;observedNativeRoot=true;}
            while(q.Count>0){
                var id=q.Dequeue();if(!seen.Add(id))continue;
                try{
                    var obj=tr.GetObject(id,OpenMode.ForRead,false);var dict=obj as DBDictionary;if(dict!=null){foreach(DBDictionaryEntry entry in dict)q.Enqueue(entry.Value);continue;}
                    var field=obj as Field;if(field==null){r.Failures++;continue;}r.FieldIds.Add(id);
                    if(basOnly){
                        try{var es=field.EvaluationStatus.Status;if(es==FieldEvaluationStatus.NotYetEvaluated)r.HadSuspect=true;else if(es!=FieldEvaluationStatus.Success)r.HadError=true;if(diagnostic)r.Diagnostic.Add("Field #"+id.Handle+" · "+es);}catch(System.Exception ex){r.ManagedWarnings++;if(diagnostic)r.Diagnostic.Add("EvaluationStatus #"+id.Handle+": "+ex.Message);}
                        // A failed evaluation-status/code read must not prevent traversal of child Fields,
                        // and a failed child read must not discard verified ObjectId tokens.
                        try{string code=field.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);if(diagnostic)r.Diagnostic.Add("Field #"+id.Handle+" · "+code);int invalid;var tokens=NativeFields.ReadValidObjectTokens(code,out invalid);r.Missing+=invalid;foreach(ulong token in tokens){ObjectId source;if(x.Ids.TryGetValue(token,out source)){r.Ids.Add(source);r.RawIds.Add(source);}else r.Missing++;}}catch(System.Exception ex){r.Failures++;if(diagnostic)r.Diagnostic.Add("FieldCode #"+id.Handle+": "+ex.Message);}
                        try{Field[] children=field.GetChildren();if(children!=null)foreach(var child in children)using(child){if(!child.ObjectId.IsNull)q.Enqueue(child.ObjectId);else r.Failures++;}}catch(System.Exception ex){r.Failures++;if(diagnostic)r.Diagnostic.Add("GetChildren #"+id.Handle+": "+ex.Message);}
                    }else{
                        var es=field.EvaluationStatus.Status;if(es==FieldEvaluationStatus.NotYetEvaluated)r.HadSuspect=true;else if(es!=FieldEvaluationStatus.Success)r.HadError=true;
                        string code=field.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);if(diagnostic)r.Diagnostic.Add("Field #"+id.Handle+" · "+es+" · "+code);
                        foreach(ulong token in NativeFields.ObjectTokens(code)){ObjectId source;if(x.Ids.TryGetValue(token,out source)){r.Ids.Add(source);r.RawIds.Add(source);}else r.Missing++;}
                        Field[] children=field.GetChildren();if(children!=null)foreach(var child in children)using(child){if(!child.ObjectId.IsNull)q.Enqueue(child.ObjectId);else r.Failures++;}
                    }
                }catch(System.Exception ex){r.Failures++;if(diagnostic)r.Diagnostic.Add("Field #"+id.Handle+": "+ex.Message);}
            }
            if(graph!=null&&(graph.Get(owner.Handle.ToString())!=null||extra!=null&&extra.Any(id=>!id.IsNull))){var roots=(extra??new ObjectId[0]).Where(id=>!id.IsNull).Select(id=>id.Handle.ToString());var evidence=exactRoot?graph.WalkMany(roots):graph.FromOwnerAndRoots(owner.Handle.ToString(),roots);if(basOnly&&!exactRoot&&rootReadFailed&&!observedNativeRoot&&!evidence.Native&&evidence.StructureValid&&evidence.Missing==0){
                // A complete DXF owner+extension record positively establishes no native root;
                // mirrors original native-first/XData-otherwise without treating API failure as a root.
                r.HasNative=false;r.ManagedWarnings+=r.Failures;r.Failures=0;
                if(diagnostic)r.Diagnostic.Add(HgpText.T("DXF xác minh không có ACAD_FIELD; cho phép XData dự phòng.","DXF confirms no ACAD_FIELD; eligible for XData fallback."));
              }else if(!evidence.StructureValid||!evidence.Native&&r.HasNative){r.Failures++;r.HadSuspect=true;if(diagnostic)r.Diagnostic.Add(HgpText.T("Cấu trúc DXF chưa xác minh; giữ kết quả đọc CAD có sẵn.","DXF structure unverified; retaining managed CAD observations."));}
              else if(evidence.Native||evidence.Missing>0){
                if(!basOnly||evidence.Missing==0){r.Ids.Clear();r.RawIds.Clear();r.Missing=evidence.Missing;if(basOnly){r.ManagedWarnings+=r.Failures;r.Failures=0;}}else{r.HadSuspect=true;r.Missing=Math.Max(r.Missing,evidence.Missing);}
                r.HasNative=r.HasNative||evidence.Native;
                foreach(string handle in evidence.References){ObjectId obj;if(x.Handles.TryGetValue(handle,out obj)){r.Ids.Add(obj);r.RawIds.Add(obj);}else r.Missing++;}
            }}
            if(!exactRoot&&!r.HasNative&&xdata){
                try{using(var xd=owner.GetXDataForApplication("HNL_ATT_LINK_V1"))if(xd!=null)foreach(TypedValue t in xd){if(t.TypeCode!=(int)DxfCode.ExtendedDataHandle)continue;ObjectId id;if(x.Handles.TryGetValue(Convert.ToString(t.Value,CultureInfo.InvariantCulture),out id)){r.Ids.Add(id);r.RawIds.Add(id);}else r.Missing++;}}catch{r.Failures++;}
            }return r;
        }
        static object CallCom(object value,string name,BindingFlags flags,params object[] args){return value.GetType().InvokeMember(name,flags,null,value,args,CultureInfo.InvariantCulture);}
        static void ReleaseCom(object value){if(value!=null&&Marshal.IsComObject(value))try{Marshal.ReleaseComObject(value);}catch{}}
        // Original BASC uses ActiveX GetFieldId/GetFieldId2(row,col,0); use the same
        // read-only semantics if the managed first-content getter is unavailable.
        // Resolve COM's full-width numeric ID through the owning Document, then Handle.
        // Never construct an ObjectId from an unchecked pointer or infer another cell/root.
        static ObjectId ComFirstCellField(Database db,Table table,int row,int col){
            object obj=null,doc=null,field=null;
            try{
                obj=table.AcadObject;object id;
                try{id=CallCom(obj,"GetFieldId",BindingFlags.InvokeMethod,row,col);}
                catch{id=CallCom(obj,"GetFieldId2",BindingFlags.InvokeMethod,row,col,0);}
                if(!(id is long||id is ulong||id is int||id is uint))throw new InvalidOperationException(HgpText.T("GetFieldId không trả về số nguyên ObjectID.","GetFieldId did not return an integer ObjectID."));
                if(Convert.ToDecimal(id,CultureInfo.InvariantCulture)==0)return ObjectId.Null;
                doc=CallCom(obj,"Document",BindingFlags.GetProperty);
                field=CallCom(doc,"ObjectIDToObject",BindingFlags.InvokeMethod,id);
                string handle=Convert.ToString(CallCom(field,"Handle",BindingFlags.GetProperty),CultureInfo.InvariantCulture);
                ulong value;if(!ulong.TryParse(handle,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out value)||value==0||value>long.MaxValue)throw new InvalidOperationException("GetFieldId: invalid Field handle.");
                return db.GetObjectId(false,new Handle((long)value),0);
            }finally{ReleaseCom(field);ReleaseCom(doc);ReleaseCom(obj);}
        }
        static ObjectId FirstCellField(Database db,Transaction tr,Table table,int row,int col,out string method){
            // Cell.FieldId is documented as the Field ID of FIRST content, even for
            // cells holding several pieces of content. Contents[0] is an independent alternative.
            ObjectId id=ObjectId.Null;bool managedRead=false;string detail="";
            try{id=table.Cells[row,col].FieldId;managedRead=true;detail="Cell.FieldId";}catch(System.Exception ex){detail="Cell.FieldId: "+ex.Message;}
            if(!managedRead||id.IsNull){
                try{var contents=table.Cells[row,col].Contents;var candidate=contents.Count==0?ObjectId.Null:contents[0].FieldId;if(!candidate.IsNull||!managedRead){id=candidate;detail="Contents[0].FieldId";}managedRead=true;}catch(System.Exception ex){detail+="; Contents[0]: "+ex.Message;}
            }
            // COM fallback also cross-checks a surprisingly null managed answer.
            if(!managedRead||id.IsNull){
                try{var candidate=ComFirstCellField(db,table,row,col);if(!candidate.IsNull||!managedRead){id=candidate;detail="ActiveX GetFieldId";}managedRead=true;}
                catch(System.Exception ex){if(!managedRead)throw new InvalidOperationException("BASC first cell Field: "+detail+"; GetFieldId: "+ex.Message,ex);detail+="; ActiveX: "+ex.Message;}
            }
            if(!id.IsNull&&(id.Database!=db||!id.IsValid||id.IsErased||!(tr.GetObject(id,OpenMode.ForRead,false) is Field)))throw new InvalidOperationException(HgpText.T("ObjectID Field ô không hợp lệ.","Invalid cell Field ObjectID."));
            method=detail;return id;
        }
        // Autodesk's UsePickSet without Redraw clears the selection at command end.
        // Read back before reporting success; leave PICKFIRST unchanged as in the original.
        // The final result is applied once more only after the matching command actually
        // finishes. Readback while a Modal command is active is not a host acceptance test.
        sealed class PostSelection {
            readonly Document doc;readonly Database db;readonly ObjectId space;readonly ObjectId[] expected;
            readonly HashSet<ObjectId> expectedSet;DateTime expires=DateTime.UtcNow.AddSeconds(5);
            bool ended,disposed;
            public PostSelection(Document d,ObjectId[] ids){doc=d;db=d.Database;space=db.CurrentSpaceId;expected=ids;expectedSet=new HashSet<ObjectId>(ids);}
            static bool Route(string name){name=(name??"").TrimStart('_','.').ToUpperInvariant();return name=="HGP"||new[]{"HGP_","HGP_NATIVE_"}.Any(prefix=>new[]{"BAS","BASC","HNLATTSEL","HNLSEL"}.Any(route=>name==prefix+route));}
            static bool IdleNow(){return Convert.ToInt32(CadApp.GetSystemVariable("CMDACTIVE"),CultureInfo.InvariantCulture)==0;}
            public void Arm(){try{doc.CommandEnded+=Ended;doc.CommandWillStart+=CancelCommand;doc.CommandCancelled+=CancelCommand;doc.CommandFailed+=CancelCommand;doc.LispWillStart+=CancelLisp;CadApp.DocumentManager.DocumentToBeDeactivated+=CancelDocument;CadApp.DocumentManager.DocumentToBeDestroyed+=CancelDocument;CadApp.Idle+=OnIdle;}catch{Dispose();throw;}}
            void Ended(object sender,CommandEventArgs e){
                if(disposed)return;if(!Route(e.GlobalCommandName)){Dispose();return;}
                if(ended){Dispose();return;}ended=true;expires=DateTime.UtcNow.AddSeconds(2);
                // Only track changes after command completion. Any new idle selection is
                // conservatively treated as user intent; never overwrite it.
                try{doc.ImpliedSelectionChanged+=Changed;}catch{Dispose();}
            }
            void Changed(object sender,EventArgs e){try{if(ended&&IdleNow()){Dispose();doc.Editor.WriteMessage(HgpText.T("\nBAS/BASC: tập chọn đã thay đổi sau lệnh; không ghi đè.","\nBAS/BASC: selection changed after command; not overwritten."));}}catch{Dispose();}}
            void CancelCommand(object sender,CommandEventArgs e){Dispose();}
            void CancelLisp(object sender,LispWillStartEventArgs e){Dispose();}
            void CancelDocument(object sender,DocumentCollectionEventArgs e){if(ReferenceEquals(e.Document,doc))Dispose();}
            public void Dispose(){if(disposed)return;disposed=true;if(ReferenceEquals(post,this))post=null;
                try{doc.CommandEnded-=Ended;doc.CommandWillStart-=CancelCommand;doc.CommandCancelled-=CancelCommand;doc.CommandFailed-=CancelCommand;doc.LispWillStart-=CancelLisp;doc.ImpliedSelectionChanged-=Changed;}catch{}
                try{CadApp.DocumentManager.DocumentToBeDeactivated-=CancelDocument;CadApp.DocumentManager.DocumentToBeDestroyed-=CancelDocument;CadApp.Idle-=OnIdle;}catch{}
            }
            void OnIdle(object sender,EventArgs e){
                if(disposed)return;
                try{
                    if(DateTime.UtcNow>expires||!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)){Dispose();return;}
                    if(!ended||!IdleNow())return;
                    // No future callback/retry may override a later user selection.
                    Dispose();
                    if(db.CurrentSpaceId!=space||Convert.ToInt32(CadApp.GetSystemVariable("PICKFIRST"),CultureInfo.InvariantCulture)!=1)return;
                    using(doc.LockDocument()){
                        bool valid=true;
                        using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                            foreach(var id in expected){
                                if(id.IsNull||!id.IsValid||id.IsErased||id.Database!=db){valid=false;break;}
                                var ent=tr.GetObject(id,OpenMode.ForRead,false) as Entity;
                                if(ent==null||ent.OwnerId!=space){valid=false;break;}
                            }tr.Commit();
                        }
                        if(!valid){doc.Editor.WriteMessage(HgpText.T("\nBAS/BASC: đối tượng đã thay đổi; không chọn lại.","\nBAS/BASC: objects changed; not reselecting."));return;}
                        var ed=doc.Editor;var actual=ReadPickset(ed);
                        var action=PostPicksetPolicy.Check(expectedSet,actual,true,true,true,true,true);
                        if(action==PostPicksetAction.Skip){if(actual.Count>0)ed.SetImpliedSelection(actual.ToArray());ed.WriteMessage(HgpText.T("\nBAS/BASC: tập chọn mới khác kết quả; giữ tập chọn mới.","\nBAS/BASC: new selection differs; retaining it."));return;}
                        // SelectImplied can consume the pickset. Reapply even when the
                        // readback was exact, then check again and restore it once.
                        ed.SetImpliedSelection(expected);
                        var confirmed=ReadPickset(ed);
                        if(confirmed.SetEquals(expectedSet)){ed.SetImpliedSelection(expected);ed.WriteMessage(HgpText.T("\nBAS/BASC: xác minh tập chọn sau khi kết thúc lệnh: ","\nBAS/BASC: verified selection after command completion: ")+confirmed.Count+".");}
                        else{if(confirmed.Count==0)ed.SetImpliedSelection(expected);else ed.SetImpliedSelection(confirmed.ToArray());ed.WriteMessage(HgpText.T("\nBAS/BASC: chưa xác minh được tập chọn sau lệnh (cần ","\nBAS/BASC: post-command selection unverified (expected ")+expected.Length+HgpText.T(", thực tế ",", actual ")+confirmed.Count+").");}
                    }
                }catch(System.Exception ex){Dispose();try{doc.Editor.WriteMessage(HgpText.T("\nBAS/BASC: kiểm tra tập chọn sau lệnh thất bại: ","\nBAS/BASC: post-command selection check failed: ")+ex.Message);}catch{}}
            }
        }
        static PostSelection post;
        static HashSet<ObjectId> ReadPickset(Editor ed){var check=ed.SelectImplied();return new HashSet<ObjectId>(check.Status==PromptStatus.OK&&check.Value!=null?check.Value.GetObjectIds():new ObjectId[0]);}
        static void ApplySelection(Document doc,IEnumerable<ObjectId> output){
            if(post!=null)post.Dispose();
            var ed=doc.Editor;var expected=new HashSet<ObjectId>(output);var ids=expected.ToArray();ed.SetImpliedSelection(ids);
            if(Convert.ToInt32(CadApp.GetSystemVariable("PICKFIRST"),CultureInfo.InvariantCulture)==0){ed.WriteMessage(HgpText.T("\nPICKFIRST = 0; bật PICKFIRST = 1 để dùng tập chọn.","\nPICKFIRST = 0; set PICKFIRST = 1 to reuse selection."));return;}
            var actual=ReadPickset(ed);
            if(actual.Count>0&&!actual.SetEquals(expected))throw new InvalidOperationException(HgpText.T("Tập chọn AutoCAD không khớp: cần ","AutoCAD pickset mismatch: expected ")+expected.Count+HgpText.T(", thực tế ",", actual ")+actual.Count+HgpText.T("; khôi phục tập chọn trước.","; restoring prior selection."));
            ed.SetImpliedSelection(ids);
            if(expected.Count>0){post=new PostSelection(doc,ids);post.Arm();ed.WriteMessage(HgpText.T("\nBAS/BASC: tập chọn trong lệnh ","\nBAS/BASC: in-command selection ")+actual.Count+"/"+expected.Count+HgpText.T("; sẽ xác minh sau khi kết thúc lệnh.","; verifying again after command completion."));}
        }
        // BASC v1.2.1: first content Field of exactly one clicked table cell.
        // No whole-table roots, no XData fallback, never output any TABLE.
        internal static void RunCell(Document doc){
            var db=doc.Database;var ed=doc.Editor;var old=ed.SelectImplied();var prior=old.Status==PromptStatus.OK&&old.Value!=null?old.Value.GetObjectIds():new ObjectId[0];bool applied=false;
            try{
                int osm=Convert.ToInt32(CadApp.GetSystemVariable("OSMODE"),CultureInfo.InvariantCulture);PromptPointResult picked;
                try{CadApp.SetSystemVariable("OSMODE",osm|16384);picked=ed.GetPoint(HgpText.T("\nKích vào chữ/số trong ô bảng CAD: ","\nClick the text/number in a CAD table cell: "));}
                finally{CadApp.SetSystemVariable("OSMODE",osm);}
                if(picked.Status!=PromptStatus.OK)return;
                var point=picked.Value.TransformBy(ed.CurrentUserCoordinateSystem);Vector3d direction;using(var view=ed.GetCurrentView())direction=view.ViewDirection;
                ObjectId tableId=ObjectId.Null,fieldId=ObjectId.Null;int row=-1,col=-1;int hits=0,hitErrors=0;string fieldMethod="";
                using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                    var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForRead);
                    var frozen=NativeFieldCad.FrozenTableLayers(doc,tr);foreach(ObjectId id in space){if(id.ObjectClass.DxfName!="ACAD_TABLE")continue;try{var t=tr.GetObject(id,OpenMode.ForRead,false) as Table;if(!NativeFieldCad.VisibleTable(tr,t,frozen))continue;var hit=t.HitTest(point,direction);if(hit.Type!=TableHitTestType.Cell||hit.Row<0||hit.Column<0||hit.Row>=t.Rows.Count||hit.Column>=t.Columns.Count)continue;hits++;tableId=id;row=hit.Row;col=hit.Column;}catch(Autodesk.AutoCAD.Runtime.Exception){hitErrors++;}}
                    if(hits!=1){ed.WriteMessage(hits>1?HgpText.T("\nNhiều bảng chồng nhau; không chọn nhầm.","\nOverlapping tables; no ambiguous selection."):HgpText.T("\nKhông tìm thấy ô bảng tại điểm kích.","\nNo table cell at the picked point."));return;}
                    if(hitErrors>0){ed.WriteMessage(HgpText.T("\nKhông xác minh được toàn bộ hit-test bảng; chọn lại.","\nTable hit-test incomplete; select again."));return;}
                    var table=(Table)tr.GetObject(tableId,OpenMode.ForRead,false);fieldId=FirstCellField(db,tr,table,row,col,out fieldMethod);tr.Commit();
                }
                ed.WriteMessage("\nBASC: Row="+(row+1)+"; Col="+(col+1)+" (1-based); #"+tableId.Handle+"; "+fieldMethod+(fieldId.IsNull?"":"; Field #"+fieldId.Handle)+".");
                if(fieldId.IsNull){ApplySelection(doc,new ObjectId[0]);applied=true;ed.WriteMessage(HgpText.T("\nÔ không có Field nội dung đầu.","\nFirst cell content has no Field."));return;}
                DxfFieldGraph graph=null;if(System.Windows.MessageBox.Show(HgpText.T("Kiểm tra sâu con trỏ Field bằng DXF tạm cục bộ?","Deeply audit field pointers using a temporary local DXF?"),"BASC C# TEST",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)==System.Windows.MessageBoxResult.Yes)try{graph=NativeDxfSnapshot.Read(doc);}catch(System.Exception ex){ed.WriteMessage(HgpText.T("\nKhông đọc được DXF; tiếp tục đọc Field code và báo kết quả giới hạn: ","\nDXF unavailable; continuing with limited field-code results: ")+ex.Message);}
                var output=new HashSet<ObjectId>();var outside=new HashSet<ObjectId>();int rejected=0,missing=0,failures=0;
                using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                    var table=(Table)tr.GetObject(tableId,OpenMode.ForRead,false);if(table.OwnerId!=db.CurrentSpaceId||row>=table.Rows.Count||col>=table.Columns.Count||FirstCellField(db,tr,table,row,col,out fieldMethod)!=fieldId)throw new InvalidOperationException(HgpText.T("Ô bảng đã thay đổi; chạy lại BASC.","Table cell changed; rerun BASC."));
                    var ix=Index(db,tr,true);var refs=Read(table,ix,tr,new[]{fieldId},false,graph,true,true,true);missing=refs.Missing;failures=refs.Failures+ix.Failures;
                    foreach(var source in refs.Ids){ObjectId parent;if(!ix.Parent.TryGetValue(source,out parent)||!LinkedSelectionPlanner.CellSourceAllowed(parent.ObjectClass.DxfName)){rejected++;continue;}if(ix.Active.Contains(parent))output.Add(parent);else outside.Add(parent);}tr.Commit();
                }
                ApplySelection(doc,output);applied=true;
                ed.WriteMessage("\nBASC: "+HgpText.T("nguồn chọn ","selected sources ")+output.Count+"; "+HgpText.T("khác layout ","other layout ")+outside.Count+"; "+HgpText.T("loại ","excluded ")+rejected+"; "+HgpText.T("thiếu/lỗi ","missing/errors ")+(missing+failures)+".");
                if(graph==null||missing+failures+rejected+outside.Count>0)ed.WriteMessage(HgpText.T("\nKết quả có thể thiếu liên kết; kiểm tra Field ô đã chọn.","\nLinks may be incomplete; inspect the selected cell field."));
                
            }finally{if(!applied)try{ed.SetImpliedSelection(prior.Where(id=>!id.IsNull&&id.IsValid&&!id.IsErased&&id.Database==db).ToArray());}catch{ed.WriteMessage(HgpText.T("\nKhông khôi phục được lựa chọn ban đầu.","\nUnable to restore original selection."));}}
        }
        internal static void Run(Document doc,bool diagnostics){
            var db=doc.Database;var ed=doc.Editor;var implied=ed.SelectImplied();ObjectId[] prior=implied.Status==PromptStatus.OK&&implied.Value!=null?implied.Value.GetObjectIds():new ObjectId[0];bool applied=false;
            try{
                ObjectId[] targets=prior.Where(id=>!id.IsNull&&id.IsValid&&!id.IsErased&&id.Database==db&&new[]{"INSERT","TEXT","MTEXT"}.Contains(id.ObjectClass.DxfName)).Distinct().ToArray();
                if(targets.Length==0){var opt=new PromptSelectionOptions{MessageForAdding=HgpText.T("\nChọn Block ATT, TEXT, MTEXT (ô bảng: BASC): ","\nSelect block attributes, TEXT, MTEXT (table cell: BASC): ")};var sel=ed.GetSelection(opt,new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"INSERT,TEXT,MTEXT")}));if(sel.Status!=PromptStatus.OK||sel.Value==null)return;targets=sel.Value.GetObjectIds();}
                string tag=null;if(!diagnostics){var opt=new PromptKeywordOptions(HgpText.T("\nLọc theo: ","\nFilter by: ")){AllowNone=true};opt.Keywords.Add("All");opt.Keywords.Add("Tag");opt.Keywords.Default="All";var c=ed.GetKeywords(opt);if(c.Status==PromptStatus.Cancel||c.Status==PromptStatus.Error)return;if(c.StringResult=="Tag"){var t=ed.GetString(new PromptStringOptions(HgpText.T("\nTên TAG: ","\nTAG name: ")){AllowSpaces=true});if(t.Status!=PromptStatus.OK)return;tag=t.StringResult;}}
                DxfFieldGraph graph=null;if(System.Windows.MessageBox.Show(HgpText.T("BAS: đọc đầy đủ liên kết Field 331 bằng DXF tạm cục bộ (khuyến nghị). Không gửi mạng, tự xóa sau khi đọc. Tiếp tục?","BAS: read complete Field 331 references through a temporary local DXF (recommended). No network transfer, automatic deletion. Continue?"),"BAS C# TEST",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.Yes)==System.Windows.MessageBoxResult.Yes)try{graph=NativeDxfSnapshot.Read(doc);}catch(System.Exception ex){ed.WriteMessage(HgpText.T("\nKhông đọc được DXF; tiếp tục đọc Field code và báo kết quả giới hạn: ","\nDXF unavailable; continuing with limited field-code results: ")+ex.Message);}
                if(diagnostics)ed.WriteMessage("\nCTAB="+CadApp.GetSystemVariable("CTAB")+" CVPORT="+CadApp.GetSystemVariable("CVPORT")+" PICKFIRST="+CadApp.GetSystemVariable("PICKFIRST"));
                var output=new HashSet<ObjectId>();var outside=new HashSet<ObjectId>();int miss=0,fail=0,rejected=0,match=0,linked=0,blockFields=0,valid=0,warnings=0;
                using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                    var ix=Index(db,tr,true);fail+=ix.Failures;
                    foreach(var id in targets.Distinct()){
                        var entity=tr.GetObject(id,OpenMode.ForRead,false) as Entity;var b=entity as BlockReference;if(entity==null||!(b!=null||entity is DBText||entity is MText)||!diagnostics&&!ix.Active.Contains(id))continue;
                        var atts=b==null?new ObjectId[0]:b.AttributeCollection.Cast<ObjectId>().ToArray();if(b!=null&&atts.Length==0&&!diagnostics)continue;
                        output.Add(id);valid++;
                        if(diagnostics)ed.WriteMessage("\n"+(b==null?entity.GetRXClass().DxfName:"BLOCK "+b.Name)+" #"+entity.Handle+" · layout "+(ix.Active.Contains(id)?HgpText.T("hiện tại","current"):HgpText.T("khác","other"))+" ATT="+atts.Length);
                        var scan=atts.ToList();if(tag==null)scan.Insert(0,id);
                        foreach(var aid in scan){var owner=tr.GetObject(aid,OpenMode.ForRead,false);var att=owner as AttributeReference;
                            if(tag!=null&&(att==null||!string.Equals(att.Tag,tag,StringComparison.OrdinalIgnoreCase)))continue;
                            if(att!=null)match++;var refs=Read(owner,ix,tr,null,b==null||att!=null||diagnostics,graph,diagnostics,false,true);if(att!=null&&refs.Ids.Count>0)linked++;if(b!=null&&att==null&&refs.HasNative)blockFields++;
                            miss+=refs.Missing;fail+=refs.Failures;warnings+=refs.ManagedWarnings;
                            if(diagnostics){ed.WriteMessage("\n  "+(att==null?entity.GetRXClass().DxfName:att.Tag)+" #"+owner.Handle+" Field="+refs.HasNative+" refs="+refs.Ids.Count+" raw="+refs.RawIds.Count+" unresolved="+refs.Missing+" failures="+refs.Failures+" managed warnings="+refs.ManagedWarnings);foreach(var line in refs.Diagnostic)ed.WriteMessage("\n    "+line);foreach(var source in refs.RawIds){ObjectId parent;bool selectable=ix.Parent.TryGetValue(source,out parent);ed.WriteMessage("\n    "+source.ObjectClass.DxfName+" #"+source.Handle+" → "+(selectable?parent.ObjectClass.DxfName+" #"+parent.Handle+" · "+(ix.Active.Contains(parent)?HgpText.T("layout hiện tại","current layout"):HgpText.T("layout khác","other layout")):HgpText.T("không chọn được (định nghĩa/đối tượng con)","not selectable (definition/subentity)")));}}
                            foreach(var source in refs.Ids){ObjectId parent;if(!ix.Parent.TryGetValue(source,out parent)){rejected++;continue;}if(ix.Active.Contains(parent))output.Add(parent);else outside.Add(parent);}
                        }
                    }tr.Commit();
                }
                if(valid==0)ed.WriteMessage(HgpText.T("\nKhông có Block ATT/TEXT/MTEXT hợp lệ trong không gian hiện tại.","\nNo valid attributed block/TEXT/MTEXT in the current space."));if(!diagnostics&&valid>0&&output.Count==valid)ed.WriteMessage(HgpText.T("\nKhông tìm thấy đối tượng liên kết mới; dùng HGP_BASD để xem chi tiết. Chọn Có khi kiểm tra DXF.","\nNo additional linked objects found; run HGP_BASD for diagnostics and choose Yes for the DXF audit."));if(!diagnostics&&tag!=null&&match==0)ed.WriteMessage(HgpText.T("\nKhông tìm thấy TAG; vẫn giữ đối tượng gốc.","\nTAG not found; original target objects remain selected."));if(!diagnostics&&valid>0){ApplySelection(doc,output);applied=true;}
                ed.WriteMessage("\nHGP BAS C# TEST: "+HgpText.T("đối tượng gốc ","target objects ")+valid+HgpText.T("; đối tượng ","; objects ")+output.Count+"; ATT "+match+HgpText.T("; ATT có link ","; linked attributes ")+linked+"; Field INSERT "+blockFields+HgpText.T("; khác layout ","; other layout ")+outside.Count+"; unresolved "+miss+HgpText.T("; lỗi ","; errors ")+fail+HgpText.T("; cảnh báo API đã đối chiếu DXF ","; API warnings verified by DXF ")+warnings+HgpText.T("; loại ","; excluded ")+rejected+".");
                ed.WriteMessage(graph==null?HgpText.T("\nC# TEST đọc Field code và XData; chưa chứng minh đủ mọi con trỏ DXF 331/97.","\nC# TEST reads field codes and XData; not all DXF 331/97 references are verified."):HgpText.T("\nĐã đọc bằng bản sao DXF tạm, kiểm tra đếm con trỏ 331/97 và Field con. Chưa nghiệm thu AutoCAD thực tế.","\nRead temporary DXF, counting 331/97 references and child fields. Live AutoCAD acceptance pending."));
            }finally{
                if(!diagnostics&&!applied)try{ed.SetImpliedSelection(prior.Where(id=>!id.IsNull&&id.IsValid&&!id.IsErased&&id.Database==db).ToArray());}catch{ed.WriteMessage(HgpText.T("\nKhông khôi phục được lựa chọn ban đầu.","\nUnable to restore original selection."));}
            }
        }
    }
}
