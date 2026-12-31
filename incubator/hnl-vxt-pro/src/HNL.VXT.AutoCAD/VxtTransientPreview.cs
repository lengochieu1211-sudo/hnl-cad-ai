using HNL.VXT.UI.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;

namespace HNL.VXT.AutoCAD
{
    /// <summary>
    /// Lightweight WYSIWYG geometry renderer. Preview and Create consume the exact same
    /// Core plan, but Preview deliberately draws XC/XP as lines and Ty as one circle each
    /// instead of instantiating hundreds of dynamic BlockReferences. This keeps large
    /// 300-500+ m2 ceilings responsive and avoids release-specific transient dynamic-block
    /// stretch issues that could visually collapse many XC members into one.
    /// </summary>
    internal sealed class VxtTransientPreview
    {
        private sealed class RetiredDrawable
        {
            public RetiredDrawable(Drawable drawable, DateTime retiredUtc)
            {
                Drawable = drawable;
                RetiredUtc = retiredUtc;
            }

            public Drawable Drawable { get; }
            public DateTime RetiredUtc { get; }
        }

        public static VxtTransientPreview Instance { get; } = new VxtTransientPreview();

        private readonly List<Drawable> _drawables = new List<Drawable>();
        // Selection feedback is intentionally independent of solver Preview and its load shedding.
        // One transient polyline per outline; source objects and AutoCAD selection variables stay untouched.
        private readonly List<Drawable> _selectionDrawables = new List<Drawable>();
        private const int SelectionSubDrawingMode = 192;
        private const int SelectionContourLimit = 256;
        private const int SelectionVertexLimit = 100000;
        private readonly List<RetiredDrawable> _retiredDrawables = new List<RetiredDrawable>();
        private readonly List<Drawable> _documentTransitionQuarantine = new List<Drawable>();
        private readonly IntegerCollection _viewports = new IntegerCollection();
        private const int SubDrawingMode = 190;
        private const int FullPreviewDrawableLimit = 3000;
        private static readonly TimeSpan RetiredDrawableGrace = TimeSpan.FromSeconds(15.0);
        private bool _isMutating;
        private bool _clearRequested;
        private bool _abandonRequested;
        private bool _largePreviewNoticeShown;

        internal int TrackedDrawableCount => _drawables.Count + _selectionDrawables.Count;
        internal int RetiredDrawableCount => _retiredDrawables.Count;
        internal int TransitionQuarantineCount => _documentTransitionQuarantine.Count;
        internal long LastPreviewDurationMs { get; private set; } = -1;
        internal VxtFinalPlanMetrics LastPlanMetrics { get; private set; }
        internal VxtPreviewRenderDecision LastRenderDecision { get; private set; }
        internal int LastExpectedDrawableCount { get; private set; }
        internal int LastActualDrawableCount { get; private set; }
        internal int LastRenderedDimensionCount { get; private set; }
        internal string LastManualDimensionFingerprint { get; private set; }
        internal HcfDimStyles.PreviewStamp DimStyleStamp {get;private set;}
        private void ResetDimStyleStamp(){DimStyleStamp?.Dispose();DimStyleStamp=null;}

        public void Refresh()
            => Refresh(writeConstraintSummary: true);

        internal void Refresh(bool writeConstraintSummary)
        {
            if (_isMutating)
            {
                _clearRequested = true;
                return;
            }

            _isMutating = true;
            var previewWatch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                LastPlanMetrics = null;
                LastRenderDecision = null;
                LastExpectedDrawableCount = 0;
                LastActualDrawableCount = 0;
                LastRenderedDimensionCount = 0;
                LastManualDimensionFingerprint = null;
                ResetDimStyleStamp();

                // AutoCAD may release erased transient graphics asynchronously. Do not destroy the
                // managed/native wrapper immediately after EraseTransient reports success. A short
                // quarantine avoids a use-after-free during the next native redraw/paste/zoom.
                DrainRetiredDrawables();
                ClearCore();

                // If AutoCAD could not detach an older transient, keep its managed wrapper alive.
                // Disposing a drawable while the graphics system still references it can leave a
                // native dangling pointer and later crash during pan/zoom/redraw. Do not overlay a
                // new preview until the old graphics have actually been erased.
                if (_drawables.Count > 0)
                {
                    VxtSession.Current.ViewModel?.SetPreviewError(
                        "Preview cũ chưa giải phóng an toàn; HNL Tool đã hoãn vẽ lại để bảo vệ AutoCAD.");
                    return;
                }

                var session = VxtSession.Current;
                var manualDimOnly = !session.HasBoundary &&
                    HNL.VXT.Core.Layout.VxtWorkflowEligibility.IsManualDimensionOnlyStart(session.Settings);
                if (!session.HasBoundary && !manualDimOnly)
                {
                    ClearSelectionCore();
                    return;
                }
                if (manualDimOnly && session.ManualMainIds.Length +
                    session.ManualFurringIds.Length + session.ManualHangerIds.Length == 0) return;

                var doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                if (session.HasBoundary && _selectionDrawables.Count == 0)
                    ShowBoundarySelectionCore(doc.Database, session.Boundaries, session.BoundaryHoleGroups);

                try
                {
                    var settings = session.Settings;
                    var db = doc.Database;
                    VxtPreviewPlan plan;
                    VxtPreviewRenderDecision renderDecision = null;
                    string previewNotice = null;

                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        if (manualDimOnly)
                        {
                            plan = new VxtPreviewPlan();
                            plan.Dimensions.AddRange(
                                VxtManualExistingEngine.BuildBoundaryFreeDimensions(session, settings, tr));
                            if (plan.Dimensions.Count == 0)
                            {
                                session.ViewModel?.SetPreviewError("Không đủ tim XC/XP/Ty hợp lệ để DIM.");
                                return;
                            }
                        }
                        else
                        {
                            var context = VxtLayoutContextFactory.Build(session, tr, settings);
                            plan = VxtMultiBoundaryPlanBuilder.Build(session.Boundaries, settings, context);
                        }

                        var layerTable = tr.GetObject(db.LayerTableId, OpenMode.ForRead) as LayerTable;
                        var linetypeTable = tr.GetObject(db.LinetypeTableId, OpenMode.ForRead) as LinetypeTable;
                        var dimStyleTable = tr.GetObject(db.DimStyleTableId, OpenMode.ForRead) as DimStyleTable;

                        // Load shedding must count only drawables that this renderer really creates.
                        // PreviewLineKind.Hanger contains two internal cross-lines per Ty, but those
                        // lines are never rendered because Ty uses one lightweight Circle marker.
                        // Counting the hidden cross-lines made large ceilings enter XC/XP-only mode
                        // too early and caused Dim to disappear even though Create still had Dim.
                        renderDecision = VxtPreviewLoadSheddingPolicy.Evaluate(
                            plan, settings, FullPreviewDrawableLimit);

                        // Overlay load shedding cannot reduce XC/XP themselves. A plan with
                        // more structural drawables than the budget would still create every
                        // native Line and can stall AutoCAD. Keep the complete Core plan,
                        // stats, and Create untouched, but skip only this oversized Preview.
                        if (renderDecision.StructuralDrawableCount > FullPreviewDrawableLimit)
                        {
                            var safeMetrics = VxtFinalPlanMetrics.FromPlan(plan);
                            LastPlanMetrics = safeMetrics;
                            LastRenderDecision = renderDecision;
                            session.ViewModel?.SetPreviewActualStats(safeMetrics);
                            session.ViewModel?.SetConstraintDiagnostics(plan.Diagnostics);
                            var notice = "Preview quá nặng: " +
                                renderDecision.StructuralDrawableCount +
                                " thanh XC/XP. Chọn ít vùng; lệnh Tạo vẫn tính đủ.";
                            session.ViewModel?.SetPreviewError(notice);
                            if (!_largePreviewNoticeShown)
                                doc.Editor.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Trần chìm: ", "\nHNL Tool - Concealed ceiling: ") + VxtLanguage.Status(notice));
                            _largePreviewNoticeShown = true;
                            return;
                        }

                        // Keep configured settings unchanged for non-block geometry and presets.
                        var renderSettings=settings.Clone();
                        void UseSample(string role,string name,Action<string> apply)
                        {
                            var id=VxtCadResources.ResolveNamedBlockSourceLayer(db,tr,session,role,name);
                            if(!id.IsNull)apply(((LayerTableRecord)tr.GetObject(id,OpenMode.ForRead)).Name);
                        }
                        if(settings.DrawMain&&settings.UseDynamicMainBlock&&plan.Lines.Any(x=>x.Kind==PreviewLineKind.Main))UseSample("Main",settings.MainBlockName,
                            n=>{renderSettings.MainLayer=n;renderSettings.MainColorIndex=256;renderSettings.MainLinetype="ByLayer";renderSettings.MainLineweight="-1";});
                        if(settings.DrawFurring&&settings.UseDynamicFurringBlock&&plan.Lines.Any(x=>x.Kind==PreviewLineKind.Furring))UseSample("Furring",settings.FurringBlockName,
                            n=>{renderSettings.FurringLayer=n;renderSettings.FurringColorIndex=256;renderSettings.FurringLinetype="ByLayer";renderSettings.FurringLineweight="-1";});
                        if(settings.DrawHangers&&plan.HangerPoints.Count>0)UseSample("Hanger",settings.HangerBlockName,
                            n=>{renderSettings.HangerLayer=n;renderSettings.HangerColorIndex=256;renderSettings.HangerLinetype="ByLayer";renderSettings.HangerLineweight="-1";});
                        RenderStructuralLines(plan, renderSettings, db, layerTable, linetypeTable);

                        // Dim is the highest-priority overlay after XC/XP. Render it before Ty/guides
                        // so a large hanger population cannot unnecessarily hide WYSIWYG dimensions.
                        if (renderDecision.RenderDimensions)
                            RenderDimensions(plan, settings, db, dimStyleTable, layerTable, linetypeTable);
                        if (renderDecision.RenderHangers)
                            RenderHangers(plan, renderSettings, db, layerTable, linetypeTable);
                        if (renderDecision.RenderGuides)
                            RenderGuides(plan, db);

                        if (!renderDecision.IsReduced)
                        {
                            _largePreviewNoticeShown = false;
                        }
                        else
                        {
                            var dimensionsRequested = settings.AutoDimension && plan.Dimensions.Count > 0;
                            if (dimensionsRequested && renderDecision.RenderDimensions)
                            {
                                previewNotice =
                                    "Bản vẽ lớn: HNL Tool vẫn hiển thị XC/XP + Dim; tạm ẩn Ty và đường hướng Preview để bảo vệ AutoCAD.";
                            }
                            else if (dimensionsRequested)
                            {
                                previewNotice =
                                    "Bản vẽ rất lớn: HNL Tool tạm ẩn Ty/Dim/đường hướng Preview để bảo vệ AutoCAD. Dim vẫn được tính đầy đủ và sẽ tạo thật.";
                            }
                            else
                            {
                                previewNotice =
                                    "Bản vẽ lớn: HNL Tool tạm ẩn Ty và đường hướng Preview để bảo vệ AutoCAD.";
                            }

                            if (!_largePreviewNoticeShown)
                            {
                                _largePreviewNoticeShown = true;
                                doc.Editor.WriteMessage("\nHNL Tool - HCF Preview: " + VxtLanguage.Status(previewNotice));
                            }
                        }

                        if(VxtCadResources.NeedsDimensionResources(settings)&&HcfDimStyleChoice.IsCreate(settings.DimensionStyle))
                            DimStyleStamp=new HcfDimStyles.PreviewStamp(db,settings.DimensionStyle,HcfDimStyles.Resolve(db,tr,settings.DimensionStyle,false));

                        // Preview is a strict read-only DB operation. Disposing an uncommitted read
                        // transaction guarantees no helper can accidentally persist drawing changes.
                    }

                    // Measure the exact final post-processed geometry shared with Create. Do not use
                    // builder bookkeeping counters here because concave split/merge and MEP finalizers
                    // may change the actual entity set after those counters were first populated.
                    var metrics = VxtFinalPlanMetrics.FromPlan(plan);
                    LastPlanMetrics = metrics;
                    LastRenderDecision = renderDecision;
                    LastExpectedDrawableCount = renderDecision == null
                        ? 0
                        : renderDecision.StructuralDrawableCount +
                          (renderDecision.RenderHangers ? renderDecision.HangerDrawableCount : 0) +
                          (renderDecision.RenderDimensions ? renderDecision.DimensionDrawableCount : 0) +
                          (renderDecision.RenderGuides ? renderDecision.GuideDrawableCount : 0);
                    LastActualDrawableCount = _drawables.Count;
                    LastRenderedDimensionCount = _drawables.Count(x => x is RotatedDimension);
                    if (manualDimOnly && LastRenderedDimensionCount == plan.Dimensions.Count)
                        LastManualDimensionFingerprint =
                            VxtManualExistingEngine.DimensionFingerprint(plan.Dimensions);

                    session.ViewModel?.SetPreviewActualStats(metrics);
                    session.ViewModel?.SetConstraintDiagnostics(plan.Diagnostics);

                    if (writeConstraintSummary && plan.Diagnostics.Any(x => x != null))
                    {
                        var constraintSummary = VxtConstraintReport.FormatSummary(plan.Diagnostics);
                        doc.Editor.WriteMessage(
                            "\nHNL Tool - HCF: Kiểm tra bố trí • " +
                            constraintSummary +
                            ". Mở HCF để xem chi tiết và bấm Mxx.");
                    }

                    if (!string.IsNullOrWhiteSpace(previewNotice))
                        session.ViewModel?.SetPreviewError(previewNotice);
                }
                catch (System.Exception ex)
                {
                    ResetDimStyleStamp();
                    session.ViewModel?.SetPreviewError(ex.Message);
                    doc.Editor.WriteMessage("\nHNL Tool - HCF Preview: " + VxtLanguage.Status(ex.Message));
                }
            }
            finally
            {
                previewWatch.Stop();
                LastPreviewDurationMs = previewWatch.ElapsedMilliseconds;
                _isMutating = false;
                if (_abandonRequested)
                {
                    _abandonRequested = false;
                    AbandonForDocumentTransition();
                }
                else if (_clearRequested)
                {
                    _clearRequested = false;
                    Clear();
                }
            }
        }

        internal bool DraftPlanActive { get; private set; }

        internal void ShowDraft(HNL.VXT.Core.Drafting.DraftPlan plan,
            HNL.VXT.Core.Drafting.DraftSettings settings,
            Autodesk.AutoCAD.ApplicationServices.Document document,Transaction tr,ObjectId resolvedDimStyle,
            Dictionary<HNL.VXT.Core.Drafting.DraftPath,List<Entity>> dynamicPreview=null)
        {
            if(_isMutating)throw new InvalidOperationException("Preview đang cập nhật; chưa thể vẽ tấm/vách.");
            if(document==null||!ReferenceEquals(document,Application.DocumentManager.MdiActiveDocument))
                throw new InvalidOperationException("Đã đổi bản vẽ; chọn lại nguồn.");
            Clear();
            if (_drawables.Count != 0 || _selectionDrawables.Count != 0)
                throw new InvalidOperationException("Preview trước chưa giải phóng.");
            var db=document.Database;
            _isMutating=true;
            try
            {
                void CheckContext()
                {
                    if(_abandonRequested||_clearRequested||!ReferenceEquals(document,Application.DocumentManager.MdiActiveDocument))
                        throw new InvalidOperationException("Preview đã hủy hoặc đổi bản vẽ.");
                }
                var table=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
                var ltypes=(LinetypeTable)tr.GetObject(db.LinetypeTableId,OpenMode.ForRead);
                var byLayer=ltypes["ByLayer"];var continuous=ltypes["Continuous"];
                void Style(Entity entity,string name,short color)
                {
                    var layer=table.Has(name)?table[name]:ObjectId.Null;
                    DraftCadRuntime.ApplyDraftStyle(entity,layer,layer.IsNull?continuous:byLayer,color);
                }
                var expected=plan.Dimensions.Count;
                foreach(var path in plan.Paths)
                {
                    CheckContext();
                    if(dynamicPreview!=null&&dynamicPreview.TryGetValue(path,out var shapes))
                    {
                        for(int i=0;i<shapes.Count;i++)
                        {
                            CheckContext();
                            var shape=shapes[i];shapes[i]=null; // ownership transferred
                            // Exploded preview primitives already carry their evaluated block layer/style.
                            // Do not overwrite them with the configured non-block output layer.
                            AddDrawable(shape);expected++;
                        }
                        continue;
                    }
                    var entity=DraftCadRuntime.PathEntity(path,db);expected++;
                    try{Style(entity,settings.Layer(path.OutputKind,path.LayerIndex,path.FrameRow),DraftCadRuntime.ColorIndex(path.OutputKind));}
                    catch{DisposeDrawable(entity);throw;}
                    // AddDrawable takes ownership or disposes on failure.
                    AddDrawable(entity);
                }
                foreach(var item in plan.Dimensions)
                {
                    CheckContext();
                    var dim=DraftCadRuntime.DimensionEntity(item,db,resolvedDimStyle);
                    try{Style(dim,settings.Layer(HNL.VXT.Core.Drafting.DraftKind.Dimension,0,item.FrameRow),151);dim.GenerateLayout();}
                    catch{DisposeDrawable(dim);throw;}
                    AddDrawable(dim);
                }
                CheckContext();
                DraftPlanActive=_drawables.Count==expected;
            }
            finally
            {
                // Reuse the regular renderer's native ownership/quarantine contract.
                // A document callback never erases native graphics while AddTransient
                // is executing; complete the deferred action after releasing mutation.
                _isMutating=false;
                if(_abandonRequested)
                {
                    _abandonRequested=false;
                    AbandonForDocumentTransition();
                }
                else if(_clearRequested)
                {
                    _clearRequested=false;
                    Clear();
                }
            }
        }

        private void InvalidateDraftVisual()
        {
            if(!DraftPlanActive)return;
            DraftPlanActive=false;
            var session=VxtSession.Current;
            bool wasCached=session.DraftCache!=null;
            session.DraftCache=null;
            if(wasCached&&!session.DraftGate.HasActiveRequest)
            {
                session.ViewModel?.WallDraft?.SetStatus("Xem trước đã bị thay thế/ẩn. Chọn và xem trước lại.",false);
                session.ViewModel?.CeilingDraft?.SetStatus("Xem trước đã bị thay thế/ẩn. Chọn và xem trước lại.",false);
            }
        }

        public void Clear()
        {
            ResetDimStyleStamp();
            InvalidateDraftVisual();
            if (_isMutating)
            {
                _clearRequested = true;
                return;
            }

            _isMutating = true;
            try
            {
                DrainRetiredDrawables();
                ClearSelectionCore();
                ClearCore();
                LastPlanMetrics = null;
                LastRenderDecision = null;
                LastExpectedDrawableCount = 0;
                LastActualDrawableCount = 0;
                LastRenderedDimensionCount = 0;
                LastManualDimensionFingerprint = null;
            }
            finally
            {
                _isMutating = false;
                if (_abandonRequested)
                {
                    _abandonRequested = false;
                    AbandonForDocumentTransition();
                }
            }
        }

        /// <summary>
        /// DocumentActivated/DocumentToBeDestroyed are native document-transition callbacks.
        /// Never call TransientManager from those callbacks. Keep every wrapper alive and let
        /// AutoCAD tear down the old viewport/document graphics on its own.
        /// </summary>
        internal void AbandonForDocumentTransition()
        {
            ResetDimStyleStamp();
            DraftPlanActive=false;
            if (_isMutating)
            {
                _abandonRequested = true;
                return;
            }

            if (_drawables.Count > 0)
            {
                _documentTransitionQuarantine.AddRange(_drawables);
                _drawables.Clear();
            }

            if (_selectionDrawables.Count > 0)
            {
                _documentTransitionQuarantine.AddRange(_selectionDrawables);
                _selectionDrawables.Clear();
            }
            _clearRequested = false;
        }

        internal void ShowBoundarySelection(Autodesk.AutoCAD.ApplicationServices.Document document, IReadOnlyList<Boundary2> boundaries,
            IReadOnlyList<List<Boundary2>> holeGroups)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            // Use Document identity just like VxtSession. AutoCAD can return
            // distinct managed Database wrappers for the same native drawing.
            if (_isMutating || doc == null || !ReferenceEquals(doc, document)) return;
            var db = doc.Database;
            _isMutating = true;
            try
            {
                DrainRetiredDrawables();
                ClearSelectionCore();
                if (_selectionDrawables.Count == 0)
                    ShowBoundarySelectionCore(db, boundaries, holeGroups);
                else
                    doc.Editor.WriteMessage("\nHNL Tool - HCF: Chưa xóa được dấu chọn cũ; không hiển thị chồng dấu chọn mới.");
                try { doc.Editor.UpdateScreen(); } catch { }
            }
            finally
            {
                _isMutating = false;
                if (_abandonRequested)
                {
                    _abandonRequested = false;
                    AbandonForDocumentTransition();
                }
                else if (_clearRequested)
                {
                    _clearRequested = false;
                    Clear();
                }
            }
        }

        private void ShowBoundarySelectionCore(Database db, IReadOnlyList<Boundary2> boundaries,
            IReadOnlyList<List<Boundary2>> holeGroups)
        {
            if (db == null || boundaries == null) return;
            var vertices = 0;
            try
            {
                for (var i = 0; i < boundaries.Count; i++)
                {
                    if (!TryAddOutline(db, boundaries[i], ref vertices)) break;
                    if (holeGroups == null || i >= holeGroups.Count || holeGroups[i] == null) continue;
                    foreach (var hole in holeGroups[i])
                        if (!TryAddOutline(db, hole, ref vertices)) break;
                }
            }
            catch
            {
                // Selection feedback is advisory. Never invalidate accepted geometry or fail Create.
            }
        }

        private bool TryAddOutline(Database db, Boundary2 boundary, ref int vertices)
        {
            if (boundary == null) return true;
            if (_selectionDrawables.Count >= SelectionContourLimit ||
                vertices + boundary.Vertices.Count > SelectionVertexLimit) return false;
            var line = new Autodesk.AutoCAD.DatabaseServices.Polyline(boundary.Vertices.Count);
            try
            {
                line.SetDatabaseDefaults(db);
                for (var i = 0; i < boundary.Vertices.Count; i++)
                {
                    var p = boundary.Vertices[i];
                    line.AddVertexAt(i, new Point2d(p.X, p.Y), 0.0, 0.0, 0.0);
                }
                line.Closed = true;
                line.Color = Color.FromRgb(255, 153, 0);
                line.LineWeight = LineWeight.LineWeight050;
            }
            catch { DisposeDrawable(line); throw; }

            bool added;
            try
            {
                added = TransientManager.CurrentTransientManager.AddTransient(
                    line, TransientDrawingMode.DirectShortTerm, SelectionSubDrawingMode, _viewports);
            }
            catch { DisposeDrawable(line); throw; }
            if (!added) { DisposeDrawable(line); return false; }
            _selectionDrawables.Add(line);
            vertices += boundary.Vertices.Count;
            return true;
        }

        private void ClearSelectionCore()
        {
            if (_selectionDrawables.Count == 0) return;
            var survivors = new List<Drawable>();
            foreach (var drawable in _selectionDrawables)
            {
                bool erased;
                try { erased = TransientManager.CurrentTransientManager.EraseTransient(drawable, _viewports); }
                catch { erased = false; }
                if (erased) RetireDrawable(drawable);
                else survivors.Add(drawable);
            }
            _selectionDrawables.Clear();
            _selectionDrawables.AddRange(survivors);
        }

        private void ClearCore()
        {
            InvalidateDraftVisual();
            if (_drawables.Count == 0) return;

            var manager = TransientManager.CurrentTransientManager;
            var allErased = false;
            try
            {
                allErased = manager.EraseTransients(
                    TransientDrawingMode.DirectShortTerm, SubDrawingMode, _viewports);
            }
            catch
            {
                allErased = false;
            }

            if (allErased)
            {
                foreach (var drawable in _drawables) RetireDrawable(drawable);
                _drawables.Clear();
                return;
            }

            // Bulk erase can fail during a viewport/document state transition. Retry each drawable
            // individually. Successful erases enter a grace-period quarantine instead of being
            // disposed immediately; failed erases remain strongly referenced as active survivors.
            var survivors = new List<Drawable>();
            foreach (var drawable in _drawables)
            {
                var erased = false;
                try { erased = manager.EraseTransient(drawable, _viewports); }
                catch { erased = false; }

                if (erased) RetireDrawable(drawable);
                else survivors.Add(drawable);
            }

            _drawables.Clear();
            _drawables.AddRange(survivors);
        }

        private void RetireDrawable(Drawable drawable)
        {
            if (drawable == null) return;
            _retiredDrawables.Add(new RetiredDrawable(drawable, DateTime.UtcNow));
        }

        private void DrainRetiredDrawables()
        {
            if (_retiredDrawables.Count == 0) return;
            var cutoff = DateTime.UtcNow - RetiredDrawableGrace;

            for (var i = _retiredDrawables.Count - 1; i >= 0; i--)
            {
                var retired = _retiredDrawables[i];
                if (retired.RetiredUtc > cutoff) continue;
                DisposeDrawable(retired.Drawable);
                _retiredDrawables.RemoveAt(i);
            }
        }

        private void RenderStructuralLines(
            VxtPreviewPlan plan,
            VxtSettings settings,
            Database db,
            LayerTable layerTable,
            LinetypeTable linetypeTable)
        {
            foreach (var item in plan.Lines)
            {
                if (item.Kind == PreviewLineKind.Main)
                {
                    AddStyledLine(item, settings.MainLayer, settings.MainColorIndex,
                        settings.MainLinetype, settings.MainLineweight, db, layerTable, linetypeTable);
                }
                else if (item.Kind == PreviewLineKind.Furring)
                {
                    AddStyledLine(item, settings.FurringLayer, settings.FurringColorIndex,
                        settings.FurringLinetype, settings.FurringLineweight, db, layerTable, linetypeTable);
                }
            }
        }

        private void RenderHangers(
            VxtPreviewPlan plan,
            VxtSettings settings,
            Database db,
            LayerTable layerTable,
            LinetypeTable linetypeTable)
        {
            if (!settings.DrawHangers) return;

            // One lightweight marker per Ty. Using the actual Ty Block in transient preview
            // created hundreds of dynamic block evaluations on large ceilings and was the
            // biggest source of palette lag. Create still inserts the exact selected Ty Block.
            foreach (var point in plan.HangerPoints)
            {
                var marker = new Circle(ToPoint3d(point), Vector3d.ZAxis, 38.0);
                marker.SetDatabaseDefaults(db);
                ApplyAppearance(marker, settings.HangerLayer, settings.HangerColorIndex,
                    settings.HangerLinetype, settings.HangerLineweight, layerTable, linetypeTable);
                AddDrawable(marker);
            }
        }

        private void RenderDimensions(
            VxtPreviewPlan plan,
            VxtSettings settings,
            Database db,
            DimStyleTable dimStyleTable,
            LayerTable layerTable,
            LinetypeTable linetypeTable)
        {
            if (!settings.AutoDimension || plan.Dimensions.Count == 0) return;
            var dimStyleId = ResolveDimStyle(settings.DimensionStyle, db, dimStyleTable);

            foreach (var item in plan.Dimensions)
            {
                var dim = new RotatedDimension(
                    item.RotationRadians,
                    ToPoint3d(item.ExtensionPoint1),
                    ToPoint3d(item.ExtensionPoint2),
                    ToPoint3d(item.DimensionLinePoint),
                    string.Empty,
                    dimStyleId);
                dim.SetDatabaseDefaults(db);
                dim.DimensionStyle=dimStyleId;
                ApplyAppearance(dim, settings.DimensionLayer, settings.DimensionColorIndex,
                    settings.DimensionLinetype, settings.DimensionLineweight, layerTable, linetypeTable);

                // A transient Dimension is not database-resident, so AutoCAD does not get the
                // normal close/post-to-database opportunity that generates its display geometry.
                // GenerateLayout builds that geometry in memory and is explicitly supported for
                // non-resident dimensions. This keeps Preview Dim visually consistent with Create.
                try { dim.GenerateLayout(); }
                catch
                {
                    DisposeDrawable(dim);
                    throw;
                }

                AddDrawable(dim);
            }
        }

        private void RenderGuides(VxtPreviewPlan plan, Database db)
        {
            foreach (var item in plan.Lines)
            {
                if (item.Kind == PreviewLineKind.Main || item.Kind == PreviewLineKind.Furring || item.Kind == PreviewLineKind.Hanger)
                    continue;
                AddGuideLine(item, db);
            }
            foreach (var text in plan.Texts) AddGuideText(text, db);
        }

        /// <summary>
        /// Backward-compatible entry point used by older Create code paths. New Create paths
        /// call VxtDynamicBlockAdapter with the effective block name so the selected property
        /// can be cached and Array/Spacing properties are never modified.
        /// </summary>
        internal static void TryApplyDynamicLength(BlockReference br, double length)
        {
            VxtDynamicBlockAdapter.ApplyMemberLength(br, string.Empty, length);
        }

        internal static bool ShouldSkipDynamicProperty(string name)
            => HNL.VXT.Core.Layout.DynamicBlockPropertyPolicy.IsRisky(name);

        private void AddStyledLine(
            PreviewLine item,
            string layerName,
            short colorIndex,
            string linetypeName,
            string lineweightText,
            Database db,
            LayerTable layerTable,
            LinetypeTable linetypeTable)
        {
            var line = new Line(ToPoint3d(item.A), ToPoint3d(item.B));
            line.SetDatabaseDefaults(db);
            ApplyAppearance(line, layerName, colorIndex, linetypeName, lineweightText, layerTable, linetypeTable);
            AddDrawable(line);
        }

        private void AddGuideLine(PreviewLine item, Database db)
        {
            var line = new Line(ToPoint3d(item.A), ToPoint3d(item.B));
            line.SetDatabaseDefaults(db);
            line.Color = Color.FromColorIndex(ColorMethod.ByAci, GuideColorIndex(item.Kind));
            AddDrawable(line);
        }

        private void AddGuideText(PreviewText item, Database db)
        {
            var boundary = VxtSession.Current.Boundary;
            if (boundary == null) return;
            var bounds = boundary.GetBounds();
            var diag = bounds.Min.DistanceTo(bounds.Max);
            var text = new DBText
            {
                Position = ToPoint3d(item.Position),
                Height = Math.Max(60.0, Math.Min(180.0, diag * 0.015)),
                TextString = VxtLanguage.Status(item.Text),
                Rotation = item.RotationRadians,
                Color = Color.FromColorIndex(ColorMethod.ByAci, GuideColorIndex(item.Kind))
            };
            text.SetDatabaseDefaults(db);
            AddDrawable(text);
        }

        internal static void ApplyAppearance(
            Entity entity,
            string layerName,
            short colorIndex,
            string linetypeName,
            string lineweightText,
            LayerTable layerTable,
            LinetypeTable linetypeTable)
        {
            if (layerTable != null && !string.IsNullOrWhiteSpace(layerName) && layerTable.Has(layerName))
                try { entity.LayerId = layerTable[layerName]; } catch { }

            if (colorIndex >= 0 && colorIndex <= 256)
                try { entity.Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex); } catch { }

            if (linetypeTable != null && !string.IsNullOrWhiteSpace(linetypeName) && linetypeTable.Has(linetypeName))
                try { entity.LinetypeId = linetypeTable[linetypeName]; } catch { }

            short lineweight;
            if (short.TryParse(lineweightText, out lineweight))
                try { entity.LineWeight = (LineWeight)lineweight; } catch { }
        }

        internal static ObjectId ResolveDimStyle(string dimStyleName, Database db, DimStyleTable dimStyleTable)
            => HcfDimStyles.Resolve(db,db.TransactionManager.TopTransaction,dimStyleName,false);

        private void AddDrawable(Drawable drawable)
        {
            if (drawable == null) return;

            var added = false;
            try
            {
                added = TransientManager.CurrentTransientManager.AddTransient(
                    drawable, TransientDrawingMode.DirectShortTerm, SubDrawingMode, _viewports);
            }
            catch
            {
                // AddTransient threw before AutoCAD accepted ownership, so immediate disposal is safe.
                DisposeDrawable(drawable);
                throw;
            }

            if (!added)
            {
                // AutoCAD explicitly rejected the drawable and therefore does not retain it.
                DisposeDrawable(drawable);
                throw new InvalidOperationException("AutoCAD từ chối thêm đối tượng Preview transient.");
            }

            _drawables.Add(drawable);
        }

        internal int RunLifecycleProbe(Database db, int cycles)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            if (cycles < 1) throw new ArgumentOutOfRangeException(nameof(cycles));

            Clear();
            if (_drawables.Count != 0)
                throw new InvalidOperationException("Không thể giải phóng Preview cũ trước Soak QA.");

            for (var i = 0; i < cycles; i++)
            {
                var x = i * 0.01;
                var line = new Line(new Point3d(x, 0.0, 0.0), new Point3d(x + 10.0, 10.0, 0.0));
                line.SetDatabaseDefaults(db);
                AddDrawable(line);

                var circle = new Circle(new Point3d(x + 5.0, 5.0, 0.0), Vector3d.ZAxis, 2.0);
                circle.SetDatabaseDefaults(db);
                AddDrawable(circle);

                var text = new DBText
                {
                    Position = new Point3d(x, 12.0, 0.0),
                    Height = 1.0,
                    TextString = "HNL"
                };
                text.SetDatabaseDefaults(db);
                AddDrawable(text);

                // Exercise the exact non-database-resident Dim path used by live Preview.
                // GenerateLayout creates in-memory dimension geometry before AddTransient.
                var dimension = new RotatedDimension(
                    0.0,
                    new Point3d(x, 20.0, 0.0),
                    new Point3d(x + 10.0, 20.0, 0.0),
                    new Point3d(x + 5.0, 25.0, 0.0),
                    string.Empty,
                    db.Dimstyle);
                dimension.SetDatabaseDefaults(db);
                try { dimension.GenerateLayout(); }
                catch
                {
                    DisposeDrawable(dimension);
                    throw;
                }
                AddDrawable(dimension);

                if (_drawables.Count != 4)
                    throw new InvalidOperationException("Soak QA sai số drawable sau AddTransient.");

                Clear();
                if (_drawables.Count != 0)
                    throw new InvalidOperationException(
                        "Soak QA còn " + _drawables.Count + " transient chưa Erase an toàn ở vòng " + (i + 1) + ".");
            }

            return cycles;
        }

        private static void DisposeDrawable(Drawable drawable)
        {
            if (drawable is IDisposable disposable)
            {
                try { disposable.Dispose(); } catch { }
            }
        }

        private static Point3d ToPoint3d(Point2 point) => new Point3d(point.X, point.Y, 0.0);

        private static short GuideColorIndex(PreviewLineKind kind)
        {
            switch (kind)
            {
                case PreviewLineKind.Direction: return 5;
                case PreviewLineKind.Avoidance: return 1;
                case PreviewLineKind.Boundary: return 8;
                default: return 8;
            }
        }
    }
}
