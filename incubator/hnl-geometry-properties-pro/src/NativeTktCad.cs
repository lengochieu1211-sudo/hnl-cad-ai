using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal sealed class TktPerfTrace {
        readonly Stopwatch watch=Stopwatch.StartNew(),phase=Stopwatch.StartNew();readonly List<string> phases=new List<string>();
        internal int Annotations,Attributes,AttributeFields,TableFields,CellCount,WidthCalls,HeightCalls,WidthHits,HeightHits;internal long CollisionChecks;
        internal void Start(){phase.Restart();}
        internal void Begin(Editor ed,string label){ed.WriteMessage("\nTKT · "+label+"...");phase.Restart();}
        internal void Mark(string label){phases.Add(label+"="+phase.Elapsed.TotalMilliseconds.ToString("F0",CultureInfo.InvariantCulture)+" ms");phase.Restart();}
        internal void Measure(TktTextMeasureCache cache){WidthCalls+=cache.WidthCalls;HeightCalls+=cache.HeightCalls;WidthHits+=cache.WidthHits;HeightHits+=cache.HeightHits;}
        internal void Report(Editor ed,int source,TktTablePlan plan,long snapshot,long preview,long fresh,bool success){
            ed.WriteMessage(HgpText.T("\nTKT thời gian (không tính thời gian người dùng chọn): ","\nTKT timings (excluding user interaction): ")+
                HgpText.T("nguồn ","source ")+source+" · "+plan.Rows.Length+HgpText.T(" dòng / "," rows / ")+plan.Columns.Length+HgpText.T(" cột · "," columns · ")+
                HgpText.T("đọc nguồn ","source read ")+snapshot+" ms · "+HgpText.T("xem trước ","preview ")+preview+" ms · "+HgpText.T("đối chiếu lại ","fresh validation ")+fresh+" ms · "+
                string.Join(" | ",phases)+" · "+HgpText.T("tạo thực tế ","actual creation ")+watch.ElapsedMilliseconds+" ms"+(success?"":HgpText.T(" (đã hủy)"," (rolled back)")));
            ed.WriteMessage(HgpText.T("\nTKT khối lượng xử lý: ","\nTKT workload: ")+Annotations+HgpText.T(" ký hiệu, "," annotations, ")+Attributes+" ATT, "+AttributeFields+HgpText.T(" Field ATT, "," attribute fields, ")+TableFields+HgpText.T(" Field bảng, "," table fields, ")+CellCount+HgpText.T(" ô dữ liệu, "," data cells, ")+WidthCalls+"/"+HeightCalls+HgpText.T(" đo chữ thực, "," actual text measurements, ")+(WidthHits+HeightHits)+HgpText.T(" lần dùng lại số đo, "," cached measurements, ")+CollisionChecks+HgpText.T(" kiểm tra khoảng cách."," spacing comparisons."));
        }
    }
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
        static void CheckUndo(){int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException(HgpText.T("Cần UNDO đầy đủ, không có nhóm UNDO đang mở.","Full UNDO required with no open UNDO group."));}
        static bool Active(Document doc){return ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument);}
        static void ClearPick(Document doc){if(Active(doc))doc.Editor.SetImpliedSelection(new ObjectId[0]);}
        static List<ObjectId> CurrentIds(Database db,IEnumerable<ObjectId> ids){
            var input=ids.Take(10001).ToArray();if(input.Length>10000)throw new InvalidOperationException(HgpText.T("Quá nhiều đối tượng; chia phạm vi thống kê.","Too many objects; divide the takeoff selection."));
            var result=new List<ObjectId>();var seen=new HashSet<ObjectId>();
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in input)try{if(id.IsNull||!id.IsValid||id.IsErased||id.Database!=db||!seen.Add(id))continue;var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e!=null&&e.OwnerId==db.CurrentSpaceId)result.Add(id);}catch(Autodesk.AutoCAD.Runtime.Exception){}
                tr.Commit();
            }return result;
        }
        static List<TktSource> Snapshot(Database db,ref List<ObjectId> ids,out List<string> styles){
            ids=CurrentIds(db,ids);var rows=ReadSource(db,ids,out styles);var allowed=new HashSet<string>(rows.Select(x=>x.Key),StringComparer.Ordinal);ids=ids.Where(id=>allowed.Contains(id.Handle.ToString())).ToList();return rows;
        }
        static void Highlight(Document doc,ObjectId[] ids,bool on){
            int errors=0;var db=doc.Database;
            try{using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids)try{if(id.IsNull||!id.IsValid||id.IsErased||id.Database!=db)continue;var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null)continue;
                    // Clear even if a saved source's owner/layout changed while the dialog was open.
                    if(on){if(e.OwnerId==db.CurrentSpaceId)e.Highlight();}else e.Unhighlight();
                }catch(System.Exception){errors++;}tr.Commit();
            }}catch(System.Exception){errors++;}
            if(errors>0){
                doc.Editor.WriteMessage(on?HgpText.T("\nMột số đối tượng không tô sáng được.","\nSome sources could not be highlighted."):HgpText.T("\nMột số đối tượng không bỏ tô sáng được; làm mới hiển thị.","\nSome highlights could not be cleared; regenerating display."));
                if(!on&&Active(doc))try{doc.Editor.Regen();}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP TKT: "+ex.Message);}
            }
        }
        static void ShowHighlighted(Document doc,IEnumerable<ObjectId> ids,System.Windows.Window window){
            TktSessionPolicy.WithHighlight(ids,a=>Highlight(doc,a,true),a=>Highlight(doc,a,false),()=>{CadApp.ShowModalWindow(window);});
        }
        static PromptSelectionResult Pick(Document doc,int action,SelectionFilter filter=null){
            ClearPick(doc);var options=new PromptSelectionOptions{MessageForAdding=action<0?HgpText.T("\nChọn đối tượng cần bỏ: ","\nSelect objects to remove: "):HgpText.T("\nQuét chọn đối tượng: ","\nSelect objects: ")};
            return filter==null?doc.Editor.GetSelection(options):doc.Editor.GetSelection(options,filter);
        }
        internal static void Run(Document doc,bool dark=true,double? initialScale=null,IEnumerable<ObjectId> measuredSource=null,Action<ObjectId[]> updateMeasured=null){
            var db=doc.Database;var ed=doc.Editor;CheckUndo();
            var memory=configs.GetValue(db,_=>new ConfigMemory());var config=memory.Config.Clone();if(initialScale.HasValue)config.Set("*GEOMSCALEFACTOR*",initialScale.Value);
            // HGP palette route passes exact measurement IDs. Do not consume a
            // transient PickFirst or ask for the same source again. Direct commands
            // still capture the ordinary implied selection (null source).
            var mainIds=TktSessionPolicy.Initial(measuredSource,()=>{var implied=ed.SelectImplied();return implied.Status==PromptStatus.OK&&implied.Value!=null?implied.Value.GetObjectIds():new ObjectId[0];}).ToList();
            bool initial=true;
            try{
                ClearPick(doc);
                while(Active(doc)){
                    List<string> styles;var sourceClock=Stopwatch.StartNew();var mainSource=Snapshot(db,ref mainIds,out styles);long sourceMs=sourceClock.ElapsedMilliseconds;
                    if(initial&&measuredSource!=null)ed.WriteMessage(HgpText.T("\nTKT · Đã tiếp nhận ","\nTKT · Received ")+mainSource.Count+HgpText.T(" đối tượng hợp lệ từ bảng đo HGP."," valid measured objects from HGP."));
                    initial=false;
                    var w=new TktNativeWindow(mainSource,dark,styles,config);ShowHighlighted(doc,mainIds,w);
                    if(!Active(doc))return;
                    if(w.SelectionAction==0&&!w.Confirmed&&!w.BlockTableRequested&&w.AnnotationRequested==0&&!w.ExcelRequested)return;
                    config=w.WorkingConfig;memory.Config=config.Clone();
                    try{
                        if(w.SelectionAction!=0){var sel=Pick(doc,w.SelectionAction);if(sel.Status==PromptStatus.OK&&sel.Value!=null){var candidate=TktSessionPolicy.ChangeSelection(mainIds,sel.Value.GetObjectIds(),w.SelectionAction,true).ToList();Snapshot(db,ref candidate,out styles);mainIds=candidate;if(updateMeasured!=null)updateMeasured(mainIds.ToArray());}continue;}
                        if(w.ExcelRequested){ClearPick(doc);NativeExcelCad.Run(doc);continue;}
                        // BTBL has a separate working pickset; rescan must never
                        // replace the geometry measured on the main TKT screen.
                        var ids=mainIds.ToList();var src=mainSource;long previewMs=w.LastBuildMilliseconds;TktTablePlan plan=w.Plan;BlockAnnotationWindow annotation=null;TagSample tagSample=null;
                        if(w.BlockTableRequested){
                            ids=ids.Where(id=>id.ObjectClass.DxfName=="INSERT").ToList();sourceClock.Restart();src=Snapshot(db,ref ids,out styles);sourceMs+=sourceClock.ElapsedMilliseconds;TktSource external=null;var btConfig=config.Clone();
                            string saved=btConfig.String("*BTTEMPLATENAME*");
                            var eligible=TktBlockTable.AttributedRows(src);
                            if(!eligible.Any()||!string.IsNullOrEmpty(saved)&&!eligible.Any(r=>string.Equals(r.BlockName,saved,StringComparison.OrdinalIgnoreCase))){
                                if(!string.IsNullOrEmpty(saved))ed.WriteMessage(HgpText.T("\nKhông có Block mẫu đã lưu trong nguồn đang quét: ","\nSaved sample block is not in current selection: ")+saved+HgpText.T(". Chọn mẫu rõ ràng hoặc Esc để quay lại.",". Explicitly select a sample, or Esc to return."));
                                ClearPick(doc);var picked=NativeTagCad.SelectSample(doc);if(picked==null)continue;external=ReadSource(db,new[]{picked.Source},out styles).Single();
                            }
                            bool createBt=false;
                            while(Active(doc)){
                                var blockWindow=new BlockTableWindow(src,dark,btConfig,external);ShowHighlighted(doc,ids,blockWindow);
                                if(!Active(doc))return;
                                if(blockWindow.SavedConfig!=null)btConfig=blockWindow.SavedConfig.Clone();
                                if(blockWindow.SampleRequested){external=blockWindow.SelectedSample;ClearPick(doc);var picked=NativeTagCad.SelectSample(doc);if(picked!=null)external=ReadSource(db,new[]{picked.Source},out styles).Single();continue;}
                                if(blockWindow.RescanRequested){
                                    // Retain the explicitly chosen sample even outside the new source set; 
                                    // a cancel or invalid/attribute-less scan never replaces the previous result.
                                    external=blockWindow.SelectedSample;
                                    var sel=Pick(doc,2,new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"INSERT"),new TypedValue(66,1)}));
                                    if(sel.Status==PromptStatus.OK&&sel.Value!=null){
                                        var candidate=TktSessionPolicy.ChangeSelection(ids,sel.Value.GetObjectIds(),2,true).ToList();
                                        sourceClock.Restart();var candidateSource=Snapshot(db,ref candidate,out styles);sourceMs+=sourceClock.ElapsedMilliseconds;TktSource[] accepted;
                                        if(TktBlockTable.TryRescan(candidateSource,out accepted)){
                                            var keys=new HashSet<string>(accepted.Select(r=>r.Key),StringComparer.Ordinal);
                                            ids=candidate.Where(id=>keys.Contains(id.Handle.ToString())).ToList();src=accepted.ToList();
                                        }else ed.WriteMessage(HgpText.T("\nKhông có Block có Attribute; giữ nguồn và mẫu trước đó.","\nNo attributed blocks; previous source and sample retained."));
                                    }continue;}
                                if(blockWindow.SavedOnly||blockWindow.Confirmed&&blockWindow.Plan!=null){config=btConfig.Clone();memory.Config=config.Clone();}
                                if(blockWindow.Confirmed&&blockWindow.Plan!=null){plan=blockWindow.Plan;previewMs=blockWindow.LastBuildMilliseconds;createBt=true;}
                                break;
                            }
                            if(!createBt)continue;
                        }
                        else if(w.AnnotationRequested!=0){
                            if(w.AnnotationRequested==2){ClearPick(doc);tagSample=NativeTagCad.SelectSample(doc);if(tagSample==null)continue;}
                            else if(w.AnnotationRequested==3){
                                string stored=config.String("*BLKTEMPLATENAME*");tagSample=NativeTagCad.SavedDefinition(doc,stored);
                                if(tagSample==null){ed.WriteMessage(HgpText.T("\nBlock mẫu đã lưu không còn hợp lệ: ","\nSaved block definition is missing or invalid: ")+stored+HgpText.T(". Chọn Block mẫu khác; cấu hình cũ vẫn giữ.",". Select another sample; saved settings remain unchanged."));continue;}
                            }
                            var annoConfig=config.Clone();bool createAnnotation=false;
                            while(Active(doc)){
                                annotation=new BlockAnnotationWindow(src,w,tagSample==null?null:tagSample.Attributes,tagSample==null?"":tagSample.Name,dark,annoConfig);
                                ShowHighlighted(doc,ids,annotation);if(!Active(doc))return;
                                if(annotation.SavedConfig!=null)annoConfig=annotation.SavedConfig.Clone();
                                if(!annotation.UseSample)tagSample=null;
                                if(annotation.SelectionAction!=0){
                                    var sel=Pick(doc,annotation.SelectionAction);
                                    if(sel.Status==PromptStatus.OK&&sel.Value!=null){
                                        ids=TktSessionPolicy.ChangeSelection(ids,sel.Value.GetObjectIds(),annotation.SelectionAction,true).ToList();
                                        sourceClock.Restart();src=Snapshot(db,ref ids,out styles);sourceMs+=sourceClock.ElapsedMilliseconds;mainIds=ids.ToList();if(updateMeasured!=null)updateMeasured(mainIds.ToArray());
                                    }continue;
                                }
                                if(annotation.SampleRequested){ClearPick(doc);var picked=NativeTagCad.SelectSample(doc);if(picked!=null)tagSample=picked;continue;}
                                if(annotation.SavedOnly||annotation.Confirmed&&annotation.Plan!=null){config=annoConfig.Clone();memory.Config=config.Clone();}
                                if(annotation.Confirmed&&annotation.Plan!=null){plan=annotation.Plan;previewMs=annotation.LastBuildMilliseconds;createAnnotation=true;}
                                break;
                            }
                            if(!createAnnotation)continue;
                        }
                        else if(!w.Confirmed||plan==null)continue;
                        if(plan.FormulaErrors>0)throw new InvalidOperationException(HgpText.T("Còn công thức lỗi; chưa tạo bảng.","Formula errors remain; table not created."));
                        ClearPick(doc);var pos=ed.GetPoint(HgpText.T("\nChọn vị trí bảng: ","\nChoose table position: "));if(pos.Status!=PromptStatus.OK)continue;
                        if(!Active(doc))return;
                        var point=pos.Value.TransformBy(ed.CurrentUserCoordinateSystem);List<string> freshStyles;sourceClock.Restart();var fresh=ReadSource(db,ids,out freshStyles);
                        if(!TktSnapshot.Same(src,fresh))throw new InvalidOperationException(HgpText.T("Nguồn đã thay đổi sau xem trước; chạy lại.","Source changed after preview. Run again."));
                        long freshMs=sourceClock.ElapsedMilliseconds;CheckUndo();CreateTable(doc,w,ids,src,plan,annotation,tagSample,point,sourceMs,previewMs,freshMs);
                    }catch(System.Exception ex){
                        if(!Active(doc))return;
                        ed.WriteMessage("\nHGP TKT: "+ex.Message);
                        // Individual exports use a transaction; an error/cancel returns
                        // to a fresh main preview without replaying a previous write.
                    }
                }
            }finally{try{ClearPick(doc);}catch(System.Exception ex){if(Active(doc))ed.WriteMessage("\nHGP TKT: "+ex.Message);}}
        }
        static void CreateTable(Document doc,TktNativeWindow w,List<ObjectId> ids,List<TktSource> src,TktTablePlan plan,BlockAnnotationWindow annotation,TagSample tagSample,Point3d point,long sourceMs,long previewMs,long freshMs){
            var db=doc.Database;var ed=doc.Editor;var perf=new TktPerfTrace();ed.WriteMessage(HgpText.T("\nTKT: đang tạo ","\nTKT: creating ")+plan.Rows.Length+HgpText.T(" dòng; giữ nguyên Field và UNDO."," rows; retaining fields and UNDO."));
            // All generated annotations, style, table and Fields share one transaction; original entities untouched.
            string phase=HgpText.T("kiểm tra nguồn","verify source");perf.Begin(ed,phase);try{using(var tr=db.TransactionManager.StartTransaction()){
                foreach(var id in ids)if(id.IsNull||!id.IsValid||id.IsErased||id.Database!=db)throw new InvalidOperationException(HgpText.T("Nguồn đã thay đổi; tạo lại bản xem trước.","Source changed. Rebuild preview."));
                var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);
                var styleTable=(TextStyleTable)tr.GetObject(db.TextStyleTableId,OpenMode.ForRead);if(!styleTable.Has(w.StyleName))throw new InvalidOperationException(HgpText.T("Kiểu chữ đã đổi; chọn lại.","Text style changed. Select again."));ObjectId textStyle=styleTable[w.StyleName];
                perf.Mark(HgpText.T("kiểm tra nguồn","source validation"));phase=HgpText.T("tạo ký hiệu","create annotations");perf.Begin(ed,phase);var names=new Dictionary<string,ObjectId>(StringComparer.Ordinal);Dictionary<string,Dictionary<string,ObjectId>> tagRefs=null;if(annotation!=null)tagRefs=NativeTagCad.Create(db,tr,space,src.ToArray(),annotation.AnnotationColumns,plan,annotation.FieldPlan,tagSample,point,w.ObjectHeight,textStyle,perf);else if(plan.RowKeys!=null){var byKey=src.ToDictionary(x=>x.Key,StringComparer.Ordinal);for(int i=0;i<plan.RowKeys.Length;i++){var row=byKey[plan.RowKeys[i]];if(row.IsText)continue;using(var note=new MText()){note.SetDatabaseDefaults(db);note.TextStyleId=textStyle;note.TextHeight=w.ObjectHeight;note.Attachment=AttachmentPoint.MiddleCenter;note.Location=row.HasCenter?new Point3d(row.X,row.Y,0):point;note.Width=0;note.Contents=EscapeMText(plan.Names[i]);space.AppendEntity(note);tr.AddNewlyCreatedDBObject(note,true);names.Add(row.Key,note.ObjectId);perf.Annotations++;}}}
                perf.Mark(HgpText.T("ký hiệu","annotations"));phase=HgpText.T("tạo kiểu bảng","create table style");perf.Begin(ed,phase);ObjectId styleId;
                using(var style=new TableStyle()){var dict=(DBDictionary)tr.GetObject(db.TableStyleDictionaryId,OpenMode.ForRead);string styleName=TktResourceNames.Next("TKT_STYLE_V101_",name=>dict.Contains(name));styleId=style.PostTableStyleToDatabase(db,styleName);tr.AddNewlyCreatedDBObject(style,true);style.SetTextStyle(textStyle,7);style.SetTextHeight(w.TableHeight,7);style.SetAlignment(CellAlignment.MiddleCenter,7);}
                perf.Mark(HgpText.T("kiểu bảng","table style"));phase=HgpText.T("khởi tạo bảng","initialize table");perf.Begin(ed,phase);using(var table=new Table()){
                    table.SetDatabaseDefaults(db);var expectedFields=new List<Tuple<int,int,ObjectId>>();TktTableRegeneration.Apply(table.SuppressRegenerateTable,()=>{table.TableStyle=styleId;table.Position=point;table.SetSize(plan.Rows.Length+(plan.HasTotal?3:2),plan.Columns.Length);double h=w.TableHeight;table.SetRowHeight(h*2.0);table.SetColumnWidth(h*16.0);
                    space.AppendEntity(table);tr.AddNewlyCreatedDBObject(table,true);table.Cells[0,0].TextString=plan.Title;perf.Mark(HgpText.T("khởi tạo bảng","initialize table"));phase=HgpText.T("ghi ô và kiểm Field","write cells and verify fields");perf.Begin(ed,phase);
                    for(int c=0;c<plan.Columns.Length;c++){table.Cells[1,c].TextString=plan.Columns[c].Header;for(int r=0;r<plan.Rows.Length;r++){var cell=plan.Rows[r][c];ObjectId nid;if(plan.LinkNames&&plan.Columns[c].Id=="TEN"&&names.TryGetValue(plan.RowKeys[r],out nid))cell=new TktCell(cell.Text,TextReference(nid));Dictionary<string,ObjectId> refs;string colId=plan.Columns[c].Id;if(plan.LinkNames&&tagRefs!=null&&(colId=="STT"||colId=="TEN"||colId.StartsWith("CUST",StringComparison.Ordinal))&&tagRefs.TryGetValue(plan.RowKeys[r],out refs)&&refs.TryGetValue(colId,out nid))cell=new TktCell(cell.Text,TextReference(nid));phase=HgpText.T("ghi ô bảng ","write table cell ")+(r+3)+":"+(c+1);var fid=WriteCell(db,tr,table,r+2,c,cell);perf.CellCount++;if(cell.Field!=null){perf.TableFields++;expectedFields.Add(Tuple.Create(r+2,c,fid));}if(perf.CellCount%1024==0)ed.WriteMessage("\nTKT · "+perf.CellCount+"/"+(plan.Columns.Length*(plan.Rows.Length+(plan.HasTotal?1:0)))+HgpText.T(" ô đã ghi."," cells written."));}if(plan.HasTotal){var fid=WriteCell(db,tr,table,plan.Rows.Length+2,c,plan.Total[c]);perf.CellCount++;if(plan.Total[c].Field!=null){perf.TableFields++;expectedFields.Add(Tuple.Create(plan.Rows.Length+2,c,fid));}}}
                    perf.Mark(HgpText.T("ghi ô và kiểm Field","write cells and verify fields"));phase=HgpText.T("căn kích thước bảng","fit table");perf.Begin(ed,phase);FitTable(db,table,plan,h,textStyle,perf);perf.Mark(HgpText.T("căn bảng","fit table"));
                    },complete=>{if(complete){phase=HgpText.T("AutoCAD dựng bảng (một lần; có thể lâu với nhiều Field)","AutoCAD recomputes table (once; may take time with many fields)");perf.Begin(ed,phase);}},()=>{perf.Mark(HgpText.T("dựng bảng một lần","single table recompute"));
                    phase=HgpText.T("đối chiếu bảng và liên kết Field","verify table dimensions and field links");perf.Begin(ed,phase);if(table.Rows.Count!=plan.Rows.Length+(plan.HasTotal?3:2)||table.Columns.Count!=plan.Columns.Length)throw new InvalidOperationException(HgpText.T("Kích thước bảng không khớp sau khi dựng.","Table dimensions changed after recompute."));foreach(var f in expectedFields)if(table.FieldId(f.Item1,f.Item2)!=f.Item3)throw new InvalidOperationException(HgpText.T("Field thay đổi sau khi dựng bảng tại ô ","Field identity changed after recompute at cell ")+(f.Item1+1)+":"+(f.Item2+1));perf.Mark(HgpText.T("đối chiếu sau dựng","post-recompute verification"));});
                }phase=HgpText.T("lưu giao dịch","commit");perf.Begin(ed,phase);tr.Commit();perf.Mark(HgpText.T("lưu giao dịch","commit"));
            }
            }catch(System.Exception ex){perf.Mark(phase);perf.Report(ed,src.Count,plan,sourceMs,previewMs,freshMs,false);throw new InvalidOperationException("TKT · "+phase+": "+ex.Message+HgpText.T(" (giao dịch đã hủy)."," (transaction rolled back)."),ex);}
            phase=HgpText.T("làm mới CAD (bảng đã lưu)","refresh CAD (table committed)");perf.Begin(ed,phase);try{ed.Regen();perf.Mark(HgpText.T("làm mới CAD","CAD regen"));}catch(System.Exception ex){perf.Mark(HgpText.T("làm mới CAD lỗi","CAD regen failed"));ed.WriteMessage(HgpText.T("\nBảng đã lưu, nhưng làm mới hiển thị lỗi: ","\nTable committed but display refresh failed: ")+ex.Message);}perf.Report(ed,src.Count,plan,sourceMs,previewMs,freshMs,true);ed.WriteMessage(HgpText.T("\nHGP TKT C# TEST: đã tạo bảng riêng.","\nHGP TKT C# TEST: separate table created."));
        }
        static string EscapeMText(string s){return (s??"").Replace("\\","\\\\").Replace("{","\\{").Replace("}","\\}").Replace("\r","").Replace("\n","\\P");}
        static string TextReference(ObjectId id){return "%<\\AcObjProp Object(%<\\_ObjId "+unchecked((ulong)id.OldIdPtr.ToInt64()).ToString(CultureInfo.InvariantCulture)+">%).TextString>%";}
        internal static double TextWidth(Database db,string text,double h,ObjectId style){using(var m=new MText()){m.SetDatabaseDefaults(db);m.TextStyleId=style;m.TextHeight=h;m.Width=0;m.Contents=EscapeMText(text);try{double w=m.ActualWidth;if(!double.IsNaN(w)&&!double.IsInfinity(w)&&w>=0)return w;}catch{}}return Math.Max(1,(text??"").Length)*h*0.8;}
        static double TextHeight(Database db,string text,double h,double width,ObjectId style){using(var m=new MText()){m.SetDatabaseDefaults(db);m.TextStyleId=style;m.TextHeight=h;m.Width=Math.Max(h,width-1.6*h);m.Contents=EscapeMText(text);try{double v=m.ActualHeight;if(!double.IsNaN(v)&&!double.IsInfinity(v)&&v>=0)return Math.Max(1.25*h,v)+1.15*h;}catch{}}return h*(1.15+1.25*Math.Max(1,Math.Ceiling(TextWidth(db,text,h,style)/Math.Max(h,width-1.6*h))));}
        static void FitTable(Database db,Table table,TktTablePlan plan,double h,ObjectId style,TktPerfTrace perf){
            var measure=new TktTextMeasureCache(text=>TextWidth(db,text,h,style),(text,width)=>TextHeight(db,text,h,width,style));
            var widths=new double[plan.Columns.Length];for(int c=0;c<widths.Length;c++){var col=plan.Columns[c];double min=col.Id=="STT"?5:col.Id=="LAYER"?8:col.Id=="DT"||col.Id=="CD"||col.Id=="TT"?10:9;double max=col.Id=="STT"?8.5:col.Id=="LAYER"?23:col.Id=="TEN"?26:col.Id=="DT"||col.Id=="CD"||col.Id=="TT"?19:25;double w=measure.Width(col.Header);foreach(var row in plan.Rows)w=Math.Max(w,measure.Width(row[c].Text));if(plan.HasTotal)w=Math.Max(w,measure.Width(plan.Total[c].Text));table.SetColumnWidth(c,Math.Max(min*h,Math.Min(max*h,w+1.6*h)));widths[c]=table.Columns[c].Width;}
            table.SetRowHeight(0,Math.Max(h*3,measure.Height(plan.Title,widths.Sum())));double hh=2.75*h;for(int c=0;c<widths.Length;c++)hh=Math.Max(hh,measure.Height(plan.Columns[c].Header,widths[c]));table.SetRowHeight(1,hh);
            for(int r=0;r<plan.Rows.Length+(plan.HasTotal?1:0);r++){var row=r==plan.Rows.Length?plan.Total:plan.Rows[r];double height=(r==plan.Rows.Length?2.6:2.4)*h;for(int c=0;c<widths.Length;c++)height=Math.Max(height,measure.Height(row[c].Text,widths[c]));table.SetRowHeight(r+2,height);}perf.Measure(measure);
        }
        static ObjectId WriteCell(Database db,Transaction tr,Table table,int r,int c,TktCell cell){
            if(cell.Field==null){table.Cells[r,c].TextString=cell.Text;return ObjectId.Null;}
            using(var field=new Field(cell.Field)){
                db.AddDBObject(field);tr.AddNewlyCreatedDBObject(field,true);table.SetFieldId(r,c,field.ObjectId);if(table.FieldId(r,c)!=field.ObjectId)throw new InvalidOperationException(HgpText.T("Field ô bảng không khớp.","Table-cell field mismatch."));field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException(HgpText.T("Không xác minh được Field tại ô ","Unable to verify field in cell ")+(r+1)+":"+(c+1));return field.ObjectId;
            }
        }
    }
}
