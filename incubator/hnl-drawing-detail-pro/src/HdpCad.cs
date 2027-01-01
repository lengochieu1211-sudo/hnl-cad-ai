using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;

[assembly:CommandClass(typeof(HNL.HDP.DetailCommands))]
namespace HNL.HDP
{
    public sealed class DetailCommands
    {
        [CommandMethod("HDP",CommandFlags.Modal)]
        public void Open()
        {
            var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;
            var db=doc.Database;var ed=doc.Editor;
            try{
                if(!db.TileMode)throw new InvalidOperationException("HDP: Hãy chuyển sang Model trước.");
                var cs=ed.CurrentUserCoordinateSystem.CoordinateSystem3d;
                if(cs.Origin.DistanceTo(Point3d.Origin)>1e-7||(cs.Xaxis-Vector3d.XAxis).Length>1e-7||(cs.Yaxis-Vector3d.YAxis).Length>1e-7)
                    throw new InvalidOperationException("HDP TEST: Chọn UCS World trước khi trích vùng hình chữ nhật.");
                using(var view=ed.GetCurrentView()){
                    if((view.ViewDirection.GetNormal()-Vector3d.ZAxis).Length>1e-7||Math.Abs(Math.Sin(view.ViewTwist/2))>1e-7)
                        throw new InvalidOperationException("HDP TEST: Chọn mặt nhìn TOP, không xoay View.");
                }
                var choice=new PromptKeywordOptions("\nHDP [Vung/MatCat] <Vung>: ");choice.Keywords.Add("Vung");choice.Keywords.Add("MatCat");choice.Keywords.Default="Vung";choice.AllowNone=true;
                var selectedMode=ed.GetKeywords(choice);
                if(selectedMode.Status==PromptStatus.Cancel)return;
                if(selectedMode.Status==PromptStatus.OK&&selectedMode.StringResult=="MatCat"){OpenSection(doc,db,ed);return;}
                if(selectedMode.Status!=PromptStatus.OK&&selectedMode.Status!=PromptStatus.None)return;
                var a=ed.GetPoint("\nHNL Drawing Detail Pro – Chọn góc đầu của vùng hình chiếu 2D: ");
                if(a.Status!=PromptStatus.OK)return;
                var b=ed.GetCorner(new PromptCornerOptions("\nChọn góc đối diện của vùng tổng hoặc mặt cắt có sẵn: ",a.Value));
                if(b.Status!=PromptStatus.OK)return;
                if(Math.Abs(a.Value.Z-b.Value.Z)>1e-7||Math.Abs(a.Value.Z)>1e-7)throw new InvalidOperationException("HDP TEST: Chỉ hỗ trợ phạm vi WCS XY (Z=0).");
                var selected=new Rect(a.Value.X,a.Value.Y,b.Value.X,b.Value.Y);
                var found=ed.SelectCrossingWindow(new Point3d(selected.L,selected.B,0),new Point3d(selected.R,selected.T,0));
                if(found.Status!=PromptStatus.OK||found.Value==null||found.Value.Count==0)
                    throw new InvalidOperationException("Không xác nhận được đối tượng CAD trong vùng đang hiển thị. Zoom tới phạm vi và chọn lại.");
                var initial=ReadNames(db);
                var window=new DetailWindow(selected,initial,Convert.ToInt32(CadApp.GetSystemVariable("INSUNITS"),CultureInfo.InvariantCulture),ReadObserved(db));
                CadApp.ShowModalWindow(window);
                if(window.Result==null){ed.WriteMessage("\nHDP: Đã hủy, không tạo layout.");return;}
                if(!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)||!db.TileMode)
                    throw new InvalidOperationException("Bản vẽ đã đổi sau xem trước. Chọn lại vùng.");
                var plan=window.Result;
                var current=ReadNames(db);
                if(plan.Sheets.Any(s=>current.Contains(s.Name)))throw new InvalidOperationException("Tên layout vừa thay đổi. Xem trước lại trước khi tạo.");
                using(var plot=PreparePlot(plan))
                {
                    // This modal command uses one database transaction for all named
                    // layouts and new paperspace content. Never opens model space for write.
                    CreateAll(db,plan,plot);
                }
                ed.WriteMessage("\nHDP: Đã tạo "+plan.Sheets.Count+" layout riêng. Kiểm tra tab layout, khổ in và DIM phạm vi; UNDO để hoàn tác lệnh.");
                foreach(var sh in plan.Sheets)ed.WriteMessage("\n  "+sh.Name);
            }catch(System.Exception ex){ed.WriteMessage("\nHDP: "+ex.Message+" Kiểm tra bản vẽ trước khi tiếp tục.");}
        }

        static ObservedModel ReadObserved(Database db)
        {
            var extents=new List<ObservedExtent>();int unknown=0,count=0;bool complete=true;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
                var ms=(BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace],OpenMode.ForRead);
                foreach(ObjectId id in ms){
                    if(++count>20000||watch.ElapsedMilliseconds>1800){complete=false;unknown++;break;}
                    try{
                        var ent=tr.GetObject(id,OpenMode.ForRead) as Entity;
                        if(ent==null){unknown++;complete=false;continue;}
                        // Block/Xref and proxy may have incomplete nested extents; never certify empty.
                        if(ent is BlockReference||ent.GetType().Name=="ProxyEntity"){complete=false;unknown++;}
                        var e=ent.GeometricExtents;
                        extents.Add(new ObservedExtent(e.MinPoint.X,e.MinPoint.Y,e.MaxPoint.X,e.MaxPoint.Y));
                    }catch{unknown++;complete=false;}
                }
                tr.Commit();
            }
            return new ObservedModel(extents,complete,unknown);
        }
        static P2 XY(Point3d p){if(Math.Abs(p.Z)>1e-7)throw new ArgumentException("Mặt cắt sơ đồ chỉ lấy đoạn phẳng Z=0.");return new P2(p.X,p.Y);}
        static void OpenSection(Document doc,Database db,Editor ed)
        {
            var a=ed.GetPoint("\nChọn đầu tuyến cắt A–A: ");if(a.Status!=PromptStatus.OK)return;
            var b=ed.GetPoint(new PromptPointOptions("\nChọn cuối tuyến cắt A–A: "){BasePoint=a.Value,UseBasePoint=true});if(b.Status!=PromptStatus.OK)return;
            var look=ed.GetPoint("\nChọn một điểm về phía nhìn của tuyến cắt: ");if(look.Status!=PromptStatus.OK)return;
            P2 pa=XY(a.Value),pb=XY(b.Value),pl=XY(look.Value);
            var selection=ed.GetSelection(new PromptSelectionOptions{MessageForAdding="\nChọn các Line/Polyline thẳng của mặt bằng (không phải toàn bộ kết cấu): "});
            if(selection.Status!=PromptStatus.OK||selection.Value==null)return;
            var list=new List<TraceSegment>();int unsupported=0;
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(ObjectId id in selection.Value.GetObjectIds()){
                    try{
                        var ent=tr.GetObject(id,OpenMode.ForRead) as Entity;var tmp=new List<TraceSegment>();
                        var line=ent as Line;var poly=ent as Polyline;
                        if(line!=null)tmp.Add(new TraceSegment(XY(line.StartPoint),XY(line.EndPoint),id.Handle.ToString()));
                        else if(poly!=null){
                            int n=poly.NumberOfVertices-(poly.Closed?0:1);
                            for(int i=0;i<n;i++){
                                if(Math.Abs(poly.GetBulgeAt(i))>1e-10)throw new ArgumentException("Polyline có cung.");
                                tmp.Add(new TraceSegment(XY(poly.GetPoint3dAt(i)),XY(poly.GetPoint3dAt((i+1)%poly.NumberOfVertices)),id.Handle.ToString()));
                            }
                        }else throw new ArgumentException("Đối tượng không hỗ trợ.");
                        if(tmp.Count==0)throw new ArgumentException("Không có đoạn.");
                        if(list.Count+tmp.Count>50000)throw new InvalidOperationException("Quá 50.000 đoạn. Chọn phạm vi nhỏ hơn.");
                        list.AddRange(tmp);
                    }catch(ArgumentException){unsupported++;}
                    catch(Autodesk.AutoCAD.Runtime.Exception){unsupported++;}
                }
                tr.Commit();
            }
            if(list.Count==0)throw new InvalidOperationException("Không có Line/Polyline thẳng Z=0 hợp lệ.");
            var window=new SectionWindow(pa,pb,pl,list,unsupported,Convert.ToInt32(CadApp.GetSystemVariable("INSUNITS"),CultureInfo.InvariantCulture),ReadNames(db));
            CadApp.ShowModalWindow(window);if(window.Result==null)return;
            if(!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)||!db.TileMode)throw new InvalidOperationException("Bản vẽ thay đổi; chọn lại.");
            var section=window.Result;var names=ReadNames(db);
            if(section.PaperPlan.Sheets.Any(x=>names.Contains(x.Name)))throw new InvalidOperationException("Tên layout vừa thay đổi; chọn lại.");
            using(var ps=PreparePlot(section.PaperPlan))CreateAll(db,section.PaperPlan,ps,section);
            ed.WriteMessage("\nHDP: Đã tạo "+(section.Architecture!=null?"mặt cắt cấu tạo theo thông số xác nhận":"mặt cắt sơ đồ")+" A–A, "+section.Marks.Count+" giao tuyến. Không phải thiết kế kết cấu; kiểm tra layout, UNDO để hoàn tác.");
        }
        static HashSet<string> ReadNames(Database db)
        {
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var dict=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
                foreach(DBDictionaryEntry entry in dict)names.Add(entry.Key);
                tr.Commit();return names;
            }
        }

        static PlotSettings PreparePlot(Plan plan)
        {
            var settings=new PlotSettings(false);
            try{
                var v=PlotSettingsValidator.Current;
                v.RefreshLists(settings);
                // Exact named PDF device: fail before touching drawing if unavailable.
                const string device="DWG To PDF.pc3";
                v.SetPlotConfigurationName(settings,device,null);
                v.RefreshLists(settings);
                string prefix="ISO_full_bleed_A"+plan.Settings.Paper+"_";
                string media=null;
                foreach(string name in v.GetCanonicalMediaNameList(settings)){
                    if(!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
                    if(!name.EndsWith("_MM)",StringComparison.OrdinalIgnoreCase))continue;
                    media=name;break;
                }
                if(media==null)throw new InvalidOperationException("Thiếu khổ PDF full bleed A"+plan.Settings.Paper+". Kiểm tra DWG To PDF.pc3 trong AutoCAD.");
                v.SetPlotConfigurationName(settings,device,media);
                v.SetPlotPaperUnits(settings,PlotPaperUnit.Millimeters);
                var actual=settings.PlotPaperSize;
                if(Math.Abs(actual.X-plan.PaperWidth)<1.5&&Math.Abs(actual.Y-plan.PaperHeight)<1.5)
                    v.SetPlotRotation(settings,PlotRotation.Degrees000);
                else if(Math.Abs(actual.X-plan.PaperHeight)<1.5&&Math.Abs(actual.Y-plan.PaperWidth)<1.5)
                    v.SetPlotRotation(settings,PlotRotation.Degrees090);
                else throw new InvalidOperationException("Khổ PDF được trả về không đúng kích thước dự kiến; chưa tạo.");
                v.SetPlotType(settings,Autodesk.AutoCAD.DatabaseServices.PlotType.Layout);
                v.SetUseStandardScale(settings,true);v.SetStdScaleType(settings,StdScaleType.StdScale1To1);
                return settings;
            }catch{settings.Dispose();throw;}
        }

        static void CreateAll(Database db,Plan p,PlotSettings plot,SectionResult section=null)
        {
            using(var tr=db.TransactionManager.StartTransaction()){
                var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForWrite);
                var ld=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
                int order=0;
                foreach(DBDictionaryEntry item in ld){var layout=(Layout)tr.GetObject(item.Value,OpenMode.ForRead);order=Math.Max(order,layout.TabOrder);}
                foreach(var sh in p.Sheets)if(ld.Contains(sh.Name))throw new InvalidOperationException("Tên layout trùng: "+sh.Name);
                var lt=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForWrite);
                var st=(TextStyleTable)tr.GetObject(db.TextStyleTableId,OpenMode.ForWrite);
                ObjectId viewLayer=Layer(lt,tr,"HDP-VIEW",false,8),frameLayer=Layer(lt,tr,"HDP-FRAME",true,7),noteLayer=Layer(lt,tr,"HDP-NOTE",true,7);
                var materialLayers=new Dictionary<MaterialKind,ObjectId>();
                if(section!=null&&section.Architecture!=null)foreach(var kind in section.Architecture.Bands.Select(x=>x.Kind).Distinct())materialLayers.Add(kind,Layer(lt,tr,"HDP-MAT-"+kind.ToString().ToUpperInvariant(),true,7));
                var style=new TextStyleTableRecord{Name=UniqueStyle(st,"HDP_TEXT"),FileName="arial.ttf"};
                ObjectId styleId=st.Add(style);tr.AddNewlyCreatedDBObject(style,true);
                var dt=(DimStyleTable)tr.GetObject(db.DimStyleTableId,OpenMode.ForWrite);
                string dn="HDP_DIM";for(int i=2;dt.Has(dn);i++)dn="HDP_DIM_"+i;
                var ds=new DimStyleTableRecord{Name=dn,Dimtxsty=styleId,Dimtxt=2.5,Dimasz=2,Dimdec=1,Dimlunit=2,Dimtsz=p.Settings.Slash?2.5:0,Dimalt=false,Dimtol=false,Dimlim=false};
                ObjectId dimStyleId=dt.Add(ds);tr.AddNewlyCreatedDBObject(ds,true);
                int nextPaper=0;
                foreach(var sh in p.Sheets){
                    // Layout and its paper-space BTR are both created under the
                    // same transaction; no independent LayoutManager create calls.
                    string paperName;do{paperName="*Paper_Space"+nextPaper++;}while(bt.Has(paperName));
                    var ps=new BlockTableRecord{Name=paperName};
                    ObjectId psId=bt.Add(ps);tr.AddNewlyCreatedDBObject(ps,true);
                    var layout=new Layout{LayoutName=sh.Name,TabOrder=++order};
                    layout.AddToLayoutDictionary(db,psId);tr.AddNewlyCreatedDBObject(layout,true);
                    layout.CopyFrom(plot);
                    // Initialize only the primary paper-space viewport. Do not
                    // switch tabs or create/mutate a viewport in Model.
                    ObjectId primary=layout.Initialize();
                    foreach(ObjectId id in ps){
                        if(id==primary)continue;
                        var entity=tr.GetObject(id,OpenMode.ForRead) as Viewport;
                        if(entity!=null)throw new InvalidOperationException("Layout mới có viewport mặc định ngoài dự kiến; đã hủy.");
                    }
                    if(section==null)AddViewport(db,tr,ps,sh,viewLayer);
                    DrawSheet(db,tr,ps,p,sh,frameLayer,noteLayer,styleId,dimStyleId,section!=null,section!=null&&section.Architecture!=null);
                    if(section!=null){if(section.Architecture!=null)DrawArchitecture(db,tr,ps,sh,section,noteLayer,styleId,dimStyleId,materialLayers);else DrawSection(db,tr,ps,sh,section,frameLayer,noteLayer,styleId);}
                }
                tr.Commit();
            }
        }
        static string UniqueStyle(TextStyleTable t,string seed){string n=seed;for(int i=2;t.Has(n);i++)n=seed+"_"+i;return n;}
        static ObjectId Layer(LayerTable table,Transaction tr,string seed,bool print,short aci)
        {
            string name=seed;for(int i=2;table.Has(name);i++)name=seed+"-"+i;
            var layer=new LayerTableRecord{Name=name,IsPlottable=print,Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,aci)};
            ObjectId id=table.Add(layer);tr.AddNewlyCreatedDBObject(layer,true);return id;
        }
        static void Add(Transaction tr,BlockTableRecord ps,Entity ent,ObjectId layer)
        {ent.LayerId=layer;ps.AppendEntity(ent);tr.AddNewlyCreatedDBObject(ent,true);}
        static Point3d Pt(double x,double y){return new Point3d(x,y,0);}
        static void AddViewport(Database db,Transaction tr,BlockTableRecord ps,Sheet sh,ObjectId layer)
        {
            var v=new Viewport();v.SetDatabaseDefaults(db);
            v.CenterPoint=Pt(sh.PaperViewport.X,sh.PaperViewport.Y);v.Width=sh.PaperViewport.Width;v.Height=sh.PaperViewport.Height;
            Add(tr,ps,v,layer);
            v.On=false;v.ViewDirection=Vector3d.ZAxis;v.ViewTarget=Pt(sh.Source.X,sh.Source.Y);
            v.ViewCenter=Point2d.Origin;v.TwistAngle=0;v.ViewHeight=sh.Source.Height;v.CustomScale=sh.ModelToPaper;
            if(Math.Abs(v.CustomScale-sh.ModelToPaper)>Math.Max(sh.ModelToPaper*1e-8,1e-10))
                throw new InvalidOperationException("Tỷ lệ viewport không xác nhận được.");
            v.On=true;v.Locked=true;
        }
        static void Line(Database db,Transaction tr,BlockTableRecord ps,double x1,double y1,double x2,double y2,ObjectId layer)
        {var l=new Line(Pt(x1,y1),Pt(x2,y2));l.SetDatabaseDefaults(db);Add(tr,ps,l,layer);}
        static void Box(Database db,Transaction tr,BlockTableRecord ps,Rect r,ObjectId layer)
        {
            var pl=new Polyline(4);pl.SetDatabaseDefaults(db);
            pl.AddVertexAt(0,new Point2d(r.L,r.B),0,0,0);pl.AddVertexAt(1,new Point2d(r.R,r.B),0,0,0);
            pl.AddVertexAt(2,new Point2d(r.R,r.T),0,0,0);pl.AddVertexAt(3,new Point2d(r.L,r.T),0,0,0);pl.Closed=true;Add(tr,ps,pl,layer);
        }
        static void Text(Database db,Transaction tr,BlockTableRecord ps,double x,double y,double height,string value,ObjectId layer,ObjectId style)
        {
            if(string.IsNullOrEmpty(value))return;
            var text=new DBText();text.SetDatabaseDefaults(db);text.Position=Pt(x,y);text.Height=height;text.TextStyleId=style;text.TextString=value;
            Add(tr,ps,text,layer);
        }
        static void Dim(Database db,Transaction tr,BlockTableRecord ps,Point3d a,Point3d b,Point3d line,int den,bool slash,ObjectId layer,ObjectId dimStyle)
        {
            var dim=new AlignedDimension(a,b,line,"<> (mm)",dimStyle);
            dim.SetDatabaseDefaults(db);dim.DimensionStyle=dimStyle;dim.Dimlfac=den;dim.Dimscale=1;dim.Dimtxt=2.5;dim.Dimasz=2;
            dim.Dimdec=1;dim.Dimlunit=2;dim.Dimtfill=0;dim.Dimtsz=slash?2.5:0;
            Add(tr,ps,dim,layer);
        }
        static void HatchBand(Database db,Transaction tr,BlockTableRecord ps,Rect r,MaterialKind kind,ObjectId layer)
        {
            var pl=new Polyline(4);pl.SetDatabaseDefaults(db);
            pl.AddVertexAt(0,new Point2d(r.L,r.B),0,0,0);pl.AddVertexAt(1,new Point2d(r.R,r.B),0,0,0);pl.AddVertexAt(2,new Point2d(r.R,r.T),0,0,0);pl.AddVertexAt(3,new Point2d(r.L,r.T),0,0,0);pl.Closed=true;
            pl.LineWeight=kind==MaterialKind.Concrete||kind==MaterialKind.WallCore?LineWeight.LineWeight035:LineWeight.LineWeight013;
            Add(tr,ps,pl,layer);
            if(kind==MaterialKind.AirCavity)return;
            var hatch=new Hatch();hatch.SetDatabaseDefaults(db);Add(tr,ps,hatch,layer);hatch.Associative=false;
            string pattern=Math.Min(r.Width,r.Height)<0.45?"SOLID":kind==MaterialKind.Concrete?"AR-CONC":kind==MaterialKind.WallCore?"ANSI31":kind==MaterialKind.WallPlaster||kind==MaterialKind.CeilingPlaster?"ANSI32":"ANSI31";
            hatch.SetHatchPattern(HatchPatternType.PreDefined,pattern);
            if(pattern!="SOLID"){hatch.PatternScale=Math.Max(0.5,Math.Min(1.0,Math.Min(r.Width,r.Height)/8));hatch.PatternAngle=kind==MaterialKind.WallCore?0:Math.PI/2;}
            hatch.AppendLoop(HatchLoopTypes.External,new ObjectIdCollection(new[]{pl.ObjectId}));hatch.EvaluateHatch(true);
        }
        static void DrawArchitecture(Database db,Transaction tr,BlockTableRecord ps,Sheet sh,SectionResult section,ObjectId note,ObjectId style,ObjectId dimStyle,Dictionary<MaterialKind,ObjectId> materialLayers)
        {
            var model=section.Architecture;var plan=section.PaperPlan;
            foreach(var band in model.Bands){
                var r=band.Bounds;
                HatchBand(db,tr,ps,new Rect(sh.PaperX(r.L),sh.PaperY(r.B),sh.PaperX(r.R),sh.PaperY(r.T)),band.Kind,materialLayers[band.Kind]);
            }
            foreach(var gap in model.OpeningGaps){
                double x=sh.PaperX(gap.L),y=sh.PaperY(gap.B),yy=sh.PaperY(gap.T);
                // Opening itself remains void; a small note locates declared gap without a false solid.
                if(sh.PaperX(gap.R)-x>=8&&yy-y>=5)Text(db,tr,ps,x+0.5,y+(yy-y)/2,1.4,"LỖ MỞ",note,style);
            }
            double x0=sh.PaperX(0),x1=sh.PaperX(model.TraceLengthMm),sf=sh.PaperY(model.FloorMm),sc=sh.PaperY(model.CeilingMm);
            Dim(db,tr,ps,Pt(x0,sh.PaperViewport.B),Pt(x1,sh.PaperViewport.B),Pt((x0+x1)/2,sh.PaperViewport.B-8),sh.Denominator,plan.Settings.Slash,note,dimStyle);
            Dim(db,tr,ps,Pt(sh.PaperViewport.L,sf),Pt(sh.PaperViewport.L,sc),Pt(sh.PaperViewport.L-8,(sf+sc)/2),sh.Denominator,plan.Settings.Slash,note,dimStyle);
            double labelX=sh.PaperViewport.R+2;
            Line(db,tr,ps,sh.PaperViewport.R,sf,labelX,sf,note);Line(db,tr,ps,sh.PaperViewport.R,sc,labelX,sc,note);
            Text(db,tr,ps,labelX,sf+1,1.8,"S",note,style);Text(db,tr,ps,labelX,sc+1,1.8,"T",note,style);
            // The figure envelope reserves 20 mm above for material key, even at fit limit.
            for(int i=0;i<model.Legend.Length;i++)Text(db,tr,ps,15,plan.PaperHeight-13-4*i,2.2,model.Legend[i],note,style);
            Text(db,tr,ps,15,plan.PaperHeight-26,2.2,"S (sàn): "+model.FloorMm.ToString("0.##",CultureInfo.InvariantCulture)+"; T (trần): "+model.CeilingMm.ToString("0.##",CultureInfo.InvariantCulture)+" mm | Lỗ mở khai báo: "+model.OpeningGaps.Count,note,style);
        }
        static void DrawSection(Database db,Transaction tr,BlockTableRecord ps,Sheet sh,SectionResult section,ObjectId frame,ObjectId note,ObjectId style)
        {
            Rect f=sh.PaperViewport;
            Line(db,tr,ps,f.L,f.B,f.R,f.B,frame);Line(db,tr,ps,f.L,f.T,f.R,f.T,frame);
            foreach(var mark in section.Marks){
                double x=sh.PaperX(mark.Xmm);
                Line(db,tr,ps,x,f.B,x,f.T,note);
                if(mark.Touch)Text(db,tr,ps,x,f.T-3,1.7,"*",note,style);
            }
            Text(db,tr,ps,f.L,f.T+2,2.5,"TRẦN "+section.CeilingMm.ToString("0.##",CultureInfo.InvariantCulture)+" mm",note,style);
            Text(db,tr,ps,f.L,f.B+2,2.5,"SÀN "+section.FloorMm.ToString("0.##",CultureInfo.InvariantCulture)+" mm",note,style);
            Text(db,tr,ps,f.L,f.T+7,2.2,"SƠ ĐỒ GIAO TUYẾN • CAO ĐỘ NHẬP TAY • KHÔNG PHẢI MẶT CẮT KẾT CẤU",note,style);
        }
        static void DrawSheet(Database db,Transaction tr,BlockTableRecord ps,Plan p,Sheet s,ObjectId frame,ObjectId note,ObjectId style,ObjectId dimStyle,bool derived,bool architecture)
        {
            double w=p.PaperWidth,h=p.PaperHeight;
            Box(db,tr,ps,new Rect(10,10,w-10,h-10),frame);Box(db,tr,ps,new Rect(10,10,w-10,45),frame);
            Line(db,tr,ps,w-108,10,w-108,45,frame);Line(db,tr,ps,w-108,26,w-10,26,frame);
            Text(db,tr,ps,15,36,3,"HNL TOOL  |  DRAWING DETAIL PRO – TEST",note,style);
            Text(db,tr,ps,15,27,4,p.Settings.Title,note,style);
            Text(db,tr,ps,15,18,2.7,s.Index?"BẢN TỔNG / CHỈ MỤC":"PHẠM VI "+s.ID+" – "+(derived?(architecture?"MẶT CẮT CẤU TẠO A–A":"MẶT CẮT SƠ ĐỒ A–A"):p.Settings.Section?"MẶT CẮT CÓ SẴN":"MẶT BẰNG"),note,style);
            Text(db,tr,ps,15,12,2.15,p.Settings.Note,note,style);
            Text(db,tr,ps,w-104,34,3,s.Name,note,style);
            Text(db,tr,ps,w-104,20,3,"TỶ LỆ 1:"+s.Denominator+"   |   A"+p.Settings.Paper,note,style);
            Text(db,tr,ps,w-104,13,2.3,"IN 1:1 · PHẠM VI WCS XY",note,style);
            Rect f=s.PaperViewport;
            if(p.Settings.Dimensions&&!s.Index&&!architecture){
                Text(db,tr,ps,12,48,2.3,"DIM: KÍCH THƯỚC PHẠM VI, KHÔNG PHẢI KÍCH THƯỚC CẤU KIỆN",note,style);
                Dim(db,tr,ps,Pt(f.L,f.B),Pt(f.R,f.B),Pt(f.X,f.B-8),s.Denominator,p.Settings.Slash,note,dimStyle);
                Dim(db,tr,ps,Pt(f.L,f.B),Pt(f.L,f.T),Pt(f.L-8,f.Y),s.Denominator,p.Settings.Slash,note,dimStyle);
            }
            if(s.Index){
                foreach(var detail in p.Sheets.Where(x=>!x.Index)){
                    var r=new Rect(s.PaperX(detail.Source.L),s.PaperY(detail.Source.B),s.PaperX(detail.Source.R),s.PaperY(detail.Source.T));
                    Box(db,tr,ps,r,note);
                    // IDs are unique within this set and appear in each detail's
                    // title block. Keep labels compact for overlapped crop edges.
                    Text(db,tr,ps,r.L+1,r.T-Math.Min(3,r.Height/2),Math.Min(2.7,Math.Max(0.7,r.Height/4)),detail.ID,note,style);
                }
            }
        }
    }
}
