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
        static List<RepairBatchItem> Plan(Document doc,ObjectId[] ids,bool diagnostics){
            var ed=doc.Editor;var db=doc.Database;var graph=NativeDxfSnapshot.Read(doc);var result=new List<RepairBatchItem>();
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids.Distinct()){
                    try{
                        var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null||e.OwnerId!=db.CurrentSpaceId||!(e is DBText||e is MText))continue;
                        var proof=graph.FromOwner(id.Handle.ToString());if(!proof.Native||proof.Fields.Length==0)continue;
                        bool childOk=true;int dead=0;var live=new List<ulong>();
                        foreach(string key in proof.Fields){var r=graph.Get(key);if(r==null||!r.IsField){childOk=false;break;}
                            if(r.DeclaredChildren.GetValueOrDefault()!=r.Children.Count||r.Children.Any(h=>graph.Get(h)==null)){childOk=false;break;}
                            if(r.Children.Count==0){if(!r.DeclaredReferences.HasValue&&r.References.Count>0){childOk=false;break;}
                                dead+=Math.Max(0,r.DeclaredReferences.GetValueOrDefault()-r.References.Count);
                                foreach(var h in r.References){if(graph.Get(h)==null)dead++;else live.Add(Id(db,h));}
                            }
                        }
                        ObjectId root=e.GetField();if(root.IsNull)continue;var field=tr.GetObject(root,OpenMode.ForRead,false) as Field;if(field==null)continue;
                        var plan=RestrictedRepair.Prove(Code(field),live,dead,childOk);if(plan==null)continue;
                        result.Add(new RepairBatchItem(id.Handle.ToString(),root.Handle.ToString(),plan));if(diagnostics)ed.WriteMessage("\n#"+id.Handle+" | Bỏ "+plan.Removed+" tham chiếu mất; giữ "+plan.Surviving.Length+" tham chiếu đã chứng minh.\nTrước: "+plan.Original+"\nSau: "+plan.Replacement);
                    }catch(System.Exception ex){if(diagnostics)ed.WriteMessage("\nKhông đủ căn cứ sửa #"+id.Handle+": "+ex.Message);}
                }tr.Commit();
            }return result;
        }
        internal static void Run(Document doc,bool mayApply=false,bool dark=true){
            var ed=doc.Editor;var db=doc.Database;var sel=ed.GetSelection(new PromptSelectionOptions{MessageForAdding="\nChọn Text/MText để xem trước sửa Field tổng: "},new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"TEXT,MTEXT")}));if(sel.Status!=PromptStatus.OK||sel.Value==null)return;
            if(System.Windows.MessageBox.Show("CFE cần DXF tạm cục bộ để đối chiếu con trỏ; không gửi mạng, tự xóa. Chưa ghi dữ liệu trước khi xác nhận. Tiếp tục?","HGP CFE C# TEST",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
            var ids=sel.Value.GetObjectIds().Distinct().ToArray();var plans=Plan(doc,ids,true);int skipped=ids.Length-plans.Count;
            var ui=new RepairPlanWindow(plans,skipped,mayApply,dark);CadApp.ShowModalWindow(ui);
            if(!ui.Confirmed||!mayApply){ed.WriteMessage("\nCFE C# xem trước: "+plans.Count+" phương án; "+skipped+" bỏ qua. Chưa ghi thay đổi.");return;}
            int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException("Cần UNDO đầy đủ, không đang có nhóm UNDO.");
            // Re-read exact local evidence after user review. Any change rejects whole batch.
            var fresh=Plan(doc,ids,false);if(!RepairBatchGuard.Same(plans,fresh))throw new InvalidOperationException("Nguồn hoặc phương án đã đổi; chạy xem trước lại.");
            using(var tr=db.TransactionManager.StartTransaction()){
                foreach(var item in plans){
                    var owner=tr.GetObject(Resolve(db,item.Owner),OpenMode.ForRead,false) as Entity;if(owner==null||owner.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Đích đổi không gian.");
                    var fieldId=Resolve(db,item.Field);if(owner.GetField()!=fieldId)throw new InvalidOperationException("Field đích đã đổi.");
                    var layer=tr.GetObject(owner.LayerId,OpenMode.ForRead,false) as LayerTableRecord;if(layer==null||layer.IsLocked)throw new InvalidOperationException("Đích trên Layer khóa.");
                    var field=tr.GetObject(fieldId,OpenMode.ForWrite,false) as Field;if(field==null||Code(field)!=item.Plan.Original)throw new InvalidOperationException("Field đã đổi; giao dịch hủy toàn bộ.");
                    field.SetFieldCode(item.Plan.Replacement);field.Evaluate((int)FieldEvaluationContext.Preview,db);
                    if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success||Code(field)!=item.Plan.Replacement||!NativeFields.ObjectTokens(Code(field)).OrderBy(x=>x).SequenceEqual(item.Plan.Surviving.Distinct().OrderBy(x=>x)))throw new InvalidOperationException("Không xác minh được Field sau sửa; giao dịch hủy toàn bộ.");
                }tr.Commit();}
            ed.Regen();ed.WriteMessage("\nCFE C# TEST: đã sửa "+plans.Count+" Field tổng theo phương án xác nhận, bỏ qua "+skipped+".");
        }
    }
}
