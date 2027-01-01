using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal static class NativeRepairPreviewCad {
        static ObjectId Resolve(Database db,string h){ulong n;if(!ulong.TryParse(h,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out n)||n==0||n>long.MaxValue)throw new InvalidOperationException("Handle không hợp lệ.");var id=db.GetObjectId(false,new Handle((long)n),0);if(id.IsNull||!id.IsValid||id.IsErased)throw new InvalidOperationException("Không xác minh được đối tượng.");return id;}
        static ulong Id(Database db,string h){return unchecked((ulong)Resolve(db,h).OldIdPtr.ToInt64());}
        static string Code(Field f){return f.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);}
        static RestrictedRepairPlan Prove(Database db,DxfFieldGraph graph,Field field,DxfFieldEvidence proof){
            if(!proof.Native||proof.Fields.Length==0)return null;bool childOk=true;int dead=0;var live=new List<ulong>();
            foreach(string key in proof.Fields){var r=graph.Get(key);if(r==null||!r.IsField){childOk=false;break;}
                if(r.DeclaredChildren.GetValueOrDefault()!=r.Children.Count||r.Children.Any(h=>graph.Get(h)==null)){childOk=false;break;}
                if(r.Children.Count==0){if(!r.DeclaredReferences.HasValue&&r.References.Count>0){childOk=false;break;}
                    dead+=Math.Max(0,r.DeclaredReferences.GetValueOrDefault()-r.References.Count);
                    foreach(var h in r.References){if(graph.Get(h)==null)dead++;else live.Add(Id(db,h));}
                }}
            return RestrictedRepair.Prove(Code(field),live,dead,childOk);
        }
        static void Add(Document doc,Transaction tr,DxfFieldGraph graph,List<RepairBatchItem> output,Entity owner,ObjectId root,bool diagnostics,int row=-1,int col=-1,int content=-1){
            if(root.IsNull)return;var db=doc.Database;var field=tr.GetObject(root,OpenMode.ForRead,false) as Field;if(field==null)return;
            // An indexed Table slot identifies its own root; never use a table-wide graph as a substitute.
            var evidence=row>=0?graph.Walk(root.Handle.ToString()):graph.FromOwner(owner.Handle.ToString());if(!evidence.Fields.Contains(root.Handle.ToString(),StringComparer.OrdinalIgnoreCase))return;
            var plan=Prove(db,graph,field,evidence);if(plan==null)return;
            var item=new RepairBatchItem(owner.Handle.ToString(),root.Handle.ToString(),plan,row,col,content);output.Add(item);
            if(diagnostics)doc.Editor.WriteMessage("\n#"+item.Key+" | Bỏ "+plan.Removed+" tham chiếu mất; giữ "+plan.Surviving.Length+".\nTrước: "+plan.Original+"\nSau: "+plan.Replacement);
        }
        static List<RepairBatchItem> Plan(Document doc,ObjectId[] ids,bool diagnostics){
            var ed=doc.Editor;var db=doc.Database;var graph=NativeDxfSnapshot.Read(doc);var result=new List<RepairBatchItem>();int slots=0;
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids.Distinct())try{
                    var owner=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(owner==null||owner.OwnerId!=db.CurrentSpaceId)continue;
                    var table=owner as Table;if(table!=null){var local=new List<RepairBatchItem>();
                        if((long)table.Rows.Count*table.Columns.Count>100000)throw new InvalidOperationException("Bảng quá lớn; chọn phạm vi nhỏ hơn.");
                        for(int r=0;r<table.Rows.Count;r++)for(int c=0;c<table.Columns.Count;c++){var items=table.Cells[r,c].Contents;for(int j=0;j<items.Count;j++){if(++slots>100000)throw new InvalidOperationException("Quá nhiều nội dung ô; chia phạm vi.");try{Add(doc,tr,graph,local,owner,items[j].FieldId,diagnostics,r,c,j);}catch(System.Exception ex){if(diagnostics)ed.WriteMessage("\nBỏ ô "+(r+1)+":"+(c+1)+" nội dung "+(j+1)+": "+ex.Message);}}}
                        result.AddRange(local);
                    }else if(owner is DBText||owner is MText)Add(doc,tr,graph,result,owner,owner.GetField(),diagnostics);
                }catch(System.Exception ex){if(diagnostics)ed.WriteMessage("\nKhông đủ căn cứ sửa #"+id.Handle+": "+ex.Message);}
                tr.Commit();
            }return result;
        }
        static void VerifyOwners(Document doc,IEnumerable<RepairBatchItem> items){
            var db=doc.Database;using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var item in items){var owner=tr.GetObject(Resolve(db,item.Owner),OpenMode.ForRead,false) as Entity;if(owner==null||owner.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Đích đổi không gian.");
                    ObjectId actual;if(item.IsTable){var table=owner as Table;if(table==null||item.Row>=table.Rows.Count||item.Column>=table.Columns.Count||item.Content>=table.Cells[item.Row,item.Column].Contents.Count)throw new InvalidOperationException("Ô đích đã đổi.");actual=table.Cells[item.Row,item.Column].Contents[item.Content].FieldId;}
                    else{if(!(owner is DBText||owner is MText))throw new InvalidOperationException("Đích đã đổi kiểu.");actual=owner.GetField();}
                    if(actual!=Resolve(db,item.Field))throw new InvalidOperationException("Field đích đã đổi.");var layer=tr.GetObject(owner.LayerId,OpenMode.ForRead,false) as LayerTableRecord;if(layer==null||layer.IsLocked)throw new InvalidOperationException("Đích trên Layer khóa.");
                }tr.Commit();}
        }
        internal static void Run(Document doc,bool mayApply=false,bool dark=true){
            var ed=doc.Editor;var db=doc.Database;var sel=ed.GetSelection(new PromptSelectionOptions{MessageForAdding="\nChọn Text/MText/Table để xem trước sửa Field tổng: "},new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"TEXT,MTEXT,ACAD_TABLE")}));if(sel.Status!=PromptStatus.OK||sel.Value==null)return;
            if(System.Windows.MessageBox.Show("CFE cần DXF tạm cục bộ để đối chiếu con trỏ; không gửi mạng, tự xóa. Chưa ghi dữ liệu trước khi xác nhận. Tiếp tục?","HGP CFE C# TEST",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
            var ids=sel.Value.GetObjectIds().Distinct().ToArray();var plans=Plan(doc,ids,true);int skipped=ids.Length-plans.Select(p=>p.Owner).Distinct().Count();
            var ui=new RepairPlanWindow(plans,skipped,mayApply,dark);CadApp.ShowModalWindow(ui);
            if(!ui.Confirmed||!mayApply){ed.WriteMessage("\nCFE C# xem trước: "+plans.Count+" phương án; "+skipped+" đối tượng không có phương án. Chưa ghi thay đổi.");return;}
            var chosen=ui.Selected;int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException("Cần UNDO đầy đủ, không đang có nhóm UNDO.");
            var keys=new HashSet<string>(chosen.Select(x=>x.Key),StringComparer.Ordinal);var fresh=Plan(doc,ids,false).Where(p=>keys.Contains(p.Key)).ToArray();if(!RepairBatchGuard.Same(chosen,fresh))throw new InvalidOperationException("Nguồn hoặc phương án đã đổi; chạy xem trước lại.");
            VerifyOwners(doc,chosen); // Close owning entities before Field.SetFieldCode per ObjectARX guidance.
            using(var tr=db.TransactionManager.StartTransaction()){
                foreach(var item in chosen){var field=tr.GetObject(Resolve(db,item.Field),OpenMode.ForWrite,false) as Field;if(field==null||Code(field)!=item.Plan.Original)throw new InvalidOperationException("Field đã đổi; giao dịch hủy toàn bộ.");
                    field.SetFieldCode(item.Plan.Replacement);field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success||Code(field)!=item.Plan.Replacement||!NativeFields.ObjectTokens(Code(field)).OrderBy(x=>x).SequenceEqual(item.Plan.Surviving.Distinct().OrderBy(x=>x)))throw new InvalidOperationException("Không xác minh được Field sau sửa; giao dịch hủy toàn bộ.");
                }tr.Commit();}
            ed.Regen();ed.WriteMessage("\nCFE C# TEST: đã sửa "+chosen.Length+" Field tổng theo phương án xác nhận, "+(plans.Count-chosen.Length)+" phương án chưa chọn; "+skipped+" đối tượng không có phương án.");
        }
    }
}
