using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
namespace HNL.HGP {
    internal static class NativeRepairPreviewCad {
        static ulong Id(Database db,string h){ulong n;if(!ulong.TryParse(h,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out n)||n==0||n>long.MaxValue)throw new InvalidOperationException("Handle không hợp lệ.");var id=db.GetObjectId(false,new Handle((long)n),0);if(id.IsNull||!id.IsValid||id.IsErased)throw new InvalidOperationException("Không xác minh được nguồn.");return unchecked((ulong)id.OldIdPtr.ToInt64());}
        internal static void Run(Document doc){
            var ed=doc.Editor;var db=doc.Database;var sel=ed.GetSelection(new PromptSelectionOptions{MessageForAdding="\nChọn Text/MText để xem trước sửa Field tổng: "},new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"TEXT,MTEXT")}));if(sel.Status!=PromptStatus.OK||sel.Value==null)return;
            if(System.Windows.MessageBox.Show("Xem trước sửa CFE cần DXF tạm cục bộ để đối chiếu con trỏ; không gửi mạng, tự xóa. Không sửa dữ liệu ở chế độ này. Tiếp tục?","HGP CFE C# TEST",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
            var graph=NativeDxfSnapshot.Read(doc);int ok=0,skip=0;
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in sel.Value.GetObjectIds()){
                    try{
                        var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null||e.OwnerId!=db.CurrentSpaceId){skip++;continue;}
                        var proof=graph.FromOwner(id.Handle.ToString());if(!proof.Native||proof.Fields.Length==0){skip++;continue;}
                        bool childOk=true;int dead=0;var live=new List<ulong>();
                        foreach(string key in proof.Fields){var r=graph.Get(key);if(r==null||!r.IsField){childOk=false;break;}
                            if(r.DeclaredChildren.GetValueOrDefault()!=r.Children.Count||r.Children.Any(h=>graph.Get(h)==null)){childOk=false;break;}
                            if(r.Children.Count==0){if(!r.DeclaredReferences.HasValue&&r.References.Count>0){childOk=false;break;}
                                dead+=Math.Max(0,r.DeclaredReferences.GetValueOrDefault()-r.References.Count);
                                foreach(var h in r.References){if(graph.Get(h)==null)dead++;else live.Add(Id(db,h));}
                            }
                        }
                        ObjectId root=e.GetField();if(root.IsNull){skip++;continue;}var field=tr.GetObject(root,OpenMode.ForRead,false) as Field;if(field==null){skip++;continue;}
                        string code=field.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);var plan=RestrictedRepair.Prove(code,live,dead,childOk);
                        if(plan==null){skip++;continue;}
                        ok++;ed.WriteMessage("\n#"+id.Handle+" | Bỏ "+plan.Removed+" tham chiếu mất; giữ "+plan.Surviving.Length+" tham chiếu đã chứng minh.\nTrước: "+plan.Original+"\nSau: "+plan.Replacement);
                    }catch(System.Exception ex){skip++;ed.WriteMessage("\nKhông đủ căn cứ sửa #"+id.Handle+": "+ex.Message);}
                }tr.Commit();
            }
            ed.WriteMessage("\nCFE C# xem trước: "+ok+" phương án; "+skip+" bỏ qua. Chưa ghi thay đổi. Sửa thực tế và Table nhiều ô vẫn dùng lệnh gốc cho đến nghiệm thu native.");
        }
    }
}
