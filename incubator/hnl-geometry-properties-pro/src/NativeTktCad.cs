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
        sealed class ConfigMemory {public TktConfig Config=TktConfig.Defaults();}
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Database,ConfigMemory> configs=new System.Runtime.CompilerServices.ConditionalWeakTable<Database,ConfigMemory>();
        static List<TktSource> ReadSource(Database db,IEnumerable<ObjectId> ids,out List<string> styles){
            var bounded=ids.Take(10001).ToArray();if(bounded.Length>10000)throw new InvalidOperationException(HgpText.T("Quá nhiều đối tượng; chia phạm vi thống kê.","Too many objects; divide the takeoff selection."));ids=bounded;
            var measures=Commands.ReadRows(db,ids).Where(x=>x.Included).ToDictionary(x=>x.Handle,StringComparer.Ordinal);var src=new List<TktSource>();styles=new List<string>();
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var styleTable=(TextStyleTable)tr.GetObject(db.TextStyleTableId,OpenMode.ForRead);foreach(ObjectId sid in styleTable){var st=(TextStyleTableRecord)tr.GetObject(sid,OpenMode.ForRead);if(!string.IsNullOrWhiteSpace(st.Name)&&!st.Name.Contains("|"))styles.Add(st.Name);}
                foreach(var id in ids){MeasureRow m;if(!measures.TryGetValue(id.Handle.ToString(),out m))continue;var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null||e.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException(HgpText.T("Nguồn khác không gian hiện tại.","Source is outside the current space."));
                    bool hasCenter=true;Point3d center;try{var ex=e.GeometricExtents;center=new Point3d((ex.MinPoint.X+ex.MaxPoint.X)/2,(ex.MinPoint.Y+ex.MaxPoint.Y)/2,0);}catch{hasCenter=false;var block=e as BlockReference;center=block==null?Point3d.Origin:block.Position;}
                    string name=e.Layer;if(e is DBText)name=((DBText)e).TextString;else if(e is MText)name=((MText)e).Contents;
                    string lp=m.LengthProperty;
                    var attrs=new List<FormulaAttribute>();var br=e as BlockReference;if(br!=null)foreach(ObjectId aid in br.AttributeCollection){var at=tr.GetObject(aid,OpenMode.ForRead,false) as AttributeReference;if(at!=null)attrs.Add(new FormulaAttribute(at.Tag,at.TextString,unchecked((ulong)aid.OldIdPtr.ToInt64())));}
                    string blockName=null;if(br!=null){var def=(BlockTableRecord)tr.GetObject(br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord,OpenMode.ForRead);blockName=def.Name;}
                    src.Add(new TktSource(unchecked((ulong)id.OldIdPtr.ToInt64()),m.Handle,name,e.Layer,center.X,center.Y,m.Area,m.FieldLength,m.Volume,lp,attrs,blockName,e is DBText||e is MText,hasCenter,m.Length));
                }tr.Commit();}
            return src;
        }
        internal static void Run(Document doc,bool dark=true,double? initialScale=null){
            var db=doc.Database;var ed=doc.Editor;int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException(HgpText.T("Cần UNDO đầy đủ, không có nhóm UNDO đang mở.","Full UNDO required with no open UNDO group."));
            var memory=configs.GetValue(db,_=>new ConfigMemory());var config=memory.Config.Clone();if(initialScale.HasValue)config.Set("*GEOMSCALEFACTOR*",initialScale.Value);
            var implied=ed.SelectImplied();var ids=(implied.Status==PromptStatus.OK&&implied.Value!=null?implied.Value.GetObjectIds():new ObjectId[0]).Distinct().ToList();TktNativeWindow w;List<TktSource> src;List<string> styles;
            while(true){
                ids.RemoveAll(id=>id.IsNull||!id.IsValid||id.IsErased||id.Database!=db);src=ReadSource(db,ids,out styles);w=new TktNativeWindow(src,dark,styles,config);CadApp.ShowModalWindow(w);
                if(w.SelectionAction==0)break;config=w.WorkingConfig;memory.Config=config.Clone();var sel=ed.GetSelection(new PromptSelectionOptions{MessageForAdding=w.SelectionAction<0?HgpText.T("\nChọn đối tượng cần bỏ: ","\nSelect objects to remove: "):HgpText.T("\nQuét chọn đối tượng: ","\nSelect objects: ")});if(sel.Status!=PromptStatus.OK||sel.Value==null)continue;if(w.SelectionAction==2)ids.Clear();var picked=new HashSet<ObjectId>(sel.Value.GetObjectIds());if(w.SelectionAction<0)ids.RemoveAll(picked.Contains);else{var existing=new HashSet<ObjectId>(ids);foreach(var id in sel.Value.GetObjectIds())if(existing.Add(id))ids.Add(id);}
            }
            if(w.Confirmed||w.BlockTableRequested||w.AnnotationRequested!=0||w.ExcelRequested)memory.Config=w.WorkingConfig;
            if(w.ExcelRequested){NativeExcelCad.Run(doc);return;}TktTablePlan plan=w.Plan;BlockAnnotationWindow annotation=null;TagSample tagSample=null;
            if(w.BlockTableRequested){
                ids=ids.Where(id=>id.ObjectClass.DxfName=="INSERT").ToList();src=ReadSource(db,ids,out styles);TktSource external=null;var btConfig=memory.Config.Clone();
                if(!src.Any(r=>!string.IsNullOrWhiteSpace(r.BlockName)&&r.Attributes.Length>0)){var picked=NativeTagCad.SelectSample(doc);if(picked==null)return;external=ReadSource(db,new[]{picked.Source},out styles).Single();}
                while(true){var blockWindow=new BlockTableWindow(src,dark,btConfig,external);CadApp.ShowModalWindow(blockWindow);if(blockWindow.SavedConfig!=null){btConfig=blockWindow.SavedConfig;memory.Config=btConfig.Clone();}
                    if(blockWindow.SampleRequested){var picked=NativeTagCad.SelectSample(doc);if(picked!=null)external=ReadSource(db,new[]{picked.Source},out styles).Single();continue;}
                    if(blockWindow.RescanRequested){var sel=ed.GetSelection(new PromptSelectionOptions{MessageForAdding=HgpText.T("\nQuét chọn Block Attribute: ","\nSelect block attributes: ")},new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"INSERT")}));if(sel.Status==PromptStatus.OK&&sel.Value!=null){ids=sel.Value.GetObjectIds().Distinct().ToList();src=ReadSource(db,ids,out styles);}continue;}
                    if(!blockWindow.Confirmed||blockWindow.Plan==null)return;plan=blockWindow.Plan;break;}
            }
            else if(w.AnnotationRequested!=0){if(w.AnnotationRequested==2){tagSample=NativeTagCad.SelectSample(doc);if(tagSample==null)return;}annotation=new BlockAnnotationWindow(src,w,tagSample==null?null:tagSample.Attributes,tagSample==null?"":tagSample.Name,dark);CadApp.ShowModalWindow(annotation);if(annotation.SavedConfig!=null)memory.Config=annotation.SavedConfig;if(!annotation.Confirmed||annotation.Plan==null)return;if(!annotation.UseSample)tagSample=null;plan=annotation.Plan;}
            else if(!w.Confirmed||plan==null)return;
            if(plan.FormulaErrors>0)throw new InvalidOperationException(HgpText.T("Còn công thức lỗi; chưa tạo bảng.","Formula errors remain; table not created."));
            var pos=ed.GetPoint(HgpText.T("\nChọn vị trí bảng: ","\nChoose table position: "));if(pos.Status!=PromptStatus.OK)return;
            var point=pos.Value.TransformBy(ed.CurrentUserCoordinateSystem);List<string> freshStyles;var fresh=ReadSource(db,ids,out freshStyles);if(!TktSnapshot.Same(src,fresh))throw new InvalidOperationException(HgpText.T("Nguồn đã thay đổi sau xem trước; chạy lại.","Source changed after preview. Run again."));
            // All generated annotations, style, table and Fields share one transaction; original entities untouched.
            string phase=HgpText.T("kiểm tra nguồn","verify source");try{using(var tr=db.TransactionManager.StartTransaction()){
                foreach(var id in ids)if(id.IsNull||!id.IsValid||id.IsErased||id.Database!=db)throw new InvalidOperationException(HgpText.T("Nguồn đã thay đổi; tạo lại bản xem trước.","Source changed. Rebuild preview."));
                var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);
                var styleTable=(TextStyleTable)tr.GetObject(db.TextStyleTableId,OpenMode.ForRead);if(!styleTable.Has(w.StyleName))throw new InvalidOperationException(HgpText.T("Kiểu chữ đã đổi; chọn lại.","Text style changed. Select again."));ObjectId textStyle=styleTable[w.StyleName];
                phase=HgpText.T("tạo ký hiệu","create annotations");var names=new Dictionary<string,ObjectId>(StringComparer.Ordinal);Dictionary<string,Dictionary<string,ObjectId>> tagRefs=null;if(annotation!=null)tagRefs=NativeTagCad.Create(db,tr,space,src.ToArray(),annotation.AnnotationColumns,plan,annotation.FieldPlan,tagSample,point,w.ObjectHeight,textStyle);else if(plan.RowKeys!=null){var byKey=src.ToDictionary(x=>x.Key,StringComparer.Ordinal);for(int i=0;i<plan.RowKeys.Length;i++){var row=byKey[plan.RowKeys[i]];if(row.IsText)continue;using(var note=new MText()){note.SetDatabaseDefaults(db);note.TextStyleId=textStyle;note.TextHeight=w.ObjectHeight;note.Attachment=AttachmentPoint.MiddleCenter;note.Location=row.HasCenter?new Point3d(row.X,row.Y,0):point;note.Width=0;note.Contents=EscapeMText(plan.Names[i]);space.AppendEntity(note);tr.AddNewlyCreatedDBObject(note,true);names.Add(row.Key,note.ObjectId);}}}
                phase=HgpText.T("tạo kiểu bảng","create table style");ObjectId styleId;
                using(var style=new TableStyle()){var dict=(DBDictionary)tr.GetObject(db.TableStyleDictionaryId,OpenMode.ForRead);string styleName=TktResourceNames.Next("TKT_STYLE_V101_",name=>dict.Contains(name));styleId=style.PostTableStyleToDatabase(db,styleName);tr.AddNewlyCreatedDBObject(style,true);style.SetTextStyle(textStyle,7);style.SetTextHeight(w.TableHeight,7);style.SetAlignment(CellAlignment.MiddleCenter,7);}
                phase=HgpText.T("khởi tạo bảng","initialize table");using(var table=new Table()){
                    table.SetDatabaseDefaults(db);table.TableStyle=styleId;table.Position=point;table.SetSize(plan.Rows.Length+(plan.HasTotal?3:2),plan.Columns.Length);double h=w.TableHeight;table.SetRowHeight(h*2.0);table.SetColumnWidth(h*16.0);
                    space.AppendEntity(table);tr.AddNewlyCreatedDBObject(table,true);table.Cells[0,0].TextString=plan.Title;
                    for(int c=0;c<plan.Columns.Length;c++){table.Cells[1,c].TextString=plan.Columns[c].Header;for(int r=0;r<plan.Rows.Length;r++){var cell=plan.Rows[r][c];ObjectId nid;if(plan.LinkNames&&plan.Columns[c].Id=="TEN"&&names.TryGetValue(plan.RowKeys[r],out nid))cell=new TktCell(cell.Text,TextReference(nid));Dictionary<string,ObjectId> refs;string colId=plan.Columns[c].Id;if(plan.LinkNames&&tagRefs!=null&&(colId=="STT"||colId=="TEN"||colId.StartsWith("CUST",StringComparison.Ordinal))&&tagRefs.TryGetValue(plan.RowKeys[r],out refs)&&refs.TryGetValue(colId,out nid))cell=new TktCell(cell.Text,TextReference(nid));phase=HgpText.T("ghi ô bảng ","write table cell ")+(r+3)+":"+(c+1);WriteCell(db,tr,table,r+2,c,cell);}if(plan.HasTotal)WriteCell(db,tr,table,plan.Rows.Length+2,c,plan.Total[c]);}
                    phase=HgpText.T("căn kích thước bảng","fit table");FitTable(db,table,plan,h,textStyle);table.GenerateLayout();
                }tr.Commit();
            }
            }catch(System.Exception ex){throw new InvalidOperationException("TKT · "+phase+": "+ex.Message+HgpText.T(" (giao dịch đã hủy)."," (transaction rolled back)."),ex);}
            ed.Regen();ed.WriteMessage(HgpText.T("\nHGP TKT C# TEST: đã tạo bảng riêng.","\nHGP TKT C# TEST: separate table created."));
        }
        static string EscapeMText(string s){return (s??"").Replace("\\","\\\\").Replace("{","\\{").Replace("}","\\}").Replace("\r","").Replace("\n","\\P");}
        static string TextReference(ObjectId id){return "%<\\AcObjProp Object(%<\\_ObjId "+unchecked((ulong)id.OldIdPtr.ToInt64()).ToString(CultureInfo.InvariantCulture)+">%).TextString>%";}
        internal static double TextWidth(Database db,string text,double h,ObjectId style){using(var m=new MText()){m.SetDatabaseDefaults(db);m.TextStyleId=style;m.TextHeight=h;m.Width=0;m.Contents=EscapeMText(text);try{double w=m.ActualWidth;if(!double.IsNaN(w)&&!double.IsInfinity(w)&&w>=0)return w;}catch{}}return Math.Max(1,(text??"").Length)*h*0.8;}
        static double TextHeight(Database db,string text,double h,double width,ObjectId style){using(var m=new MText()){m.SetDatabaseDefaults(db);m.TextStyleId=style;m.TextHeight=h;m.Width=Math.Max(h,width-1.6*h);m.Contents=EscapeMText(text);try{double v=m.ActualHeight;if(!double.IsNaN(v)&&!double.IsInfinity(v)&&v>=0)return Math.Max(1.25*h,v)+1.15*h;}catch{}}return h*(1.15+1.25*Math.Max(1,Math.Ceiling(TextWidth(db,text,h,style)/Math.Max(h,width-1.6*h))));}
        static void FitTable(Database db,Table table,TktTablePlan plan,double h,ObjectId style){
            var widths=new double[plan.Columns.Length];for(int c=0;c<widths.Length;c++){var col=plan.Columns[c];double min=col.Id=="STT"?5:col.Id=="LAYER"?8:col.Id=="DT"||col.Id=="CD"||col.Id=="TT"?10:9;double max=col.Id=="STT"?8.5:col.Id=="LAYER"?23:col.Id=="TEN"?26:col.Id=="DT"||col.Id=="CD"||col.Id=="TT"?19:25;double w=TextWidth(db,col.Header,h,style);foreach(var row in plan.Rows)w=Math.Max(w,TextWidth(db,row[c].Text,h,style));if(plan.HasTotal)w=Math.Max(w,TextWidth(db,plan.Total[c].Text,h,style));table.SetColumnWidth(c,Math.Max(min*h,Math.Min(max*h,w+1.6*h)));widths[c]=table.Columns[c].Width;}
            table.SetRowHeight(0,Math.Max(h*3,TextHeight(db,plan.Title,h,widths.Sum(),style)));double hh=2.75*h;for(int c=0;c<widths.Length;c++)hh=Math.Max(hh,TextHeight(db,plan.Columns[c].Header,h,widths[c],style));table.SetRowHeight(1,hh);
            for(int r=0;r<plan.Rows.Length+(plan.HasTotal?1:0);r++){var row=r==plan.Rows.Length?plan.Total:plan.Rows[r];double height=(r==plan.Rows.Length?2.6:2.4)*h;for(int c=0;c<widths.Length;c++)height=Math.Max(height,TextHeight(db,row[c].Text,h,widths[c],style));table.SetRowHeight(r+2,height);}
        }
        static void WriteCell(Database db,Transaction tr,Table table,int r,int c,TktCell cell){
            if(cell.Field==null){table.Cells[r,c].TextString=cell.Text;return;}
            using(var field=new Field(cell.Field)){
                db.AddDBObject(field);tr.AddNewlyCreatedDBObject(field,true);table.SetFieldId(r,c,field.ObjectId);if(table.FieldId(r,c)!=field.ObjectId)throw new InvalidOperationException(HgpText.T("Field ô bảng không khớp.","Table-cell field mismatch."));field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException(HgpText.T("Không xác minh được Field tại ô ","Unable to verify field in cell ")+(r+1)+":"+(c+1));
            }
        }
    }
}
