using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal static class NativeTktCad {
        internal static void Run(Document doc,bool dark=true){
            var db=doc.Database;var ed=doc.Editor;int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException("Cần UNDO đầy đủ, không có nhóm UNDO đang mở.");
            var implied=ed.SelectImplied();var sel=implied.Status==PromptStatus.OK?implied:ed.GetSelection();if(sel.Status!=PromptStatus.OK||sel.Value==null)return;var ids=sel.Value.GetObjectIds().Distinct().ToArray();
            var measures=Commands.ReadRows(db,ids).Where(x=>x.Included).ToDictionary(x=>x.Handle,StringComparer.Ordinal);var src=new List<TktSource>();
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids){MeasureRow m;if(!measures.TryGetValue(id.Handle.ToString(),out m))continue;var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null||e.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Nguồn khác không gian hiện tại.");
                    Point3d center;try{var ex=e.GeometricExtents;center=new Point3d((ex.MinPoint.X+ex.MaxPoint.X)/2,(ex.MinPoint.Y+ex.MaxPoint.Y)/2,0);}catch{var block=e as BlockReference;center=block==null?Point3d.Origin:block.Position;}
                    string name=e.Layer;if(e is DBText)name=((DBText)e).TextString;else if(e is MText)name=((MText)e).Text;
                    string lp=e is Arc?"ArcLength":e is Circle?"Circumference":m.Length.HasValue?"Length":null;
                    var attrs=new List<FormulaAttribute>();var br=e as BlockReference;if(br!=null)foreach(ObjectId aid in br.AttributeCollection){var at=tr.GetObject(aid,OpenMode.ForRead,false) as AttributeReference;if(at!=null)attrs.Add(new FormulaAttribute(at.Tag,at.TextString,unchecked((ulong)aid.OldIdPtr.ToInt64())));}
                    string blockName=null;if(br!=null){var def=(BlockTableRecord)tr.GetObject(br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord,OpenMode.ForRead);blockName=def.Name;}
                    src.Add(new TktSource(unchecked((ulong)id.OldIdPtr.ToInt64()),m.Handle,name,e.Layer,center.X,center.Y,m.Area,m.Length,m.Volume,lp,attrs,blockName));
                }tr.Commit();}
            var w=new TktNativeWindow(src,dark);CadApp.ShowModalWindow(w);if(w.ExcelRequested){NativeExcelCad.Run(doc);return;}TktTablePlan plan=w.Plan;
            if(w.BlockTableRequested){var blockWindow=new BlockTableWindow(src,dark);CadApp.ShowModalWindow(blockWindow);if(!blockWindow.Confirmed||blockWindow.Plan==null)return;plan=blockWindow.Plan;}
            else if(!w.Confirmed||plan==null)return;
            var pos=ed.GetPoint("\nChọn vị trí bảng: ");if(pos.Status!=PromptStatus.OK)return;
            var point=pos.Value.TransformBy(ed.CurrentUserCoordinateSystem);
            // The transaction owns all new table/field objects. No original source objects are written.
            using(var tr=db.TransactionManager.StartTransaction()){
                foreach(var id in ids)if(id.IsNull||!id.IsValid||id.IsErased||id.Database!=db)throw new InvalidOperationException("Nguồn đã thay đổi; tạo lại bản xem trước.");
                var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);
                using(var table=new Table()){
                    table.SetDatabaseDefaults(db);table.TableStyle=db.Tablestyle;table.Position=point;table.SetSize(plan.Rows.Length+(plan.HasTotal?3:2),plan.Columns.Length);double h=Math.Max(db.Textsize,0.01);table.SetRowHeight(h*2.0);table.SetColumnWidth(h*16.0);
                    space.AppendEntity(table);tr.AddNewlyCreatedDBObject(table,true);table.Cells[0,0].TextString=plan.Title;
                    for(int c=0;c<plan.Columns.Length;c++){table.Cells[1,c].TextString=plan.Columns[c].Header;for(int r=0;r<plan.Rows.Length;r++)WriteCell(db,tr,table,r+2,c,plan.Rows[r][c]);if(plan.HasTotal)WriteCell(db,tr,table,plan.Rows.Length+2,c,plan.Total[c]);}
                    table.GenerateLayout();
                }tr.Commit();
            }
            ed.Regen();ed.WriteMessage("\nHGP TKT C# TEST: đã tạo bảng riêng.");
        }
        static void WriteCell(Database db,Transaction tr,Table table,int r,int c,TktCell cell){
            if(cell.Field==null){table.Cells[r,c].TextString=cell.Text;return;}
            using(var field=new Field(cell.Field)){
                db.AddDBObject(field);tr.AddNewlyCreatedDBObject(field,true);table.SetFieldId(r,c,field.ObjectId);if(table.FieldId(r,c)!=field.ObjectId)throw new InvalidOperationException("Field ô bảng không khớp.");field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException("Không xác minh được Field tại ô "+(r+1)+":"+(c+1));
            }
        }
    }
}
