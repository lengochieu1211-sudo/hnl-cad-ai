using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal static class NativeFieldObjectsCad {
        sealed class Pick {public ObjectId Id;public Matrix3d Transform;public ObjectId Context;}
        sealed class Visual {public Point3d[] Source;public readonly List<Point3d[]> Targets=new List<Point3d[]>();}
        static bool Source(Entity e){return !(e is AttributeDefinition)&&(e is AttributeReference||e is DBText||e is MText||e is Table);}
        static ObjectId Space(Entity e,Transaction tr){var attr=e as AttributeReference;if(attr!=null){var block=tr.GetObject(attr.OwnerId,OpenMode.ForRead,false) as BlockReference;return block==null?ObjectId.Null:block.OwnerId;}return e.OwnerId;}
        static Point3d[] Corners(Entity e,Matrix3d transform){
            var ex=e.GeometricExtents;var a=ex.MinPoint;var b=ex.MaxPoint;var result=new List<Point3d>();
            foreach(double x in new[]{a.X,b.X})foreach(double y in new[]{a.Y,b.Y})foreach(double z in new[]{a.Z,b.Z})result.Add(new Point3d(x,y,z).TransformBy(transform));return result.ToArray();
        }
        static ObjectId Resolve(Database db,string handle){try{ulong n;if(!ulong.TryParse(handle,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out n)||n==0||n>long.MaxValue)return ObjectId.Null;var id=db.GetObjectId(false,new Handle((long)n),0);return id.IsNull||!id.IsValid||id.IsErased?ObjectId.Null:id;}catch{return ObjectId.Null;}}
        static List<Pick> PickSources(Document doc,bool multiple){
            var db=doc.Database;var ed=doc.Editor;var picks=new List<Pick>();
            if(!multiple){var one=ed.GetNestedEntity(new PromptNestedEntityOptions(HgpText.T("\nChọn đối tượng chứa Field: ","\nSelect object containing a field: ")));if(one.Status!=PromptStatus.OK)return null;
                using(var tr=db.TransactionManager.StartOpenCloseTransaction()){var e=tr.GetObject(one.ObjectId,OpenMode.ForRead,false) as Entity;if(e!=null&&Source(e)){var space=Space(e,tr);picks.Add(new Pick{Id=one.ObjectId,Context=space,Transform=space==db.CurrentSpaceId?Matrix3d.Identity:one.Transform});}tr.Commit();}
            }else{var ss=ed.GetSelection(new PromptSelectionOptions{MessageForAdding=HgpText.T("\nQuét chọn đối tượng chứa Field: ","\nSelect objects containing fields: ")},new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"TEXT,MTEXT,INSERT,ACAD_TABLE")}));if(ss.Status!=PromptStatus.OK||ss.Value==null)return null;
                using(var tr=db.TransactionManager.StartOpenCloseTransaction()){var seen=new HashSet<ObjectId>();foreach(var id in ss.Value.GetObjectIds()){var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null||e.OwnerId!=db.CurrentSpaceId)continue;var br=e as BlockReference;if(br!=null){foreach(ObjectId aid in br.AttributeCollection)if(seen.Add(aid)){if(picks.Count>=10000)throw new InvalidOperationException(HgpText.T("Quá nhiều đối tượng; chia phạm vi.","Too many objects; reduce selection."));picks.Add(new Pick{Id=aid,Context=db.CurrentSpaceId,Transform=Matrix3d.Identity});}}else if(Source(e)&&seen.Add(id))picks.Add(new Pick{Id=id,Context=db.CurrentSpaceId,Transform=Matrix3d.Identity});if(picks.Count>10000)throw new InvalidOperationException(HgpText.T("Quá nhiều đối tượng; chia phạm vi.","Too many objects; reduce selection."));}tr.Commit();}
            }return picks;
        }
        static IEnumerable<string> TableRoots(Table table){if((long)table.Rows.Count*table.Columns.Count>100000)throw new InvalidOperationException(HgpText.T("Bảng quá lớn; chia phạm vi.","Table is too large; reduce scope."));var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int slots=0;for(int r=0;r<table.Rows.Count;r++)for(int c=0;c<table.Columns.Count;c++)foreach(CellContent item in table.Cells[r,c].Contents){if(++slots>100000)throw new InvalidOperationException(HgpText.T("Quá nhiều nội dung ô.","Too many cell contents."));if(!item.FieldId.IsNull)roots.Add(item.FieldId.Handle.ToString());}return roots;}
        static List<Visual> Read(Document doc,List<Pick> sources,DxfFieldGraph graph,out int skipped){
            var db=doc.Database;var scenes=new List<Visual>();skipped=0;var budget=new OutlineBudget(10000);
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var pick in sources){try{
                    var e=tr.GetObject(pick.Id,OpenMode.ForRead,false) as Entity;if(e==null||!Source(e)){skipped++;continue;}
                    var table=e as Table;var extras=table==null?new string[0]:TableRoots(table);var proof=graph.FromOwnerAndRoots(e.Handle.ToString(),extras);
                    if(!proof.Native||!proof.StructureValid||proof.References.Length==0){skipped++;continue;}
                    var scene=new Visual{Source=Corners(e,pick.Transform)};
                    foreach(string h in proof.References.Distinct(StringComparer.OrdinalIgnoreCase)){if(!budget.TryTake())throw new InvalidOperationException(HgpText.T("Quá nhiều liên kết; chia phạm vi.","Too many links; reduce scope."));var id=Resolve(db,h);if(id.IsNull){skipped++;continue;}try{var target=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(target==null){skipped++;continue;}var space=Space(target,tr);if(space==db.CurrentSpaceId)scene.Targets.Add(Corners(target,Matrix3d.Identity));else if(space==pick.Context&&!space.IsNull)scene.Targets.Add(Corners(target,pick.Transform));else{skipped++;continue;}}catch(Autodesk.AutoCAD.Runtime.Exception){skipped++;}}
                    scenes.Add(scene);if(scene.Targets.Count==0)skipped++;
                }catch(Autodesk.AutoCAD.Runtime.Exception){skipped++;}}
                tr.Commit();
            }return scenes;
        }
        static OutlineBox Project(Point3d[] corners,Matrix3d toView){return OutlineBox.Bounds(corners.Select(p=>p.TransformBy(toView)).Select(p=>new OutlinePoint(p.X,p.Y)));}
        sealed class Display:IDisposable {
            readonly Document doc;readonly List<Visual> scenes;readonly List<Line> lines=new List<Line>();readonly IntegerCollection viewports;readonly TransientManager manager;readonly int drawMode,viewport;double height,twist,pixelHeight;Vector3d direction;Point3d target;bool first=true,drawFailed;
            internal Display(Document d,List<Visual> s){doc=d;scenes=s;manager=TransientManager.CurrentTransientManager;viewports=new IntegerCollection();int cv=Convert.ToInt32(CadApp.GetSystemVariable("CVPORT"),CultureInfo.InvariantCulture);viewport=cv;viewports.Add(cv);int mode=0;if(manager.GetFreeSubDrawingMode(TransientDrawingMode.DirectShortTerm,viewports,ref mode)==0)throw new InvalidOperationException(HgpText.T("Không có vùng hiển thị tạm trống.","No free transient draw order."));drawMode=mode;}
            // Never dispose a drawable while the graphics manager may still reference it.
            static readonly List<Display> pending=new List<Display>();
            bool Clear(){return OutlineCleanup.Release(lines,line=>manager.EraseTransient(line,viewports),line=>line.Dispose());}
            static internal bool Ready(Document current){for(int i=pending.Count-1;i>=0;i--){var prior=pending[i];if(ReferenceEquals(prior.doc,current)&&prior.viewport==Convert.ToInt32(CadApp.GetSystemVariable("CVPORT"),CultureInfo.InvariantCulture)&&prior.Clear())pending.RemoveAt(i);}return pending.Count==0;}
            void RequireClear(){if(!Clear())throw new InvalidOperationException(HgpText.T("Không xác nhận dọn được khung tạm; dừng cập nhật.","Temporary outline cleanup is unconfirmed; update stopped."));}
            internal void Draw(){if(!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)||viewport!=Convert.ToInt32(CadApp.GetSystemVariable("CVPORT"),CultureInfo.InvariantCulture))throw new InvalidOperationException(HgpText.T("Đã đổi khung nhìn; chạy lại lệnh.","Viewport changed; run the command again."));using(var view=doc.Editor.GetCurrentView()){
                if(view.PerspectiveEnabled)throw new InvalidOperationException(HgpText.T("Chuyển sang hình chiếu song song để xem liên kết Field.","Switch to parallel projection to view field links."));
                double pixels;try{var size=(Point2d)CadApp.GetSystemVariable("SCREENSIZE");pixels=size.Y;}catch{pixels=0;}if(!first&&view.Height==height&&view.ViewTwist==twist&&view.ViewDirection==direction&&view.Target==target&&pixels==pixelHeight)return;first=false;pixelHeight=pixels;height=view.Height;twist=view.ViewTwist;direction=view.ViewDirection;target=view.Target;
                var toWorld=Matrix3d.Rotation(-twist,direction,target)*Matrix3d.Displacement(target-Point3d.Origin)*Matrix3d.PlaneToWorld(direction);var toView=toWorld.Inverse();
                var segments=new List<OutlineSegment>();foreach(var scene in scenes){var batch=FieldOutline.Build(Project(scene.Source,toView),scene.Targets.Select(p=>Project(p,toView)),height);if(batch.Length>60000-segments.Count)throw new InvalidOperationException(HgpText.T("Quá nhiều đường hiển thị; chia phạm vi.","Too many display segments; reduce scope."));segments.AddRange(batch);}
                var strokes=FieldOutline.Emphasize(segments,height,pixelHeight);RequireClear();try{foreach(var segment in strokes){var a=new Point3d(segment.Start.X,segment.Start.Y,0).TransformBy(toWorld);var b=new Point3d(segment.End.X,segment.End.Y,0).TransformBy(toWorld);var line=new Line(a,b){ColorIndex=segment.Color,LineWeight=LineWeight.LineWeight050};bool added;try{added=manager.AddTransient(line,TransientDrawingMode.DirectShortTerm,drawMode,viewports);}catch{lines.Add(line);throw;}if(!added){line.Dispose();throw new InvalidOperationException(HgpText.T("Không tạo được hiển thị tạm.","Could not create temporary display."));}lines.Add(line);}}catch{Clear();throw;}
            }}
            internal void OnPoint(object sender,PointMonitorEventArgs args){if(drawFailed)return;try{Draw();}catch(System.Exception ex){drawFailed=true;bool cleared=Clear();doc.Editor.WriteMessage((cleared?HgpText.T("\nKhông cập nhật được khung tạm; đã xóa hiển thị.","\nUnable to update temporary outlines; display cleared."):HgpText.T("\nKhông xác nhận dọn được khung tạm; hãy thoát lệnh.","\nTemporary outline cleanup is unconfirmed; exit command."))+" "+ex.Message);}}
            public void Dispose(){scenes.Clear();if(!Clear()){if(!pending.Contains(this))pending.Add(this);doc.Editor.WriteMessage(HgpText.T("\nKhung tạm chưa được CAD xác nhận xóa; chạy lại ở khung nhìn này hoặc khởi động lại CAD.","\nCAD did not confirm outline cleanup; retry in this viewport or restart CAD."));}}
        }
        internal static void Run(Document doc){
            var ed=doc.Editor;if(!Display.Ready(doc)){ed.WriteMessage(HgpText.T("\nCòn khung tạm chưa xác nhận xóa; trở lại khung nhìn cũ hoặc khởi động lại CAD.","\nPrevious outline cleanup is unconfirmed; return to its viewport or restart CAD."));return;}var option=new PromptKeywordOptions(HgpText.T("\nChọn chế độ [Single/Multiple] <Single>: ","\nChoose mode [Single/Multiple] <Single>: ")){AllowNone=true};option.Keywords.Add("Single");option.Keywords.Add("Multiple");option.Keywords.Default="Single";var mode=ed.GetKeywords(option);if(mode.Status!=PromptStatus.OK&&mode.Status!=PromptStatus.None)return;
            var picks=PickSources(doc,mode.StringResult=="Multiple");if(picks==null)return;if(picks.Count==0){ed.WriteMessage(HgpText.T("\nKhông tìm thấy đối tượng chứa Field hợp lệ.","\nNo valid field source selected."));return;}
            ed.WriteMessage(HgpText.T("\nĐang đọc liên kết Field từ DXF tạm cục bộ…","\nReading field references from temporary local DXF…"));var graph=NativeDxfSnapshot.Read(doc);int skipped;var scenes=Read(doc,picks,graph,out skipped);
            if(scenes.Count==0){ed.WriteMessage(HgpText.T("\nKhông tìm thấy đối tượng chứa Field hợp lệ có liên kết xác minh được.","\nNo valid field sources with verified links found."));return;}
            if(skipped>0)ed.WriteMessage(HgpText.T("\nBỏ qua đối tượng/liên kết không xác minh được: ","\nSkipped unverified objects/links: ")+skipped);
            using(var display=new Display(doc,scenes)){display.Draw();ed.PointMonitor+=display.OnPoint;try{ed.GetPoint(new PromptPointOptions(HgpText.T("\nKhung xanh: Field; đỏ: nguồn; vàng: liên kết. Nhấn Enter/Esc hoặc bấm để thoát: ","\nGreen: field; red: source; yellow: link. Enter/Esc or click to exit: ")){AllowNone=true});}finally{ed.PointMonitor-=display.OnPoint;}}
        }
    }
}
