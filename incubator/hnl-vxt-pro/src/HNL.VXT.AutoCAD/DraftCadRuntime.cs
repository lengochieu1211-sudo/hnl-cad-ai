using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.Geometry;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Geometry;
using HNL.VXT.UI.ViewModels;
using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.AutoCAD
{
    internal sealed class DraftSource
    {
        internal ObjectId Id;
        internal string Fingerprint;
        internal string ExpectedXpBlockName;
    }
    internal sealed class DraftPreviewCache
    {
        internal DraftSettings Settings;
        internal DraftPlan Plan;
        internal List<DraftSource> Sources;
        internal VxtPointPickSnapshot Watch;
        internal ObjectId ResolvedDimStyle;
        internal Dictionary<DraftPath,DraftWallBlockMember> WallBlocks;
    }

    /// <summary>Explicit modal draft session. Never opens source objects for write. Preview and
    /// Create consume the same immutable-after-build plan; source edits force a new preview.</summary>
    internal static class DraftCadRuntime
    {
        private const double T=.1;
        private const int Limit=3000;
        private sealed class Cancelled : System.Exception { }

        internal static void Preview()
        {
            var doc=Application.DocumentManager.MdiActiveDocument;
            if(doc==null||!VxtPaletteService.IsActive){AbortPending("HCF hoặc bản vẽ chưa sẵn sàng.",false);return;}
            var session=VxtSession.Current;
            if(!session.DraftGate.TryTake(false,out var s,out var ticket))return;
            session.DraftCache=null;
            var dynamicPreview=new Dictionary<DraftPath,List<Entity>>();
            var dynamicMembers=new Dictionary<DraftPath,DraftWallBlockMember>();
            try
            {
                VxtTransientPreview.Instance.Clear();
                LayInCadRuntime.ClearPreview();
                if(VxtTransientPreview.Instance.TrackedDrawableCount>0||LayInCadRuntime.ActiveDrawableCount>0)
                    throw Invalid("Không thể giải phóng Preview cũ an toàn.");
                var sources=new List<DraftSource>();
                DraftPlan plan;
                ObjectId resolvedDimStyle=ObjectId.Null;
                using(var tr=doc.Database.TransactionManager.StartTransaction())
                {
                    var space=VxtSelectedBoundaryGuard.RequireModelSpace(doc.Database,tr);
                    if(doc.Database.Insunits!=UnitsValue.Millimeters && doc.Database.Insunits!=UnitsValue.Undefined)
                        throw Invalid("TEST chỉ vẽ bản vẽ đơn vị mm. Không tự quy đổi bản vẽ.");
                    if(s.Mode==DraftMode.WallPlan)
                    {
                        var path=SelectPath(doc.Editor,tr,space,sources);
                        plan=WallDraftPlanner.BuildPlan(path,s,s.SelectWallOpenings?SelectPlanOpenings(doc.Editor,path):new List<PlanOpening>());
                    }
                    else if(s.Mode==DraftMode.WallElevation)
                    {
                        var selection=EntityOption(doc.Editor,VxtLanguage.Pick("Chọn Polyline kín biên mặt đứng hoặc Enter để chọn 2 góc: ","Select closed elevation boundary polyline or Enter to pick two corners: "),true);
                        if(selection.Status==PromptStatus.OK)
                        {
                            var p=(Polyline)Load(selection.ObjectId,tr,space,sources);
                            if(!p.Closed)throw Invalid("Polyline biên mặt đứng phải kín.");
                            var outer=PlainPolyline(p);
                            var holes=s.SelectWallOpenings?ReadOptionalLoops(doc.Editor,tr,space,sources):new List<List<Point2>>();
                            // Work in local XY, avoid precision loss at large WCS coordinates.
                            var origin=outer[0];
                            Point2 Local(Point2 v)=>v-origin;
                            plan=WallDraftPlanner.BuildElevation(new Boundary2(outer.Select(Local)),holes.Select(h=>new Boundary2(h.Select(Local))).ToArray(),s);
                            plan.Transform(v=>v+origin);
                        }
                        else if(selection.Status==PromptStatus.None)
                        {
                            var rect=SelectElevationCorners(doc.Editor);
                            var origin=rect.origin;
                            var opens=s.SelectWallOpenings?SelectOpenings(doc.Editor,v=>v-origin):new List<OpenRect>();
                            plan=WallDraftPlanner.BuildElevation(rect.width,rect.height,opens,s);
                            plan.Transform(v=>v+origin);
                        }
                        else throw new Cancelled();
                    }
                    else
                    {
                        // A single physical region and actual XP linework, not guessed block bounds.
                        var outer=ReadSelectedClosed(doc.Editor,tr,space,sources,VxtLanguage.Pick("Chọn Polyline kín biên trần: ","Select closed ceiling boundary polyline: "));
                        var holes=ReadOptionalLoops(doc.Editor,tr,space,sources);
                        var xp=ReadSupports(doc.Editor,tr,space,sources,false,VxtLanguage.Pick("Chọn tim XP thật (LINE/Polyline thẳng hoặc Block XP mẫu HCF có tim AP_TC_TRUC): ","Select actual furring axes (LINE/straight polyline or HCF furring block with AP_TC_TRUC): "),session.Settings.FurringBlockName);
                        if(xp.Count==0)throw Invalid("Chưa chọn XP.");
                        var backing=ReadSupports(doc.Editor,tr,space,sources,true,
                            VxtLanguage.Pick("Chọn tim thanh đỡ nối ngang có sẵn: ","Select existing cross-joint backing axes: "));
                        var origin=outer[0];
                        var d=xp[0].B-xp[0].A;
                        var angle=Math.Atan2(d.Y,d.X)-Math.PI/2;
                        Point2 Local(Point2 p)=>Transform2.Rotate(p-origin,-angle);
                        Segment2 LocalAxis(Segment2 x,bool vertical)
                        {
                            var a=Local(x.A);var b=Local(x.B);
                            if((vertical?Math.Abs(a.X-b.X):Math.Abs(a.Y-b.Y))>T)
                                throw Invalid("XP không cùng phương hoặc thanh đỡ không trực giao. Chọn từng vùng cùng hướng; TEST không tự suy ra.");
                            // Do not extend the source axis past its actual endpoints.
                            return vertical?new Segment2(new Point2((a.X+b.X)/2,a.Y),new Point2((a.X+b.X)/2,b.Y)):
                                new Segment2(new Point2(a.X,(a.Y+b.Y)/2),new Point2(b.X,(a.Y+b.Y)/2));
                        }
                        plan=SheetDraftPlanner.BuildCeiling(new Boundary2(outer.Select(Local)),
                            holes.Select(h=>new Boundary2(h.Select(Local))), xp.Select(x=>LocalAxis(x,true)),
                            backing.Select(x=>LocalAxis(x,false)),s);
                        plan.Transform(p=>origin+Transform2.Rotate(p,angle));
                    }
                    if(plan.Paths.Count+plan.Dimensions.Count>Limit||plan.Paths.Count==0)
                        throw Invalid("Không có đối tượng hoặc quá giới hạn Preview TEST. Chia vùng.");
                    RequireCurrent(session,ticket);
                    resolvedDimStyle=ValidateResources(doc.Database,tr,s,plan);
                    // Evaluate chosen C/U blocks independently. Any trial references
                    // exist only in a nested transaction that is explicitly aborted.
                    var selectedSamples=new Dictionary<DraftMemberRole,DraftWallBlockSample>();
                    foreach(var role in new[]{DraftMemberRole.VerticalStud,DraftMemberRole.HorizontalTrack,DraftMemberRole.VerticalStudRow2,DraftMemberRole.HorizontalTrackRow2,DraftMemberRole.SheetRectangle})
                    {
                        if(!s.UsesDynamicBlock(role)||!plan.Paths.Any(p=>s.DynamicRole(p)==role))continue;
                        session.WallBlockSamples.TryGetValue(role,out var prior);
                        var sample=DraftWallDynamicBlock.Select(doc.Editor,tr,space,role,prior);
                        if(sample==null)throw new Cancelled();
                        selectedSamples.Add(role,sample);
                    }
                    if(s.UsesDynamicBlock(DraftMemberRole.SheetRectangle)&&plan.Paths.Any(p=>(p.Kind==DraftKind.SheetA||p.Kind==DraftKind.SheetB)&&!p.IsBoardRectangle))
                        plan.Notes.Add(VxtLanguage.Pick("Tấm cắt không chữ nhật giữ Polyline; Block động chỉ áp dụng tấm chữ nhật.","Non-rectangular boards remain polylines; dynamic blocks apply to rectangles only."));
                    if(selectedSamples.Count>0)
                    {
                        using(var trial=doc.Database.TransactionManager.StartTransaction())
                        {
                            var model=(BlockTableRecord)trial.GetObject(space,OpenMode.ForWrite);
                            var ltypes=(LinetypeTable)trial.GetObject(doc.Database.LinetypeTableId,OpenMode.ForRead);
                            var layers=(LayerTable)trial.GetObject(doc.Database.LayerTableId,OpenMode.ForRead);
                            int count=0;
                            foreach(var path in plan.Paths)
                            {
                                if(!selectedSamples.TryGetValue(s.DynamicRole(path),out var sample))continue;
                                RequireCurrent(session,ticket);
                                var layerName=s.Layer(path.OutputKind,path.LayerIndex,path.FrameRow);
                                var layer=layers.Has(layerName)?layers[layerName]:ObjectId.Null;
                                var br=DraftWallDynamicBlock.Append(path,sample,model,trial,doc.Database,layer,ltypes["ByLayer"]);
                                var curves=DraftWallDynamicBlock.Describe(br,path,trial,out var signature);
                                dynamicPreview.Add(path,curves);
                                dynamicMembers.Add(path,new DraftWallBlockMember{Sample=sample,Signature=signature});
                                count+=curves.Count;
                                if(count>6000||dynamicMembers.Count>1000)throw Invalid("Block động quá nhiều; chia vùng để xem trước.");
                            }
                            trial.Abort();
                        }
                    }
                    // No commit in selection/preview; all transient curves detached.
                    VxtTransientPreview.Instance.ShowDraft(plan,s,doc,tr,resolvedDimStyle,dynamicPreview);
                }
                RequireCurrent(session,ticket);
                if(!VxtTransientPreview.Instance.DraftPlanActive)
                    throw Invalid("Preview không sẵn sàng.");
                session.DraftCache=new DraftPreviewCache{Plan=plan,Settings=s.Clone(),Sources=sources,Watch=new VxtPointPickSnapshot(doc.Database),ResolvedDimStyle=resolvedDimStyle,WallBlocks=dynamicMembers};
                foreach(var item in dynamicMembers.Values.Select(m=>m.Sample).Distinct())
                {
                    var role=s.DynamicRole(dynamicMembers.First(m=>m.Value.Sample==item).Key);
                    session.WallBlockSamples[role]=item.SampleId;
                }
                var readyText=s.Mode==DraftMode.ConcealedSheets
                    ? (plan.HasUnverifiedCrossSeams?"Xem trước sẵn sàng • mối nối ngang chưa xác minh.":"Xem trước bản chia tấm 2D • bấm Tạo.")
                    : DraftCreateApproval.RequiresConfirmation(plan)
                    ? "Xem trước sẵn sàng • bấm Tạo và xác nhận cấu tạo."
                    : "Xem trước sẵn sàng • bấm Tạo.";
                Report(session,s,readyText+"\n"+plan.Summary+"\n"+string.Join("\n",plan.Candidates.Select(c=>c.ToString()))+
                    "\n"+string.Join("\n",plan.Notes),true);
                doc.Editor.WriteMessage("\nHNL Tool - "+VxtLanguage.Status(plan.Summary)+"\n"+string.Join("\n",plan.Notes.Select(VxtLanguage.Status)));
            }
            catch(Cancelled)
            {
                if(VxtTransientPreview.Instance.DraftPlanActive)VxtTransientPreview.Instance.Clear();
                if(session.DraftGate.IsCurrent(ticket))
                    Report(session,s,"Đã hủy chọn; không tạo đối tượng.",false);
            }
            catch(System.Exception ex)
            {
                VxtTransientPreview.Instance.Clear();session.DraftCache=null;
                if(session.DraftGate.IsCurrent(ticket))
                    Report(session,s,ex.Message,false);
                doc.Editor.WriteMessage("\nHNL Tool - Draft TEST: "+VxtLanguage.Status(ex.Message));
            }
            finally
            {
                try{foreach(var curves in dynamicPreview.Values)foreach(var e in curves)if(e!=null)try{e.Dispose();}catch{}}
                finally{session.DraftGate.Finish(ticket);}
            }
        }

        internal static void Create()
        {
            var doc=Application.DocumentManager.MdiActiveDocument;
            if(doc==null||!VxtPaletteService.IsActive){AbortPending("HCF hoặc bản vẽ chưa sẵn sàng.",false);return;}
            var session=VxtSession.Current;
            if(!session.DraftGate.TryTake(true,out var request,out var ticket))return;
            var cache=session.DraftCache;
            bool committed=false;
            try
            {
                if(cache==null||cache.Watch==null||cache.Watch.IsStale||!VxtTransientPreview.Instance.DraftPlanActive||
                    request.Fingerprint()!=cache.Settings.Fingerprint())
                    throw Invalid("Preview hoặc thông số đã đổi. Chọn và xem trước lại trước khi Tạo.");
                // Same world geometry, same Layer/DIM and cached planner result. Validate source
                // under the creation transaction; never substitute a fresh unrelated plan.
                using(var tr=doc.Database.TransactionManager.StartTransaction())
                {
                    var db=doc.Database;
                    var space=VxtSelectedBoundaryGuard.RequireModelSpace(db,tr);
                    foreach(var src in cache.Sources)
                    {
                        if(src.Id.IsNull||!src.Id.IsValid||src.Id.IsErased)
                            throw Invalid("Nguồn đã xóa/đổi; xem trước lại.");
                        var e=tr.GetObject(src.Id,OpenMode.ForRead,false) as Entity;
                        if(e==null||e.OwnerId!=space||Fingerprint(e,tr,src.ExpectedXpBlockName)!=src.Fingerprint)
                            throw Invalid("Hình học nguồn đã thay đổi; xem trước lại.");
                    }
                    if(cache.WallBlocks!=null)
                        foreach(var sample in cache.WallBlocks.Values.Select(m=>m.Sample).Distinct())
                            DraftWallDynamicBlock.RequireUnchanged(sample,tr,space);
                    var dimStyle=ValidateResources(db,tr,request,cache.Plan);
                    if(dimStyle!=cache.ResolvedDimStyle)
                        throw Invalid("Kiểu DIM hiện hành đã thay đổi; xem trước lại.");
                    // This is explicit, one-time approval in the modal CAD command. No writes or style creation precede it.
                    RequireCurrent(session,ticket);
                    var approved=DraftCreateApproval.Confirm(request,cache.Plan,unbacked=>VxtLanguage.ConfirmDraftCreate(unbacked,request.Mode==DraftMode.ConcealedSheets));
                    RequireCurrent(session,ticket);
                    if(!ReferenceEquals(Application.DocumentManager.MdiActiveDocument,doc)||cache.Watch.IsStale||!VxtPaletteService.IsActive)
                        throw Invalid("Bản vẽ/nguồn đã đổi trong lúc xác nhận; xem trước lại.");
                    if(!approved)
                    {
                        Report(session,request,VxtLanguage.Pick("Đã hủy tạo; vẫn giữ xem trước. Bấm Tạo lại khi sẵn sàng.","Creation canceled; preview retained. Click Create when ready.")+
                            (cache.Plan.HasUnverifiedCrossSeams?"\nCảnh báo: Mối nối ngang chưa xác minh thanh đỡ. Chỉ là bản chia tấm 2D, không xác nhận cấu tạo.":""),true);
                        doc.Editor.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Đã hủy tạo; không đổi bản vẽ.","\nHNL Tool - Creation canceled; drawing unchanged."));
                        return;
                    }
                    if(ValidateResources(db,tr,request,cache.Plan)!=cache.ResolvedDimStyle)
                        throw Invalid("Kiểu DIM đã đổi trong lúc xác nhận; xem trước lại.");
                    VxtTransientPreview.Instance.Clear();
                    if(VxtTransientPreview.Instance.TrackedDrawableCount>0)
                        throw Invalid("Không thể xóa Preview cũ, chưa tạo.");
                    var ms=(BlockTableRecord)tr.GetObject(space,OpenMode.ForWrite);
                    var paths=cache.Plan.Paths;var dims=cache.Plan.Dimensions;
                    if(dims.Count>0)dimStyle=HcfDimStyles.Resolve(db,tr,request.DimStyle,true);
                    var layerIds=new Dictionary<string,ObjectId>(StringComparer.OrdinalIgnoreCase);
                    var ltypes=(LinetypeTable)tr.GetObject(db.LinetypeTableId,OpenMode.ForRead);
                    var byLayerType=ltypes["ByLayer"];
                    ObjectId Layer(DraftKind kind,int index,int row)
                    {
                        var name=request.Layer(kind,index,row);
                        if(!layerIds.TryGetValue(name,out var id))
                            layerIds[name]=id=VxtCadResources.EnsureLayInLayer(db,tr,name,ColorIndex(kind),"Continuous","-3");
                        return id;
                    }
                    foreach(var path in paths)
                    {
                        var layer=Layer(path.OutputKind,path.LayerIndex,path.FrameRow);
                        if(request.DynamicRole(path)!=DraftMemberRole.None)
                        {
                            if(cache.WallBlocks==null||!cache.WallBlocks.TryGetValue(path,out var member))
                                throw Invalid("Thiếu Block động đã xác minh; xem trước lại.");
                            var block=DraftWallDynamicBlock.Append(path,member.Sample,ms,tr,db,layer,byLayerType);
                            var curves=DraftWallDynamicBlock.Describe(block,path,tr,out var actual);
                            foreach(var e in curves)e.Dispose();
                            if(actual!=member.Signature)throw Invalid("Hình học Block động khác Preview; hoàn tác toàn bộ.");
                        }
                        else AppendOnLayer(PathEntity(path,db),layer,ms,tr,byLayerType);
                    }
                    foreach(var dim in dims)
                    {
                        var layer=Layer(DraftKind.Dimension,0,dim.FrameRow);
                        AppendOnLayer(DimensionEntity(dim,db,dimStyle),layer,ms,tr,byLayerType);
                    }
                    RequireCurrent(session,ticket);
                    tr.Commit();
                    committed=true;
                }
                // Commit is complete: do not call an update that can falsely report rollback.
                session.DraftCache=null;
                if(cache.Plan.Dimensions.Count>0&&HcfDimStyleChoice.IsCreate(request.DimStyle))
                {
                    var vm=request.Mode==DraftMode.ConcealedSheets?session.ViewModel?.CeilingDraft:session.ViewModel?.WallDraft;
                    vm?.RefreshDimStyles(true);
                }
                if(session.DraftGate.IsCurrent(ticket))Report(session,request,"Đã tạo • "+cache.Plan.Summary+" • UNDO trong AutoCAD."+
                    (cache.Plan.HasUnverifiedCrossSeams?"\nCảnh báo: Mối nối ngang chưa xác minh thanh đỡ. Chỉ là bản chia tấm 2D, không xác nhận cấu tạo.":""),false);
                doc.Editor.WriteMessage("\nHNL Tool - Đã tạo đúng Preview ("+cache.Plan.Paths.Count+" đường bao, "+cache.Plan.Dimensions.Count+" DIM). Dùng UNDO.");
            }
            catch(System.Exception ex)
            {
                session.DraftCache=null;
                if(committed) 
                {
                    if(session.DraftGate.IsCurrent(ticket))Report(session,request,"Đã tạo đúng Preview; kiểm tra lại màn hình.",false);
                    return;
                }
                VxtTransientPreview.Instance.Clear();
                if(session.DraftGate.IsCurrent(ticket))
                    Report(session,request,ex is Cancelled?"Đã hủy; không tạo.":ex.Message+" • Chọn lại và xem trước.",false);
                doc.Editor.WriteMessage("\nHNL Tool - Không tạo: "+(ex is Cancelled?"Đã hủy.":ex.Message));
            }
            finally{session.DraftGate.Finish(ticket);}
        }
        private static void RequireCurrent(VxtSession session,long ticket)
        {
            if(!session.DraftGate.IsCurrent(ticket))throw new Cancelled();
        }

        // Called from a modal command on authorization/availability denial, or from the
        // document cancellation hook. Event callbacks only invalidate managed ownership;
        // native erasure is deferred to the existing safe modal clear command.
        internal static void AbortPending(string message,bool modal)
        {
            var session=VxtSession.Current;
            if(!session.DraftGate.HasActiveRequest)return;
            var hadPreview=session.DraftCache!=null||VxtTransientPreview.Instance.DraftPlanActive;
            session.DraftGate.Cancel();session.DraftCache=null;
            session.ViewModel?.WallDraft?.SetStatus(message,false);
            session.ViewModel?.CeilingDraft?.SetStatus(message,false);
            if(!hadPreview)return;
            if(modal)VxtTransientPreview.Instance.Clear();
            else if(VxtPaletteService.IsActive)
                Application.DocumentManager.MdiActiveDocument?.SendStringToExecute("HNLVXTCLEARPREVIEW ",false,false,false);
        }

        private static void AppendOnLayer(Entity e,ObjectId layer,BlockTableRecord ms,Transaction tr,ObjectId byLayerType)
        {
            try
            {
                ApplyDraftStyle(e,layer,byLayerType,0);
                ms.AppendEntity(e);tr.AddNewlyCreatedDBObject(e,true);
            }
            catch
            {
                // Only an unowned native entity may be disposed here. DB-owned
                // geometry/layers are rolled back by the enclosing transaction.
                if(e.ObjectId.IsNull)e.Dispose();
                throw;
            }
        }
        private static void Report(VxtSession session,DraftSettings settings,string text,bool ready)
        {
            try
            {
                var vm=settings.Mode==DraftMode.ConcealedSheets?session.ViewModel?.CeilingDraft:session.ViewModel?.WallDraft;
                vm?.SetStatus(text,ready);
            }
            catch { /* presentation cannot change transaction outcome */ }
        }
        internal static short ColorIndex(DraftKind kind) => DraftColorPalette.DefaultAci(kind);
        internal static void ApplyDraftStyle(Entity e,ObjectId layer,ObjectId linetype,short previewColor)
        {
            // Do not inherit a changing CELTYPE/CELTSCALE from the active CAD
            // drawing between Preview/Create. New resources are Continuous/default,
            // existing layers retain their exact ByLayer style.
            e.LinetypeScale=1.0;
            if(!layer.IsNull)
            {
                VxtCadResources.ApplyByLayer(e,layer);
                e.LinetypeId=linetype;
            }
            else
            {
                e.Color=Color.FromColorIndex(ColorMethod.ByAci,previewColor);
                e.LinetypeId=linetype;
                e.LineWeight=LineWeight.ByLineWeightDefault;
            }
        }
        internal static Polyline PathEntity(DraftPath path,Database db)
        {
            var e=new Polyline(path.Points.Count);
            try
            {
                e.SetDatabaseDefaults(db);
                for(int i=0;i<path.Points.Count;i++)e.AddVertexAt(i,new Point2d(path.Points[i].X,path.Points[i].Y),0,0,0);
                e.Closed=path.Closed; return e;
            }
            catch{e.Dispose();throw;}
        }
        internal static RotatedDimension DimensionEntity(DraftDim d,Database db,ObjectId style)
        {
            var angle=Math.Atan2(d.B.Y-d.A.Y,d.B.X-d.A.X);
            var e=new RotatedDimension(angle,P3(d.A),P3(d.B),P3(d.Offset),"",style);
            try{e.SetDatabaseDefaults(db);e.DimensionStyle=style;return e;}catch{e.Dispose();throw;}
        }
        internal static ObjectId DimStyle(Database db,Transaction tr,string name)
            => HcfDimStyles.Resolve(db,tr,name,false);
        private static ObjectId ValidateResources(Database db,Transaction tr,DraftSettings s,DraftPlan plan)
        {
            s.ValidateOutputLayers(plan);
            var dimStyle=plan.Dimensions.Count>0?DimStyle(db,tr,s.DimStyle):ObjectId.Null;
            var layers=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
            var names=plan.Paths.Select(p=>s.Layer(p.OutputKind,p.LayerIndex,p.FrameRow))
                .Concat(plan.Dimensions.Select(d=>s.Layer(DraftKind.Dimension,0,d.FrameRow))).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach(var name in names)
            {
                if(!layers.Has(name))continue;
                var layer=(LayerTableRecord)tr.GetObject(layers[name],OpenMode.ForRead);
                if(layer.IsLocked||layer.IsFrozen||layer.IsOff||layer.IsDependent)
                    throw Invalid("Layer khóa/tắt/đóng băng/xref: "+name);
            }
            return dimStyle;
        }
        private static List<Point2> PlainPolyline(Polyline p)
        {
            if(p.NumberOfVertices<2||p.NumberOfVertices>256||p.Normal.GetAngleTo(Vector3d.ZAxis)>1e-8||Math.Abs(p.Elevation)>1e-6)
                throw Invalid("Chỉ nhận Polyline phẳng WCS XY, Z=0.");
            var vertices=new List<Point2>();
            for(var i=0;i<p.NumberOfVertices;i++)
            {
                if(Math.Abs(p.GetBulgeAt(i))>1e-8)throw Invalid("Đường cong chưa hỗ trợ trong TEST.");
                var pt=p.GetPoint3dAt(i);vertices.Add(P2(pt));
            }
            return vertices;
        }
        private static Point2 P2(Point3d p)
        { if(new[]{p.X,p.Y,p.Z}.Any(v=>double.IsNaN(v)||double.IsInfinity(v))||Math.Abs(p.Z)>1e-6)throw Invalid("Chỉ hỗ trợ tọa độ hữu hạn WCS XY Z=0.");return new Point2(p.X,p.Y); }
        private static Point3d P3(Point2 p)=>new Point3d(p.X,p.Y,0);
        private static string Fingerprint(Entity e,Transaction tr,string expectedXpBlockName=null)
        {
            if(e is BlockReference br)
                return BlockFingerprint(br,DraftExplicitXpBlockReader.Read(br,tr,expectedXpBlockName));
            var layer=tr.GetObject(e.LayerId,OpenMode.ForRead,false) as LayerTableRecord;
            // A window/ALL selection can include invisible or off-layer direct
            // linework. It is not a physical installed XP or visible source boundary.
            if(!e.Visible||layer==null||layer.IsOff||layer.IsFrozen||layer.IsDependent)
                throw Invalid("Nguồn LINE/Polyline đang ẩn, tắt/đóng băng layer hoặc thuộc xref.");
            IEnumerable<Point2> geo;
            string kind;
            if(e is Line l){geo=new[]{P2(l.StartPoint),P2(l.EndPoint)};kind="Line";}
            else if(e is Polyline p){geo=PlainPolyline(p);kind="Polyline:"+p.Closed;}
            else throw Invalid("Chỉ chọn LINE/Polyline, không suy ra block/hatch.");
            return e.Layer+"|"+kind+"|"+string.Join(";",geo.Select(v=>v.X.ToString("R",CultureInfo.InvariantCulture)+","+v.Y.ToString("R",CultureInfo.InvariantCulture)));
        }
        private static string BlockFingerprint(BlockReference br,DraftExplicitXpBlockReader.Axes axes) => br.Layer+"|XpBlock|"+axes.Fingerprint;
        private static Entity Load(ObjectId id,Transaction tr,ObjectId space,List<DraftSource> sources)
        {
            if(sources.Any(s=>s.Id==id))throw Invalid("Đối tượng nguồn trùng.");
            var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;
            if(e==null||e.OwnerId!=space)throw Invalid("Nguồn phải nằm trong Model Space.");
            sources.Add(new DraftSource{Id=id,Fingerprint=Fingerprint(e,tr)});
            return e;
        }
        private static PromptEntityResult EntityOption(Editor ed,string prompt,bool allowNone)
        {
            var opt=new PromptEntityOptions("\nHNL Tool - "+prompt){AllowNone=allowNone};
            opt.SetRejectMessage("\nChỉ chọn Polyline.");
            opt.AddAllowedClass(typeof(Polyline),true);
            return ed.GetEntity(opt);
        }
        private static List<Point2> SelectPath(Editor ed,Transaction tr,ObjectId space,List<DraftSource> sources)
        {
            var result=EntityOption(ed,VxtLanguage.Pick("Chọn Polyline hở tim vách hoặc Enter để chọn điểm: ","Select open wall centerline polyline or Enter to pick points: "),true);
            if(result.Status==PromptStatus.OK)
            {
                var p=(Polyline)Load(result.ObjectId,tr,space,sources);
                if(p.Closed)throw Invalid("Tuyến mặt bằng phải hở; tuyến kín chưa hỗ trợ.");
                return PlainPolyline(p);
            }
            if(result.Status!=PromptStatus.None)throw new Cancelled();
            var first=ed.GetPoint(VxtLanguage.Pick("\nChọn điểm đầu tuyến: ","\nPick the first centreline point: "));if(first.Status!=PromptStatus.OK)throw new Cancelled();
            var points=new List<Point2>{P2(first.Value.TransformBy(ed.CurrentUserCoordinateSystem))};
            var last=first.Value;
            while(true)
            {
                var next=ed.GetPoint(new PromptPointOptions(VxtLanguage.Pick("\nChọn điểm tiếp hoặc Enter xong: ","\nPick next point or Enter to finish: ")){AllowNone=true,UseBasePoint=true,BasePoint=last});
                if(next.Status==PromptStatus.None)break;
                if(next.Status!=PromptStatus.OK)throw new Cancelled();
                if(points.Count>=64)throw Invalid("Tuyến tối đa 64 điểm. Enter kết thúc hoặc chia vùng.");
                last=next.Value;points.Add(P2(last.TransformBy(ed.CurrentUserCoordinateSystem)));
            }
            if(points.Count<2)throw new Cancelled();
            return points;
        }
        private static (Point2 origin,double angle,double width,double height) SelectElevationCorners(Editor ed)
        {
            var ux=Vector3d.XAxis.TransformBy(ed.CurrentUserCoordinateSystem);var uy=Vector3d.YAxis.TransformBy(ed.CurrentUserCoordinateSystem);
            if(Math.Abs(ux.Y)>1e-8||Math.Abs(ux.Z)>1e-8||Math.Abs(uy.X)>1e-8||Math.Abs(uy.Z)>1e-8)throw Invalid("Chọn 2 góc mặt đứng trong UCS song song WCS.");
            var a1=ed.GetPoint(VxtLanguage.Pick("\nGóc thứ nhất: ","\nFirst corner: "));if(a1.Status!=PromptStatus.OK)throw new Cancelled();
            var a2=ed.GetCorner(new PromptCornerOptions(VxtLanguage.Pick("\nGóc đối diện: ","\nOpposite corner: "),a1.Value));if(a2.Status!=PromptStatus.OK)throw new Cancelled();
            var p1=P2(a1.Value.TransformBy(ed.CurrentUserCoordinateSystem));var p2=P2(a2.Value.TransformBy(ed.CurrentUserCoordinateSystem));
            return(new Point2(Math.Min(p1.X,p2.X),Math.Min(p1.Y,p2.Y)),0,Math.Abs(p2.X-p1.X),Math.Abs(p2.Y-p1.Y));
        }
        private static List<OpenRect> SelectOpenings(Editor ed,Func<Point2,Point2> local)
        {
            var result=new List<OpenRect>();
            for(var i=0;i<=32;i++)
            {
                var a=ed.GetPoint(new PromptPointOptions(VxtLanguage.Pick("\nGóc cửa/ô mở hoặc Enter kết thúc: ","\nDoor/opening corner or Enter to finish: ")){AllowNone=true});
                if(a.Status==PromptStatus.None)break;
                if(a.Status!=PromptStatus.OK)throw new Cancelled();
                if(i==32)throw Invalid("Tối đa 32 lỗ mở; Enter kết thúc hoặc chia vùng.");
                var b=ed.GetCorner(new PromptCornerOptions(VxtLanguage.Pick("\nGóc đối diện lỗ mở: ","\nOpposite opening corner: "),a.Value));if(b.Status!=PromptStatus.OK)throw new Cancelled();
                var p=local(P2(a.Value.TransformBy(ed.CurrentUserCoordinateSystem)));
                var q=local(P2(b.Value.TransformBy(ed.CurrentUserCoordinateSystem)));
                var bottom=Math.Min(p.Y,q.Y);
                if(Math.Abs(bottom)<=T)bottom=0;
                result.Add(new OpenRect(Math.Min(p.X,q.X),bottom,Math.Max(p.X,q.X),Math.Max(p.Y,q.Y)));
            }
            return result;
        }
        private static List<Point2> ReadSelectedClosed(Editor ed,Transaction tr,ObjectId space,List<DraftSource> sources,string prompt)
        {
            var r=EntityOption(ed,prompt,false);if(r.Status!=PromptStatus.OK)throw new Cancelled();
            var p=(Polyline)Load(r.ObjectId,tr,space,sources);if(!p.Closed)throw Invalid("Polyline phải kín.");
            return PlainPolyline(p);
        }
        private static List<List<Point2>> ReadOptionalLoops(Editor ed,Transaction tr,ObjectId space,List<DraftSource> sources)
        {
            var loops=new List<List<Point2>>();
            for(var i=0;i<32;i++)
            {
                var r=EntityOption(ed,VxtLanguage.Pick("Chọn Polyline kín lỗ mở hoặc Enter nếu không có/thêm xong: ","Select closed opening polyline or Enter for none/finish: "),true);
                if(r.Status==PromptStatus.None)break;
                if(r.Status!=PromptStatus.OK)throw new Cancelled();
                if(i==32)throw Invalid("Tối đa 32 lỗ mở; Enter kết thúc hoặc chia vùng.");
                var p=(Polyline)Load(r.ObjectId,tr,space,sources);
                if(!p.Closed)throw Invalid("Lỗ mở phải kín.");
                loops.Add(PlainPolyline(p));
            }
            return loops;
        }
        private static List<PlanOpening> SelectPlanOpenings(Editor ed,IReadOnlyList<Point2> path)
        {
            var openings=new List<PlanOpening>();
            (int segment,double t) Locate(Point2 p)
            {
                var best=double.MaxValue;var seg=-1;double along=0;
                for(var i=0;i<path.Count-1;i++)
                {
                    var d=path[i+1]-path[i];var len=path[i].DistanceTo(path[i+1]);
                    if(len<=T)continue;
                    var t=((p.X-path[i].X)*d.X+(p.Y-path[i].Y)*d.Y)/len;
                    if(t<=T||t>=len-T)continue;
                    var q=path[i]+d*(t/len);var dist=p.DistanceTo(q);
                    if(dist<best){best=dist;seg=i;along=t;}
                }
                if(seg<0||best>T)throw Invalid("Chọn đúng tim một đoạn tuyến tại hai mép lỗ mở.");
                return(seg,along);
            }
            for(var i=0;i<32;i++)
            {
                var a=ed.GetPoint(new PromptPointOptions(VxtLanguage.Pick("\nĐiểm tim mép lỗ mở trên tuyến hoặc Enter xong: ","\nOpening edge on centreline or Enter to finish: ")){AllowNone=true});
                if(a.Status==PromptStatus.None)break;if(a.Status!=PromptStatus.OK)throw new Cancelled();
                if(i==32)throw Invalid("Tối đa 32 lỗ mở; Enter kết thúc hoặc chia vùng.");
                var b=ed.GetPoint(VxtLanguage.Pick("\nĐiểm tim mép đối diện: ","\nOpposite edge on centreline: "));if(b.Status!=PromptStatus.OK)throw new Cancelled();
                var first=Locate(P2(a.Value.TransformBy(ed.CurrentUserCoordinateSystem)));
                var second=Locate(P2(b.Value.TransformBy(ed.CurrentUserCoordinateSystem)));
                if(first.segment!=second.segment)throw Invalid("Lỗ mở không được vượt qua góc.");
                openings.Add(new PlanOpening(first.segment,first.t,second.t));
            }
            return openings;
        }
        private static List<Segment2> ReadSupports(Editor ed,Transaction tr,ObjectId space,List<DraftSource> sources,bool optional,string prompt,string expectedXpBlockName=null)
        {
            var result=new List<Segment2>();
            bool containsBlock=false;
            if(optional)
            {
                var question=new PromptKeywordOptions(VxtLanguage.Pick("\nKiểm tra thêm thanh đỡ ngang (tùy chọn, Enter bỏ qua)?","\nCheck additional cross-joint backing (optional, Enter skips)?")){AllowNone=true};
                var yes=VxtLanguage.Pick("Co","Yes");var no=VxtLanguage.Pick("Khong","No");
                question.Keywords.Add(yes,yes,VxtLanguage.Pick("Có","Yes"));question.Keywords.Add(no,no,VxtLanguage.Pick("Không","No"));
                question.Keywords.Default=no;
                var choice=ed.GetKeywords(question);
                if(choice.Status==PromptStatus.None||choice.Status==PromptStatus.OK&&choice.StringResult==no)return result;
                if(choice.Status!=PromptStatus.OK)throw new Cancelled();
            }
            var options=new PromptSelectionOptions{MessageForAdding="\nHNL Tool - "+prompt};
            var filter=new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,optional?"LINE,LWPOLYLINE":"LINE,LWPOLYLINE,INSERT")});
            var selection=ed.GetSelection(options,filter);
            if(selection.Status!=PromptStatus.OK)throw new Cancelled();
            if(selection.Value.Count>10000)throw Invalid("Quá nhiều nguồn XP.");
            // Window-pick commonly includes the already selected ceiling boundary/holes.
            // Their IDs remain in sources with the original role and fingerprint: they
            // are never reinterpreted as XP or reused as perpendicular backing.
            var pickIds=new DraftSourceSelection<ObjectId>(sources.Select(s=>s.Id));
            foreach(var id in selection.Value.GetObjectIds())
            {
                if(!pickIds.Accept(id))continue;
                var entity=tr.GetObject(id,OpenMode.ForRead,false) as Entity;
                if(entity==null||entity.OwnerId!=space)throw Invalid("Nguồn phải nằm trong Model Space.");
                if(entity is BlockReference br)
                {
                    if(optional)throw Invalid("Thanh đỡ nối ngang phải chọn LINE/Polyline thật.");
                    var axes=DraftExplicitXpBlockReader.Read(br,tr,expectedXpBlockName);
                    sources.Add(new DraftSource{Id=id,Fingerprint=BlockFingerprint(br,axes),ExpectedXpBlockName=axes.EffectiveName});
                    result.AddRange(axes.Segments);containsBlock=true;
                    if(result.Count>10000)throw Invalid("Quá nhiều tim XP; chia vùng.");
                    continue;
                }
                sources.Add(new DraftSource{Id=id,Fingerprint=Fingerprint(entity,tr)});
                if(entity is Line line)result.Add(new Segment2(P2(line.StartPoint),P2(line.EndPoint)));
                else
                {
                    var p=(Polyline)entity;var v=PlainPolyline(p);
                    if(p.Closed||v.Count!=2)throw Invalid("XP phải là đường tim thẳng, 2 đỉnh.");
                    result.Add(new Segment2(v[0],v[1]));
                }
            }
            if(pickIds.AlreadyCaptured>0||pickIds.DuplicateInPick>0)
                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Bỏ qua đối tượng đã chọn ở bước trước: ","\nHNL Tool - Skipped previously captured objects: ")+
                    pickIds.AlreadyCaptured+VxtLanguage.Pick("; trùng trong lượt chọn: ","; duplicate in selection: ")+pickIds.DuplicateInPick+
                    VxtLanguage.Pick(". Không tính lại nguồn.",". Sources are not counted twice."));
            if(optional&&result.Count==0)
                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Không có thanh đỡ ngang mới; không dùng lại XP làm thanh đỡ.","\nHNL Tool - No new cross-joint backing; furring axes are not reused as backing."));
            return containsBlock?ExplicitSupportAxisSet.Validate(result).ToList():result;
        }
        private static InvalidOperationException Invalid(string reason)=>new InvalidOperationException(reason);
    }
}
