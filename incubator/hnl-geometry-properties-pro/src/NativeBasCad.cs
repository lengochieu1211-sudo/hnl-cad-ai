using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal static class NativeBasCad {
        internal sealed class Scan {
            public readonly Dictionary<ulong,ObjectId> Ids=new Dictionary<ulong,ObjectId>();
            public readonly Dictionary<string,ObjectId> Handles=new Dictionary<string,ObjectId>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<ObjectId,ObjectId> Parent=new Dictionary<ObjectId,ObjectId>();
            public readonly HashSet<ObjectId> Active=new HashSet<ObjectId>();
            public void Known(DBObject e){ulong token=unchecked((ulong)e.ObjectId.OldIdPtr.ToInt64());if(token!=0)Ids[token]=e.ObjectId;Handles[e.Handle.ToString()]=e.ObjectId;}public void Add(DBObject e,ObjectId parent,bool active){Known(e);Parent[e.ObjectId]=parent;if(active)Active.Add(parent);}
        }
        internal sealed class References {
            public readonly HashSet<ObjectId> Ids=new HashSet<ObjectId>();public readonly List<ObjectId> RawIds=new List<ObjectId>();public readonly List<ObjectId> FieldIds=new List<ObjectId>();public readonly List<string> Diagnostic=new List<string>();public int Missing,Failures;public bool HasNative,HadError,HadSuspect;
        }
        internal static Scan Index(Database db,Transaction tr){
            var x=new Scan();var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
            foreach(ObjectId bid in bt){var btr=(BlockTableRecord)tr.GetObject(bid,OpenMode.ForRead);bool selectable=btr.IsLayout,active=bid==db.CurrentSpaceId;
                foreach(ObjectId id in btr){
                    var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null||e.Database!=db)continue;if(!selectable||e is AttributeDefinition||e is Vertex||e is SequenceEnd)x.Known(e);else x.Add(e,id,active);
                    var block=e as BlockReference;if(block!=null)foreach(ObjectId aid in block.AttributeCollection){var att=tr.GetObject(aid,OpenMode.ForRead,false) as AttributeReference;if(att!=null&&att.Database==db){if(selectable)x.Add(att,id,active);else x.Known(att);}}
                }
            }return x;
        }
        internal static References Read(DBObject owner,Scan x,Transaction tr,IEnumerable<ObjectId> extra=null,bool xdata=true,DxfFieldGraph graph=null,bool diagnostic=false){
            var r=new References();var q=new Queue<ObjectId>();var seen=new HashSet<ObjectId>();
            try{
                if(!owner.ExtensionDictionary.IsNull){var dict=tr.GetObject(owner.ExtensionDictionary,OpenMode.ForRead) as DBDictionary;if(dict!=null&&dict.Contains("ACAD_FIELD")){q.Enqueue(dict.GetAt("ACAD_FIELD"));r.HasNative=true;}}
                if(!r.HasNative){var root=owner.GetField();if(!root.IsNull){q.Enqueue(root);r.HasNative=true;}}
            }catch{r.Failures++;r.HasNative=true;}
            if(extra!=null)foreach(var id in extra)if(!id.IsNull){q.Enqueue(id);r.HasNative=true;}
            while(q.Count>0){
                var id=q.Dequeue();if(!seen.Add(id))continue;
                try{
                    var obj=tr.GetObject(id,OpenMode.ForRead,false);var dict=obj as DBDictionary;if(dict!=null){foreach(DBDictionaryEntry entry in dict)q.Enqueue(entry.Value);continue;}
                    var field=obj as Field;if(field==null){r.Failures++;continue;}r.FieldIds.Add(id);
                    var es=field.EvaluationStatus.Status;if(es==FieldEvaluationStatus.NotYetEvaluated)r.HadSuspect=true;else if(es!=FieldEvaluationStatus.Success)r.HadError=true;
                    string code=field.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);if(diagnostic)r.Diagnostic.Add("Field #"+id.Handle+" · "+es+" · "+code);
                    foreach(ulong token in NativeFields.ObjectTokens(code)){ObjectId source;if(x.Ids.TryGetValue(token,out source)){r.Ids.Add(source);r.RawIds.Add(source);}else r.Missing++;}
                    Field[] children=field.GetChildren();if(children!=null)foreach(var child in children)using(child){if(!child.ObjectId.IsNull)q.Enqueue(child.ObjectId);else r.Failures++;}
                }catch{r.Failures++;}
            }
            if(graph!=null&&(graph.Get(owner.Handle.ToString())!=null||extra!=null&&extra.Any(id=>!id.IsNull))){var evidence=graph.FromOwnerAndRoots(owner.Handle.ToString(),(extra??new ObjectId[0]).Where(id=>!id.IsNull).Select(id=>id.Handle.ToString()));if(!evidence.StructureValid||!evidence.Native&&r.HasNative){r.Failures++;r.HadSuspect=true;if(diagnostic)r.Diagnostic.Add(HgpText.T("Cấu trúc DXF chưa xác minh; giữ kết quả đọc CAD có sẵn.","DXF structure unverified; retaining managed CAD observations."));}
              else if(evidence.Native||evidence.Missing>0){
                r.Ids.Clear();r.RawIds.Clear();r.HasNative=r.HasNative||evidence.Native;r.Missing=evidence.Missing;
                foreach(string handle in evidence.References){ObjectId obj;if(x.Handles.TryGetValue(handle,out obj)){r.Ids.Add(obj);r.RawIds.Add(obj);}else r.Missing++;}
            }}
            if(!r.HasNative&&xdata){
                try{using(var xd=owner.GetXDataForApplication("HNL_ATT_LINK_V1"))if(xd!=null)foreach(TypedValue t in xd){if(t.TypeCode!=(int)DxfCode.ExtendedDataHandle)continue;ObjectId id;if(x.Handles.TryGetValue(Convert.ToString(t.Value,CultureInfo.InvariantCulture),out id)){r.Ids.Add(id);r.RawIds.Add(id);}else r.Missing++;}}catch{r.Failures++;}
            }return r;
        }
        internal static void Run(Document doc,bool diagnostics){
            var db=doc.Database;var ed=doc.Editor;var implied=ed.SelectImplied();ObjectId[] prior=implied.Status==PromptStatus.OK&&implied.Value!=null?implied.Value.GetObjectIds():new ObjectId[0];bool applied=false;
            try{
                ObjectId[] targets=prior.Where(id=>id.ObjectClass.DxfName=="INSERT").Distinct().ToArray();
                if(targets.Length==0){var opt=new PromptSelectionOptions{MessageForAdding=HgpText.T("\nChọn Block ATT: ","\nSelect block attributes: ")};var sel=ed.GetSelection(opt,new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"INSERT")}));if(sel.Status!=PromptStatus.OK||sel.Value==null)return;targets=sel.Value.GetObjectIds();}
                string tag=null;if(!diagnostics){var opt=new PromptKeywordOptions(HgpText.T("\nLọc theo [All/Tag] <All>: ","\nFilter by [All/Tag] <All>: ")){AllowNone=true};opt.Keywords.Add("All");opt.Keywords.Add("Tag");opt.Keywords.Default="All";var c=ed.GetKeywords(opt);if(c.Status==PromptStatus.Cancel||c.Status==PromptStatus.Error)return;if(c.StringResult=="Tag"){var t=ed.GetString(new PromptStringOptions(HgpText.T("\nTên TAG: ","\nTAG name: ")){AllowSpaces=true});if(t.Status!=PromptStatus.OK)return;tag=t.StringResult;}}
                DxfFieldGraph graph=null;if(System.Windows.MessageBox.Show(HgpText.T("Kiểm tra sâu con trỏ DXF bằng bản sao tạm cục bộ, không gửi mạng và tự xóa sau khi đọc?","Deeply audit DXF references using a local temporary copy, with no network transmission and automatic deletion after reading?"),"BAS C# TEST",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)==System.Windows.MessageBoxResult.Yes)graph=NativeDxfSnapshot.Read(doc);
                var output=new HashSet<ObjectId>();var outside=new HashSet<ObjectId>();int miss=0,fail=0,rejected=0,match=0,linked=0,blockFields=0,valid=0;
                using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                    var ix=Index(db,tr);
                    foreach(var id in targets.Distinct()){
                        var b=tr.GetObject(id,OpenMode.ForRead,false) as BlockReference;if(b==null||!diagnostics&&!ix.Active.Contains(id))continue;
                        var atts=b.AttributeCollection.Cast<ObjectId>().ToArray();if(atts.Length==0&&!diagnostics)continue;
                        output.Add(id);valid++;
                        if(diagnostics)ed.WriteMessage("\nBLOCK "+b.Name+" #"+b.Handle+" · layout "+(ix.Active.Contains(id)?HgpText.T("hiện tại","current"):HgpText.T("khác","other"))+" ATT="+atts.Length);
                        var scan=atts.ToList();if(tag==null)scan.Insert(0,id);
                        foreach(var aid in scan){var owner=tr.GetObject(aid,OpenMode.ForRead,false);var att=owner as AttributeReference;
                            if(tag!=null&&(att==null||!string.Equals(att.Tag,tag,StringComparison.OrdinalIgnoreCase)))continue;
                            if(att!=null)match++;var refs=Read(owner,ix,tr,null,att!=null||diagnostics,graph,diagnostics);if(att!=null&&refs.Ids.Count>0)linked++;if(att==null&&refs.HasNative)blockFields++;
                            miss+=refs.Missing;fail+=refs.Failures;
                            if(diagnostics){ed.WriteMessage("\n  "+(att==null?"INSERT":att.Tag)+" #"+owner.Handle+" Field="+refs.HasNative+" refs="+refs.Ids.Count+" raw="+refs.RawIds.Count+" unresolved="+refs.Missing+" failures="+refs.Failures);foreach(var line in refs.Diagnostic)ed.WriteMessage("\n    "+line);foreach(var source in refs.RawIds){ObjectId parent;bool selectable=ix.Parent.TryGetValue(source,out parent);ed.WriteMessage("\n    "+source.ObjectClass.DxfName+" #"+source.Handle+" → "+(selectable?parent.ObjectClass.DxfName+" #"+parent.Handle+" · "+(ix.Active.Contains(parent)?HgpText.T("layout hiện tại","current layout"):HgpText.T("layout khác","other layout")):HgpText.T("không chọn được (định nghĩa/đối tượng con)","not selectable (definition/subentity)")));}}
                            foreach(var source in refs.Ids){ObjectId parent;if(!ix.Parent.TryGetValue(source,out parent)){rejected++;continue;}if(ix.Active.Contains(parent))output.Add(parent);else outside.Add(parent);}
                        }
                    }tr.Commit();
                }
                if(!diagnostics&&valid>0){ed.SetImpliedSelection(output.ToArray());applied=true;}
                ed.WriteMessage("\nHGP BAS C# TEST: Block "+valid+HgpText.T("; đối tượng ","; objects ")+output.Count+"; ATT "+match+HgpText.T("; ATT có link ","; linked attributes ")+linked+"; Field INSERT "+blockFields+HgpText.T("; khác layout ","; other layout ")+outside.Count+"; unresolved "+miss+HgpText.T("; lỗi ","; errors ")+fail+HgpText.T("; loại ","; excluded ")+rejected+".");
                ed.WriteMessage(graph==null?HgpText.T("\nC# TEST đọc Field code và XData; chưa chứng minh đủ mọi con trỏ DXF 331/97.","\nC# TEST reads field codes and XData; not all DXF 331/97 references are verified."):HgpText.T("\nĐã đọc bằng bản sao DXF tạm, kiểm tra đếm con trỏ 331/97 và Field con. Chưa nghiệm thu AutoCAD thực tế.","\nRead temporary DXF, counting 331/97 references and child fields. Live AutoCAD acceptance pending."));
            }finally{
                if(!diagnostics&&!applied)try{ed.SetImpliedSelection(prior.Where(id=>!id.IsNull&&id.IsValid&&!id.IsErased&&id.Database==db).ToArray());}catch{ed.WriteMessage(HgpText.T("\nKhông khôi phục được lựa chọn ban đầu.","\nUnable to restore original selection."));}
            }
        }
    }
}
