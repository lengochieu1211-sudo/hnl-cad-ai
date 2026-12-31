using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;

using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.AutoCAD
{
    public sealed class VxtCommands
    {
        // Called only by the HCF entry point; intentionally not a separate AutoCAD command.
        public void ShowPalette() => VxtPaletteService.Show();

        [CommandMethod("HNLVXTFOCUSBOUNDARY", CommandFlags.Modal)]
        public void FocusBoundaryDiagnostic()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var session = VxtSession.Current;
            var index = session.PendingBoundaryHighlightIndex;
            session.PendingBoundaryHighlightIndex = -1;

            if (index < 0 || index >= session.BoundaryIds.Count)
            {
                doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Không tìm thấy mảng Mxx cần highlight.");
                return;
            }

            var id = session.BoundaryIds[index];
            if (id.IsNull)
            {
                doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: M" +
                    (index + 1).ToString("00") +
                    " được tạo bằng Chọn điểm nên không có Polyline nguồn để highlight.");
                return;
            }
            if (!id.IsValid || id.IsErased)
            {
                doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Polyline của M" +
                    (index + 1).ToString("00") + " không còn hợp lệ trong DWG.");
                return;
            }

            string handle = string.Empty;
            try
            {
                using (var tr = doc.TransactionManager.StartOpenCloseTransaction())
                {
                    var entity = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                    if (entity != null) handle = entity.Handle.ToString();
                    tr.Commit();
                }

                doc.Editor.SetImpliedSelection(new ObjectId[0]);
                doc.Editor.SetImpliedSelection(new[] { id });
                TryHighlight(doc, id, true);
                doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: M" +
                    (index + 1).ToString("00") + " -> Polyline Handle " +
                    (string.IsNullOrWhiteSpace(handle) ? "N/A" : handle) + ".");
            }
            catch (System.Exception ex)
            {
                doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Không highlight được M" +
                    (index + 1).ToString("00") + ": " + ex.Message);
            }
        }

        [CommandMethod("VXTCREATE", CommandFlags.Modal)]
        public void Create()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var session = VxtSession.Current;
            if (!session.HasBoundary)
            {
                doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Chưa chọn biên trần.");
                return;
            }

            // Manual rectangle mode already records XP start side for every region exactly
            // when the rectangle is defined, like V6.7.4. Do not ask it a second time here.
            if (session.Settings.AskDirectionEachRegion &&
                session.Settings.MainDirection != MainDirectionMode.RectangleRegions)
            {
                if (!PromptFurringStartSides(doc.Editor, session)) return;
                VxtTransientPreview.Instance.Refresh();
            }

            VxtCreateEngine.Execute();
        }

        [CommandMethod("VXTSELECTBOUNDARY", CommandFlags.Modal)]
        public void SelectBoundary()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var options = new PromptSelectionOptions
            {
                MessageForAdding = VxtLanguage.Pick("\nHNL Tool - HCF: Quét chọn Polyline/Circle/Spline kín/MLINE kín làm biên trần: ", "\nHNL Tool - HCF: Select closed polyline/circle/spline/MLINE ceiling boundaries: "),
                MessageForRemoval = VxtLanguage.Pick("\nHNL Tool - HCF: Bỏ đối tượng khỏi tập chọn: ", "\nHNL Tool - HCF: Remove object from selection: ")
            };
            var filter = new SelectionFilter(new[]
            {
                new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE,CIRCLE,SPLINE,MLINE")
            });
            var result = ed.GetSelection(options, filter);
            if (result.Status != PromptStatus.OK) return;

            using (var tr = doc.TransactionManager.StartTransaction())
            {
                var accepted = new List<Boundary2>();
                var acceptedIds = new List<ObjectId>();
                var acceptedLayers = new List<string>();
                var autoClosed = 0;
                var maxAutoCloseGap = 0.0;
                var tinyZNormalized = 0;
                var skippedOpen = 0;
                var skippedZ = 0;
                var skippedUnsupported = 0;

                foreach (var id in result.Value.GetObjectIds())
                {
                    var entity = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                    Boundary2 boundary;
                    BoundarySampleInfo info;
                    var acceptedBoundary = BoundarySampler.TryFromEntity(entity, tr, out boundary, out info);

                    if (!acceptedBoundary)
                    {
                        if (string.Equals(info.RejectionReason, "OpenGap", StringComparison.Ordinal))
                            skippedOpen++;
                        else if (string.Equals(info.RejectionReason, "Z", StringComparison.Ordinal))
                            skippedZ++;
                        else
                            skippedUnsupported++;
                        continue;
                    }

                    accepted.Add(boundary);
                    acceptedIds.Add(id);
                    acceptedLayers.Add(entity.Layer);
                    if (info.AutoClosed)
                    {
                        autoClosed++;
                        maxAutoCloseGap = Math.Max(maxAutoCloseGap, info.ClosureGap);
                    }
                    if (info.TinyZNormalized)
                        tinyZNormalized++;
                }

                if (accepted.Count == 0)
                {
                    ed.WriteMessage(
                        "\nHNL Tool - Ceiling Framing Pro: Không có biên trần hợp lệ. " +
                        "Cho phép khe hở đầu-cuối ≤ 1 mm và |Z| ≤ 0.01 mm.");
                    return;
                }

                if (VxtBoundaryIdentity.ContainsDuplicate(accepted))
                {
                    ed.WriteMessage("\nHNL Tool - HCF: Có biên trùng hình học trong tập chọn; chọn lại để tránh nhân đôi khối lượng.");
                    return;
                }
                VxtSelectedBoundaryTopology.Arrange(accepted, acceptedIds, acceptedLayers,
                    out var outerBoundaries, out var outerIds, out var holeGroups);
                var session = VxtSession.Current;
                session.Boundaries.Clear();
                session.Boundaries.AddRange(outerBoundaries);
                session.BoundaryIds.Clear();
                session.BoundaryIds.AddRange(outerIds);
                VxtSelectedBoundaryGuard.Remember(session,acceptedIds,accepted,acceptedLayers);
                session.LayInExistingHatches.Clear();
                session.ViewModel?.LayIn?.SetPolylineSourceSelected();
                session.LastDirectionGuidePoints.Clear();
                session.LastDirectionPartitionStatus = string.Empty;
                session.ConfirmedManualDirectionMode = null;
                session.Regions.Clear();
                session.BoundaryRegionGroups.Clear();
                session.BoundaryHoleGroups.Clear();
                session.BoundaryHoleGroups.AddRange(holeGroups);
                session.BoundaryFurringFromFarEdges.Clear();
                session.GlobalFurringFromFarEdge = false;
                var skipped = skippedOpen + skippedZ + skippedUnsupported;
                session.ViewModel?.SetBoundaryStatus(
                    "✓ Đã chọn " + outerBoundaries.Count + " mảng trần" +
                    (autoClosed > 0 ? " • Tự khép " + autoClosed : string.Empty) +
                    (tinyZNormalized > 0 ? " • Chuẩn Z≈0 " + tinyZNormalized : string.Empty) +
                    (skipped > 0 ? " • Bỏ qua " + skipped : string.Empty), true);
                tr.Commit();

                ed.WriteMessage("\nHNL Tool - HCF: Đã nhận " + outerBoundaries.Count + " mảng trần và " +
                    holeGroups.Sum(g => g.Count) + " lỗ từ biên đã chọn");
                if (autoClosed > 0)
                    ed.WriteMessage("; tự khép " + autoClosed + " biên, khe lớn nhất " +
                        maxAutoCloseGap.ToString("0.###") + " mm");
                if (tinyZNormalized > 0)
                    ed.WriteMessage("; chuẩn hóa Z≈0 cho " + tinyZNormalized + " biên");
                if (skippedOpen > 0)
                    ed.WriteMessage("; bỏ " + skippedOpen + " biên hở > 1 mm");
                if (skippedZ > 0)
                    ed.WriteMessage("; bỏ " + skippedZ + " biên có |Z| > 0.01 mm");
                if (skippedUnsupported > 0)
                    ed.WriteMessage("; bỏ " + skippedUnsupported + " đối tượng không hỗ trợ");
                ed.WriteMessage(".");
            }

            RefreshBoundaryPreviewForActiveTab(doc);
            QueueBoundaryFollowUp(doc);
        }

        [CommandMethod("VXTPICKBOUNDARYPOINT", CommandFlags.Modal)]
        public void PickBoundaryPoint()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var ed = doc.Editor;
            var accepted = new List<Boundary2>();
            var acceptedHoleGroups = new List<List<Boundary2>>();
            var acceptedSeeds=new List<VxtPointPickSeed>();

            var selectionCommitted = false;
            var provisionalShown = false;
            try
            {
                while (true)
                {
                    var options = new PromptPointOptions(
                        VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn điểm trong vùng trần [Enter để xong]: ", "\nHNL Tool - Ceiling Framing Pro: Pick point inside ceiling [Enter to finish]: "))
                    {
                        AllowNone = true
                    };
                    var result = ed.GetPoint(options);
                    if (result.Status == PromptStatus.None)
                        break;
                    if (result.Status == PromptStatus.Cancel)
                    {
                        ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Đã hủy Chọn điểm; giữ nguyên vùng trần trước đó.", "\nHNL Tool - Ceiling Framing Pro: Point selection cancelled; previous ceiling regions retained."));
                        return;
                    }
                    if (result.Status != PromptStatus.OK)
                    {
                        ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Đã hủy Chọn điểm; giữ nguyên vùng trần trước đó.", "\nHNL Tool - Ceiling Framing Pro: Point selection cancelled; previous ceiling regions retained."));
                        return;
                    }

                    var seed=new VxtPointPickSeed(ed,result.Value);
                    if(!TryResolvePointRegion(doc,seed,false,out var boundary,out var holes))
                    {
                        ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - HCF: Không xác định được vùng chứa điểm đã chọn. Kiểm tra khe hở, Z và Zoom.", "\nHNL Tool - HCF: Could not identify the selected region. Check gaps, Z and zoom."));
                        continue;
                    }

                    if (ContainsEquivalentBoundary(accepted, boundary))
                    {
                        ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Vùng này đã được Chọn điểm trước đó; bỏ qua trùng.", "\nHNL Tool - Ceiling Framing Pro: Region already picked; duplicate ignored."));
                        continue;
                    }

                    accepted.Add(boundary);
                    acceptedHoleGroups.Add(holes);
                    acceptedSeeds.Add(seed);
                    provisionalShown = true;
                    VxtTransientPreview.Instance.ShowBoundarySelection(doc, accepted, acceptedHoleGroups);
                    ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã nhận M" +
                        accepted.Count.ToString("00") +
                        " bằng Chọn điểm" +
                        (holes.Count > 0 ? " • " + holes.Count + " lỗ" : string.Empty) +
                        ". Chọn vùng khác hoặc Enter để xong.");
                }

                if (accepted.Count == 0) return;

                var session = VxtSession.Current;
                try { session.RememberPointPick(doc,acceptedSeeds); }
                catch (System.Exception ex)
                {
                    ed.WriteMessage("\nHNL Tool - HCF: Không theo dõi được vùng Chọn điểm (" + ex.Message + "); giữ nguyên lựa chọn trước đó.");
                    return;
                }
                session.Boundaries.Clear();
                session.Boundaries.AddRange(accepted);
                session.BoundaryIds.Clear();
                session.SelectedBoundarySources.Clear();
                for (var i = 0; i < accepted.Count; i++)
                    session.BoundaryIds.Add(ObjectId.Null);
                session.LayInExistingHatches.Clear();
                session.ViewModel?.LayIn?.SetPolylineSourceSelected();

                session.BoundaryHoleGroups.Clear();
                foreach (var holes in acceptedHoleGroups)
                    session.BoundaryHoleGroups.Add(holes ?? new List<Boundary2>());

                session.LastDirectionGuidePoints.Clear();
                session.LastDirectionPartitionStatus = string.Empty;
                session.ConfirmedManualDirectionMode = null;
                session.Regions.Clear();
                session.BoundaryRegionGroups.Clear();
                session.BoundaryFurringFromFarEdges.Clear();
                session.GlobalFurringFromFarEdge = false;

                var totalHoles = acceptedHoleGroups.Sum(x => x?.Count ?? 0);
                session.ViewModel?.SetBoundaryStatus(
                    "✓ Chọn điểm " + accepted.Count + " mảng trần" +
                    (totalHoles > 0 ? " • " + totalHoles + " lỗ" : string.Empty), true);

                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã nhận " +
                    accepted.Count + " mảng trần bằng Chọn điểm" +
                    (totalHoles > 0 ? ", có " + totalHoles + " lỗ trong." : "."));

                selectionCommitted = true;
                RefreshBoundaryPreviewForActiveTab(doc);
                QueueBoundaryFollowUp(doc);
            }
            finally
            {
                if (!selectionCommitted && provisionalShown)
                {
                    var previous = VxtSession.Current;
                    VxtTransientPreview.Instance.ShowBoundarySelection(
                        doc, previous.Boundaries, previous.BoundaryHoleGroups);
                }
            }
        }

        // Keep legacy preview behavior in the concealed tab. Lay-in always uses
        // its own settings and AutoCAD command-context transient renderer.
        internal static void RefreshBoundaryPreviewForActiveTab(Document doc)
        {
            if (doc == null) return;
            var session = VxtSession.Current;
            if (session.ViewModel?.SelectedCeilingTabIndex == 1)
            {
                VxtTransientPreview.Instance.Clear();
                VxtTransientPreview.Instance.ShowBoundarySelection(doc, session.Boundaries, session.BoundaryHoleGroups);
                session.LayInSettings = session.ViewModel.LayIn.Snapshot();
                doc.SendStringToExecute(
                    session.HasBoundary ? "HNLCFLAYINPREVIEW " : "HNLCFLAYINCLEAR ",
                    true, false, false);
                return;
            }

            LayInCadRuntime.ClearPreview();
            var mode = session.Settings.MainDirection;
            var manualDirection = mode == MainDirectionMode.TwoPoints ||
                mode == MainDirectionMode.PolylinePath ||
                mode == MainDirectionMode.RectangleRegions;
            if (manualDirection) VxtTransientPreview.Instance.Clear();
            VxtTransientPreview.Instance.ShowBoundarySelection(doc, session.Boundaries, session.BoundaryHoleGroups);
            if (!manualDirection) VxtTransientPreview.Instance.Refresh();
        }

        internal static void QueueBoundaryFollowUp(Document doc)
        {
            if (doc == null || VxtSession.Current.ViewModel?.SelectedCeilingTabIndex == 1) return;

            switch (VxtSession.Current.Settings.MainDirection)
            {
                case MainDirectionMode.TwoPoints:
                case MainDirectionMode.PolylinePath:
                    doc.SendStringToExecute("HNLVXTDIRECTION ", true, false, false);
                    break;
                case MainDirectionMode.RectangleRegions:
                    doc.SendStringToExecute("HNLVXTREGION ", true, false, false);
                    break;
            }
        }

        private static bool TryResolvePointRegion(Document doc,VxtPointPickSeed seed,bool strict,
            out Boundary2 boundary,out List<Boundary2> holes)
        {
            boundary=null;holes=new List<Boundary2>();
            var ed=doc.Editor;
            var seedWorld=new Point2(seed.WorldPoint.X,seed.WorldPoint.Y);
            DBObjectCollection traced=null;
            var loops=new List<Boundary2>();
            try
            {
                // TraceBoundary expects the same picked UCS point; returns detached objects.
                traced=ed.TraceBoundary(seed.UcsPoint,true);
                if(traced!=null)
                    foreach(DBObject item in traced)
                    {
                        var polyline=item as Polyline;
                        if(polyline!=null&&BoundarySampler.TryFromPolyline(polyline,out var sampled,out var info))loops.Add(sampled);
                        else if(strict)return false;
                    }
            }
            catch(System.Exception ex)
            {
                if(strict)return false;
                ed.WriteMessage("\nHNL Tool - HCF: TraceBoundary không hoàn tất ("+ex.Message+"); thử nhận đường bao kín trực tiếp.");
            }
            finally
            {
                if(traced!=null)foreach(DBObject item in traced)item?.Dispose();
            }
            Boundary2 traceOuter=null;List<Boundary2> traceHoles=null;
            if(strict&&(!TryClassifyPointLoops(loops,seedWorld,out traceOuter,out traceHoles,true)||
                VxtBoundaryIdentity.ContainsDuplicate(loops)))return false;
            var sourceLoops=ReadClosedSourceLoopsAtPoint(doc, seedWorld);
            if (sourceLoops.Count > loops.Count)
            {
                if(strict)
                {
                    if(!TryClassifyPointLoops(sourceLoops,seedWorld,out var fallbackOuter,out var fallbackHoles,true)||
                        !VxtPointPickTopology.TraceConsistent(traceOuter,traceHoles,fallbackOuter,fallbackHoles))return false;
                }
                loops=sourceLoops;
                if(!strict)ed.WriteMessage("\nHNL Tool - HCF: Đã nhận đường bao kín và lỗ trực tiếp từ bản vẽ.");
            }
            return TryClassifyPointLoops(loops,seedWorld,out boundary,out holes,strict);
        }

        private static bool TryClassifyPointLoops(List<Boundary2> loops,Point2 seedWorld,
            out Boundary2 boundary,out List<Boundary2> holes,bool strict=false)
        {
            var containing=loops.Where(loop=>BoundaryContainsPoint(loop,seedWorld))
                .OrderBy(loop=>Math.Abs(PolygonArea(loop.Vertices))).ToList();
            var outer=containing.FirstOrDefault();
            boundary=outer;holes=new List<Boundary2>();
            if(outer==null)return false;
            if(strict&&containing.Skip(1).Any(parent=>!BoundaryInside(outer,parent)))return false;
            var nested=loops.Where(loop=>!ReferenceEquals(loop,outer)&&BoundaryInside(loop,outer)&&
                !BoundaryContainsPoint(loop,seedWorld)).ToList();
            holes=nested.Where(candidate=>!nested.Any(parent=>!ReferenceEquals(parent,candidate)&&
                Math.Abs(PolygonArea(parent.Vertices))>Math.Abs(PolygonArea(candidate.Vertices))&&
                BoundaryInside(candidate,parent))).ToList();
            return true;
        }

        internal static bool VerifyPointPick(Document doc,VxtSession session,VxtPointPickSnapshot snapshot)
        {
            if(doc==null||snapshot==null||!snapshot.MatchesDocument(doc)||
                snapshot.Created||snapshot.Seeds.Count!=session.Boundaries.Count||
                snapshot.Seeds.Count!=session.BoundaryHoleGroups.Count||snapshot.Seeds.Count==0)return false;
            // Each seed must reproduce its own saved outer + complete immediate hole set.
            // Do not mutate selected geometry, region direction, or drawing.
            for(var i=0;i<snapshot.Seeds.Count;i++)
            {
                var seed=snapshot.Seeds[i];
                if(!seed.SameContext(doc.Editor)||!TryResolvePointRegion(doc,seed,true,out var boundary,out var holes)||
                    !VxtPointPickTopology.Equivalent(session.Boundaries[i],session.BoundaryHoleGroups[i],boundary,holes))return false;
            }
            return true;
        }

        private sealed class SourceClosedLoop
        {
            public Boundary2 Boundary;
            public string Layer;
        }

        // Fallback for a closed source loop when Editor.TraceBoundary cannot see
        // all geometry (e.g. a zoomed drawing). Restrict inferred holes to the
        // same layer as the enclosing source boundary to avoid turning unrelated
        // details and symbols into ceiling openings.
        private static List<Boundary2> ReadClosedSourceLoopsAtPoint(Document doc, Point2 seedWorld)
        {
            var loops = new List<SourceClosedLoop>();
            try
            {
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        var entity = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                        if (entity == null || !entity.Visible) continue;
                        if (!(entity is Polyline || entity is Polyline2d ||
                              entity is Circle || entity is Spline || entity is Mline)) continue;

                        var layer = tr.GetObject(entity.LayerId, OpenMode.ForRead, false) as LayerTableRecord;
                        if (layer == null || layer.IsOff || layer.IsFrozen) continue;

                        Boundary2 boundary;
                        BoundarySampleInfo info;
                        if (!BoundarySampler.TryFromEntity(entity, tr, out boundary, out info)) continue;
                        loops.Add(new SourceClosedLoop { Boundary = boundary, Layer = entity.Layer });
                    }
                }
            }
            catch
            {
                // Do not mutate session or incorrectly fabricate a boundary.
                return new List<Boundary2>();
            }

            var outer = loops
                .Where(x => BoundaryContainsPoint(x.Boundary, seedWorld))
                .OrderBy(x => Math.Abs(PolygonArea(x.Boundary.Vertices)))
                .FirstOrDefault();
            if (outer == null) return new List<Boundary2>();

            var selected = new List<Boundary2> { outer.Boundary };
            selected.AddRange(loops
                .Where(x => !ReferenceEquals(x, outer) &&
                    string.Equals(x.Layer, outer.Layer, StringComparison.OrdinalIgnoreCase) &&
                    BoundaryInside(x.Boundary, outer.Boundary) &&
                    !BoundaryContainsPoint(x.Boundary, seedWorld))
                .Select(x => x.Boundary));
            return selected;
        }

        private static bool BoundaryInside(Boundary2 candidate, Boundary2 container)
        {
            // Mirror explicit selection topology: a partial overlap is not an
            // enclosed ceiling void, even if the first point is inside.
            return VxtSelectedBoundaryTopology.ContainsWholeLoop(candidate, container);
        }

        private static bool BoundaryContainsPoint(Boundary2 boundary, Point2 point)
        {
            if (boundary == null || boundary.Vertices.Count < 3) return false;
            const double tol = 0.1;
            var inside = false;
            for (var i = 0; i < boundary.Vertices.Count; i++)
            {
                var a = boundary.Vertices[i];
                var b = boundary.Vertices[(i + 1) % boundary.Vertices.Count];

                var dx = b.X - a.X;
                var dy = b.Y - a.Y;
                var len2 = dx * dx + dy * dy;
                if (len2 > 1e-12)
                {
                    var t = ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / len2;
                    t = Math.Max(0.0, Math.Min(1.0, t));
                    var projected = new Point2(a.X + t * dx, a.Y + t * dy);
                    if (projected.DistanceTo(point) <= tol) return true;
                }

                var crosses = (a.Y > point.Y) != (b.Y > point.Y);
                if (!crosses) continue;
                var x = a.X + (point.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                if (x > point.X) inside = !inside;
            }
            return inside;
        }

        private static bool ContainsEquivalentBoundary(
            IEnumerable<Boundary2> existing,
            Boundary2 candidate)
        {
            if (candidate == null) return false;
            return existing.Any(current => VxtBoundaryIdentity.Equivalent(current,candidate));
        }

        private static double PolygonArea(IReadOnlyList<Point2> vertices)
        {
            if (vertices == null || vertices.Count < 3) return 0.0;
            var twiceArea = 0.0;
            for (var i = 0; i < vertices.Count; i++)
            {
                var a = vertices[i];
                var b = vertices[(i + 1) % vertices.Count];
                twiceArea += a.X * b.Y - b.X * a.Y;
            }
            return twiceArea * 0.5;
        }

        [CommandMethod("VXTPICKDIRECTION", CommandFlags.Modal)]
        public void PickDirection()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var current = VxtSession.Current;
            VxtTransientPreview.Instance.ShowBoundarySelection(doc, current.Boundaries, current.BoundaryHoleGroups);
            var pathPoints = PromptMainDirectionPath(doc);
            if (pathPoints == null || pathPoints.Count < 2)
            {
                doc.Editor.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chưa xác định hướng; giữ thiết lập trước đó.", "\nHNL Tool - Ceiling Framing Pro: No direction confirmed; previous setting retained."));
                return;
            }

            if (pathPoints[0].DistanceTo(pathPoints[1]) <= 1.0)
            {
                doc.Editor.WriteMessage(VxtLanguage.Pick("\nHNL Tool - HCF: Hai điểm hướng quá gần; chưa thay đổi thiết lập.", "\nHNL Tool - HCF: Direction points are too close; setting unchanged."));
                return;
            }

            var session = VxtSession.Current;
            // Point-selected regions may have been dirtied by unrelated DWG events.
            // Revalidate before changing guide-region state; explicit Polyline path is unchanged.
            if(session.PointPickSnapshot!=null)
            {
                try
                {
                    using(var read=doc.Database.TransactionManager.StartTransaction())
                        VxtSelectedBoundaryGuard.Validate(session,read);
                }
                catch(System.Exception ex)
                {
                    session.ViewModel?.SetPreviewError(ex.Message);
                    doc.Editor.WriteMessage("\nHNL Tool - HCF: "+ex.Message);
                    return;
                }
            }
            var firstAngle = NormalizeAngle(
                Math.Atan2(
                    pathPoints[1].Y - pathPoints[0].Y,
                    pathPoints[1].X - pathPoints[0].X) * 180.0 / Math.PI);

            if (pathPoints.Count == 2)
            {
                // Exact backward-compatible TwoPoints path. No region partition is introduced.
                session.Settings.MainDirection = MainDirectionMode.TwoPoints;
                session.LastDirectionGuidePoints.Clear();
                session.LastDirectionGuidePoints.AddRange(pathPoints);
                session.LastDirectionPartitionStatus = "two-points";
                session.ConfirmedManualDirectionMode = MainDirectionMode.TwoPoints;
                session.Settings.DirectionDegrees = firstAngle;
                session.Regions.Clear();
                session.BoundaryRegionGroups.Clear();
                session.ViewModel?.SetDirection(firstAngle, MainDirectionMode.TwoPoints);
                VxtTransientPreview.Instance.Refresh();
                doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Chọn hướng = 1 đoạn, góc " +
                    firstAngle.ToString("0.###") + "°.");
                return;
            }

            if (!session.HasBoundary)
            {
                doc.Editor.WriteMessage(
                    "\nHNL Tool - Ceiling Framing Pro: Tuyến gấp khúc cần có biên trần trước. " +
                    "Hãy chọn Polyline biên trần rồi Thiết lập hướng lại.");
                return;
            }

            if (session.Boundaries.Count != 1)
            {
                doc.Editor.WriteMessage(
                    "\nHNL Tool - Ceiling Framing Pro: Chọn hướng bằng tuyến gấp khúc hiện thiết lập theo từng mảng. " +
                    "Hãy chọn 1 Polyline biên trần; chế độ Ngang/Dọc/2 điểm/HCN/Tự động vẫn hỗ trợ nhiều Polyline như cũ.");
                return;
            }

            session.LastDirectionGuidePoints.Clear();
            session.LastDirectionGuidePoints.AddRange(pathPoints);
            session.LastDirectionPartitionStatus = "pending";
            var groups = new List<List<VxtLayoutRegion>>();
            try
            {
                for (var boundaryIndex = 0; boundaryIndex < session.Boundaries.Count; boundaryIndex++)
                {
                    var partitioned = VxtPolylineDirectionPartitioner.Partition(
                        session.Boundaries[boundaryIndex],
                        pathPoints,
                        session.GlobalFurringFromFarEdge,
                        boundaryIndex < session.BoundaryHoleGroups.Count
                            ? session.BoundaryHoleGroups[boundaryIndex] : null,
                        requireRectangularClosedGuide: true,
                        requireCertifiedOpenGuide: true).ToList();

                    if (partitioned.Count != pathPoints.Count - 1)
                        throw new InvalidOperationException(
                            "Số vùng hướng không khớp số đoạn của tuyến.");

                    if (session.Settings.AskDirectionEachRegion &&
                        VxtWorkflowEligibility.NeedsFurringStartSide(session.Settings))
                    {
                        for (var regionIndex = 0; regionIndex < partitioned.Count; regionIndex++)
                        {
                            bool fromFar;
                            if (!PromptFurringStartSide(
                                doc.Editor,
                                partitioned[regionIndex].MainAngleDegrees,
                                "vùng tuyến " + (regionIndex + 1) +
                                " / M" + (boundaryIndex + 1).ToString("00"),
                                out fromFar))
                                return;
                            partitioned[regionIndex].FurringFromFarEdge = fromFar;
                        }
                    }

                    groups.Add(partitioned);
                }
            }
            catch (VxtGuideRequiresRegionsException ex)
            {
                // Explicitly invalidate a previously confirmed direction instead of allowing
                // Create to reuse an older guide after rejecting the new one.
                var messages=ex.Message.Split(new[]{" / "},2,StringSplitOptions.None);
                var localized=messages.Length==2?VxtLanguage.Pick(messages[0],messages[1]):ex.Message;
                session.LastDirectionPartitionStatus = localized;
                session.ConfirmedManualDirectionMode = null;
                session.Settings.MainDirection = MainDirectionMode.PolylinePath;
                session.Regions.Clear();
                session.BoundaryRegionGroups.Clear();
                VxtTransientPreview.Instance.Clear();
                VxtTransientPreview.Instance.ShowBoundarySelection(doc, session.Boundaries, session.BoundaryHoleGroups);
                session.ViewModel?.SetPreviewError(localized);
                doc.Editor.WriteMessage("\nHNL Tool - HCF: " + localized);
                return;
            }
            catch (System.Exception ex)
            {
                session.LastDirectionPartitionStatus = ex.Message;
                doc.Editor.WriteMessage(
                    "\nHNL Tool - Ceiling Framing Pro: Không thể chia mảng theo tuyến gấp khúc: " + ex.Message);
                return;
            }

            // A transparent CAD command during XP-side prompts can dirty the original point pick.
            // Do not commit the region plan derived before those prompts unless its topology still matches.
            if(session.PointPickSnapshot!=null)
            {
                try
                {
                    using(var read=doc.Database.TransactionManager.StartTransaction())
                        VxtSelectedBoundaryGuard.Validate(session,read);
                }
                catch(System.Exception ex)
                {
                    session.ViewModel?.SetPreviewError(ex.Message);
                    doc.Editor.WriteMessage("\nHNL Tool - HCF: "+ex.Message);
                    return;
                }
            }
            // Commit only after every selected ceiling boundary partitions successfully.
            session.LastDirectionPartitionStatus = "accepted";
            session.Settings.MainDirection = MainDirectionMode.PolylinePath;
            session.ConfirmedManualDirectionMode = MainDirectionMode.PolylinePath;
            session.Settings.DirectionDegrees = firstAngle;
            session.Regions.Clear();
            session.BoundaryRegionGroups.Clear();
            foreach (var group in groups)
            {
                session.BoundaryRegionGroups.Add(group);
                session.Regions.AddRange(group);
            }
            session.BoundaryFurringFromFarEdges.Clear();

            session.ViewModel?.SetDirection(firstAngle, MainDirectionMode.PolylinePath);
            VxtTransientPreview.Instance.Refresh();
            var closedPath = pathPoints.Count > 3 &&
                pathPoints[0].DistanceTo(pathPoints[pathPoints.Count - 1]) <= 1.0;
            doc.Editor.WriteMessage(
                "\nHNL Tool - Ceiling Framing Pro: Đã nhận tuyến " +
                (closedPath ? "kín " : "gấp khúc ") +
                (pathPoints.Count - 1) + " đoạn; tự chia " +
                session.Regions.Count + " vùng hướng XC.");
        }

        [CommandMethod("VXTRECTDIRECTION", CommandFlags.Modal)]
        public void RectangleDirectionMode()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var session = VxtSession.Current;
            if (!session.HasBoundary)
            {
                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Hãy chọn biên trần trước khi chia vùng.", "\nHNL Tool - Ceiling Framing Pro: Select ceiling boundary before dividing regions."));
                return;
            }

            // HCN solver uses WCS axis-aligned rectangles. A rotated UCS would
            // otherwise change both the picked scope and the meaning of Ngang/Dọc.
            var ucsToWcs = ed.CurrentUserCoordinateSystem;
            var vx = Autodesk.AutoCAD.Geometry.Vector3d.XAxis.TransformBy(ucsToWcs);
            var vy = Autodesk.AutoCAD.Geometry.Vector3d.YAxis.TransformBy(ucsToWcs);
            if ((vx - Autodesk.AutoCAD.Geometry.Vector3d.XAxis).Length > 1e-8 ||
                (vy - Autodesk.AutoCAD.Geometry.Vector3d.YAxis).Length > 1e-8)
            {
                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - HCF: Chia vùng HCN cần trục UCS song song WCS. Chuyển về UCS World rồi thử lại.", "\nHNL Tool - HCF: Rectangle regions require UCS axes parallel to WCS. Switch to UCS World and retry."));
                return;
            }

            var pendingGroups = new List<List<VxtLayoutRegion>>();
            VxtTransientPreview.Instance.Clear();
            VxtTransientPreview.Instance.ShowBoundarySelection(doc, session.Boundaries, session.BoundaryHoleGroups);

            ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chia vùng hình chữ nhật theo từng mảng trần. Nhấn Enter tại góc 1 để kết thúc mảng hiện tại.", "\nHNL Tool - Ceiling Framing Pro: Divide each ceiling into rectangular regions. Press Enter at corner 1 to finish the current ceiling."));

            var accepted = false;
            try
            {
                for (var boundaryIndex = 0; boundaryIndex < session.Boundaries.Count; boundaryIndex++)
                {
                    var boundary = session.Boundaries[boundaryIndex];
                    var group = new List<VxtLayoutRegion>();
                    var regionNumber = 1;
                    var boundaryId = boundaryIndex < session.BoundaryIds.Count
                        ? session.BoundaryIds[boundaryIndex]
                        : ObjectId.Null;

                    TryHighlight(doc, boundaryId, true);
                    try
                    {
                        ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Mảng trần ", "\nHNL Tool - Ceiling Framing Pro: Ceiling ") + (boundaryIndex + 1) + "/" +
                            session.Boundaries.Count + VxtLanguage.Pick(" đang được thiết lập.", " is being configured."));

                        while (true)
                        {
                            var firstOptions = new PromptPointOptions(
                                VxtLanguage.Pick("\nHNL Tool - -> Chọn góc 1 của vùng ", "\nHNL Tool - -> Pick corner 1 of region ") + regionNumber +
                                VxtLanguage.Pick(" (Enter = xong mảng hiện tại): ", " (Enter = finish current ceiling): "))
                            {
                                AllowNone = true
                            };
                            var first = ed.GetPoint(firstOptions);
                            if (first.Status == PromptStatus.None) break;
                            if (first.Status != PromptStatus.OK) return;

                            var cornerOptions = new PromptCornerOptions(VxtLanguage.Pick("\nHNL Tool - -> Chọn góc 2: ", "\nHNL Tool - -> Pick corner 2: "), first.Value);
                            var second = ed.GetCorner(cornerOptions);
                            if (second.Status == PromptStatus.Cancel) return;
                            if (second.Status != PromptStatus.OK)
                            {
                                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Không chọn được góc 2. Thử lại vùng hiện tại.", "\nHNL Tool - Ceiling Framing Pro: Corner 2 not selected. Retry this region."));
                                continue;
                            }

                            var firstWorld = first.Value.TransformBy(ucsToWcs);
                            var secondWorld = second.Value.TransformBy(ucsToWcs);
                            var minX = Math.Min(firstWorld.X, secondWorld.X);
                            var minY = Math.Min(firstWorld.Y, secondWorld.Y);
                            var maxX = Math.Max(firstWorld.X, secondWorld.X);
                            var maxY = Math.Max(firstWorld.Y, secondWorld.Y);
                            if (maxX - minX < 1e-6 || maxY - minY < 1e-6)
                            {
                                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Vùng quá nhỏ, bỏ qua.", "\nHNL Tool - Ceiling Framing Pro: Region too small; skipped."));
                                continue;
                            }

                            // V6.7.4 Manual_Split offers exactly Ngang/Doc for each rectangle.
                            var direction = new PromptKeywordOptions(
                                VxtLanguage.Pick("\nHNL Tool - -> Hướng rải xương chính cho vùng ", "\nHNL Tool - -> Main channel direction for region ") + regionNumber +
                                " ");
                            if (VxtLanguage.Instance.IsEnglish) direction.Keywords.Add("Ngang", "Horizontal", "Horizontal");
                            else direction.Keywords.Add("Ngang", "Ngang", "Ngang");
                            if (VxtLanguage.Instance.IsEnglish) direction.Keywords.Add("Doc", "Vertical", "Vertical");
                            else direction.Keywords.Add("Doc", "Doc", "Dọc");
                            direction.Keywords.Default = "Ngang";
                            var directionResult = ed.GetKeywords(direction);
                            if (directionResult.Status != PromptStatus.OK && directionResult.Status != PromptStatus.None) return;
                            var key = directionResult.Status == PromptStatus.None ? "Ngang" : directionResult.StringResult;
                            var angle = (key == "Doc" || key == "Vertical") ? 90.0 : 0.0;

                            var region = new VxtLayoutRegion(new Box2(minX, minY, maxX, maxY), angle);

                            // Preserve legacy per-region XP side when that direction is
                            // relevant. XC-only does not need an unrelated XP prompt.
                            bool fromFar = false;
                            if (VxtWorkflowEligibility.NeedsFurringStartSide(session.Settings) &&
                                !PromptFurringStartSide(ed, angle,
                                    "vùng " + regionNumber + " / mảng trần " + (boundaryIndex + 1), out fromFar)) return;
                            region.FurringFromFarEdge = fromFar;

                            group.Add(region);
                            ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã nhận vùng " + regionNumber +
                                " thuộc mảng trần " + (boundaryIndex + 1) + ".");
                            regionNumber++;
                        }
                    }
                    finally
                    {
                        TryHighlight(doc, boundaryId, false);
                    }

                    if (group.Count == 0)
                    {
                        // Safe legacy-style fallback: still process the selected ceiling instead of
                        // silently dropping it when Enter is pressed before defining a rectangle.
                        var bounds = boundary.GetBounds();
                        var fallback = new VxtLayoutRegion(bounds, 0.0, false);
                        group.Add(fallback);
                        ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Polyline " + (boundaryIndex + 1) +
                            " chưa có HCN; dùng toàn bộ biên với hướng Ngang.");
                    }

                    pendingGroups.Add(group);
                }

                // Commit only after EVERY mảng has a complete group. Enter with no
                // HCN deliberately uses that mảng's whole-boundary legacy fallback.
                session.Settings.MainDirection = MainDirectionMode.RectangleRegions;
                session.Regions.Clear();
                session.BoundaryRegionGroups.Clear();
                foreach (var group in pendingGroups)
                {
                    session.BoundaryRegionGroups.Add(group);
                    session.Regions.AddRange(group);
                }
                session.BoundaryFurringFromFarEdges.Clear();
                session.LastDirectionGuidePoints.Clear();
                session.LastDirectionPartitionStatus = "manual-rectangle-regions";
                session.ConfirmedManualDirectionMode = MainDirectionMode.RectangleRegions;
                accepted = true;
                VxtTransientPreview.Instance.Refresh();
                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã thiết lập " + session.Regions.Count +
                    " vùng chữ nhật thuộc " + session.BoundaryRegionGroups.Count +
                    " mảng trần. Xem trước và tạo xử lý từng mảng độc lập.");
            }
            finally
            {
                if (!accepted)
                {
                    ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - HCF: Đã hủy chia vùng; không lưu vùng đang nhập.", "\nHNL Tool - HCF: Region selection cancelled; incomplete regions were not saved."));
                    if (session.ConfirmedManualDirectionMode == session.Settings.MainDirection &&
                        VxtWorkflowEligibility.HasCompleteManualRegionGroups(
                        session.Settings.MainDirection, session.Boundaries.Count, session.BoundaryRegionGroups))
                        VxtTransientPreview.Instance.Refresh();
                }
            }
        }

        [CommandMethod("VXTPICKMAINBLOCK", CommandFlags.Modal)]
        public void PickMainBlock() => PickBlock(BlockTarget.Main);
        [CommandMethod("VXTPICKFURRINGBLOCK", CommandFlags.Modal)]
        public void PickFurringBlock() => PickBlock(BlockTarget.Furring);
        [CommandMethod("VXTPICKHANGERBLOCK", CommandFlags.Modal)]
        public void PickHangerBlock() => PickBlock(BlockTarget.Hanger);

        [CommandMethod("VXTPICKEQUIPGENERAL", CommandFlags.Modal)]
        public void PickGeneralEquipment() => PickEquipment(EquipmentTarget.General);
        [CommandMethod("VXTPICKEQUIPMAIN", CommandFlags.Modal)]
        public void PickMainEquipment() => PickEquipment(EquipmentTarget.Main);
        [CommandMethod("VXTPICKEQUIPFURRING", CommandFlags.Modal)]
        public void PickFurringEquipment() => PickEquipment(EquipmentTarget.Furring);

        [CommandMethod("VXTPICKDIMMAIN", CommandFlags.Modal)]
        public void PickMainDim() => PickDimension(DimensionTarget.Main);
        [CommandMethod("VXTPICKDIMFURRING", CommandFlags.Modal)]
        public void PickFurringDim() => PickDimension(DimensionTarget.Furring);
        [CommandMethod("VXTPICKDIMHANGER", CommandFlags.Modal)]
        public void PickHangerDim() => PickDimension(DimensionTarget.Hanger);

        private static bool PromptFurringStartSides(Editor ed, VxtSession session)
        {
            if (session.Regions.Count == 0)
            {
                bool far;
                var angle = ResolveCurrentMainAngle(session.Settings);
                if (!PromptFurringStartSide(ed, angle, "biên trần", out far)) return false;
                session.GlobalFurringFromFarEdge = far;
                return true;
            }

            var pending = new List<bool>();
            for (var i = 0; i < session.Regions.Count; i++)
            {
                bool far;
                var region = session.Regions[i];
                if (!PromptFurringStartSide(ed, region.MainAngleDegrees, "vùng " + (i + 1), out far)) return false;
                pending.Add(far);
            }
            for (var i = 0; i < pending.Count; i++)
                session.Regions[i].FurringFromFarEdge = pending[i];
            return true;
        }

        private static bool PromptFurringStartSide(Editor ed, double mainAngleDegrees, string label, out bool fromFarEdge)
        {
            fromFarEdge = false;
            var normalized = NormalizeAngle(mainAngleDegrees);
            var verticalLike = IsVerticalLike(normalized);

            PromptKeywordOptions options;
            if (verticalLike)
            {
                options = new PromptKeywordOptions(VxtLanguage.Pick("\nHNL Tool - Chọn hướng rải xương phụ cho ", "\nHNL Tool - Choose furring start side for ") + label + " ");
                if (VxtLanguage.Instance.IsEnglish) options.Keywords.Add("Duoi", "Below", "Below");
                else options.Keywords.Add("Duoi", "Duoi", "Dưới");
                if (VxtLanguage.Instance.IsEnglish) options.Keywords.Add("Tren", "Above", "Above");
                else options.Keywords.Add("Tren", "Tren", "Trên");
                options.Keywords.Default = "Duoi";
            }
            else
            {
                options = new PromptKeywordOptions(VxtLanguage.Pick("\nHNL Tool - Chọn hướng rải xương phụ cho ", "\nHNL Tool - Choose furring start side for ") + label + " ");
                if (VxtLanguage.Instance.IsEnglish) options.Keywords.Add("Trai", "Left", "Left");
                else options.Keywords.Add("Trai", "Trai", "Trái");
                if (VxtLanguage.Instance.IsEnglish) options.Keywords.Add("Phai", "Right", "Right");
                else options.Keywords.Add("Phai", "Phai", "Phải");
                options.Keywords.Default = "Trai";
            }

            var result = ed.GetKeywords(options);
            if (result.Status != PromptStatus.OK && result.Status != PromptStatus.None) return false;
            var value = result.Status == PromptStatus.None ? options.Keywords.Default : result.StringResult;
            fromFarEdge = value == "Phai" || value == "Tren" || value == "Right" || value == "Above";
            return true;
        }

        private static double ResolveCurrentMainAngle(VxtSettings settings)
        {
            if (settings.MainDirection == MainDirectionMode.Vertical) return 90.0;
            if (settings.MainDirection == MainDirectionMode.TwoPoints ||
                settings.MainDirection == MainDirectionMode.PolylinePath ||
                settings.MainDirection == MainDirectionMode.RectangleRegions)
                return settings.DirectionDegrees;
            return 0.0;
        }

        private static bool IsVerticalLike(double angleDegrees)
        {
            var radians = angleDegrees * Math.PI / 180.0;
            return Math.Abs(Math.Sin(radians)) > Math.Abs(Math.Cos(radians));
        }

        private static double NormalizeAngle(double angle)
        {
            angle %= 180.0;
            return angle < 0.0 ? angle + 180.0 : angle;
        }

        private static List<Point2> PromptMainDirectionPath(Document doc)
        {
            return ReadDirectionPoints(doc.Editor);
        }

        private static List<Point2> ReadDirectionPoints(Editor ed)
        {
            var first = ed.GetPoint(
                VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn điểm 1 của hướng Xương chính: ", "\nHNL Tool - Ceiling Framing Pro: Pick first main channel direction point: "));
            if (first.Status != PromptStatus.OK) return null;

            var secondOptions = new PromptPointOptions(
                VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn điểm 2: ", "\nHNL Tool - Ceiling Framing Pro: Pick second point: "))
            {
                BasePoint = first.Value,
                UseBasePoint = true
            };
            var second = ed.GetPoint(secondOptions);
            if (second.Status != PromptStatus.OK) return null;

            var ucsToWcs = ed.CurrentUserCoordinateSystem;
            var firstWorld = first.Value.TransformBy(ucsToWcs);
            var secondWorld = second.Value.TransformBy(ucsToWcs);
            var points = new List<Point2>
            {
                new Point2(firstWorld.X, firstWorld.Y),
                new Point2(secondWorld.X, secondWorld.Y)
            };

            var lastUcsPoint = second.Value;
            while (true)
            {
                var nextOptions = new PromptPointOptions(
                    VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn điểm tiếp theo, có thể khép về điểm đầu, hoặc Enter để kết thúc hướng: ", "\nHNL Tool - Ceiling Framing Pro: Pick next point, close to first point, or Enter to finish direction: "))
                {
                    AllowNone = true,
                    BasePoint = lastUcsPoint,
                    UseBasePoint = true
                };
                var next = ed.GetPoint(nextOptions);
                if (next.Status == PromptStatus.None) break;
                if (next.Status != PromptStatus.OK) return null;

                var nextWorld = next.Value.TransformBy(ucsToWcs);
                var nextPoint = new Point2(nextWorld.X, nextWorld.Y);

                // Once at least two guide segments exist, picking back onto point 1 closes the
                // guide immediately. Snap to the exact first WCS point so the Core sees a stable
                // cyclic path without requiring an extra Enter.
                if (points.Count >= 3 && nextPoint.DistanceTo(points[0]) <= 1.0)
                {
                    points.Add(points[0]);
                    ed.WriteMessage(
                        VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Đã khép tuyến hướng về điểm đầu.", "\nHNL Tool - Ceiling Framing Pro: Direction path closed to first point."));
                    break;
                }

                points.Add(nextPoint);
                lastUcsPoint = next.Value;
            }

            return points;
        }

        private static List<Point2> ReadDirectionEntity(Document doc)
        {
            var ed = doc.Editor;
            var options = new PromptEntityOptions(
                VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn Line hoặc Polyline mở làm tuyến hướng: ", "\nHNL Tool - Ceiling Framing Pro: Select line or open polyline as direction path: "));
            options.SetRejectMessage(
                VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chỉ nhận Line hoặc Polyline 2D mở.", "\nHNL Tool - Ceiling Framing Pro: Only line or open 2D polyline accepted."));
            options.AddAllowedClass(typeof(Line), true);
            options.AddAllowedClass(typeof(Polyline), true);

            var selected = ed.GetEntity(options);
            if (selected.Status != PromptStatus.OK) return null;

            using (var tr = doc.TransactionManager.StartOpenCloseTransaction())
            {
                var entity = tr.GetObject(selected.ObjectId, OpenMode.ForRead, false) as Entity;
                if (entity is Line line)
                {
                    return new List<Point2>
                    {
                        new Point2(line.StartPoint.X, line.StartPoint.Y),
                        new Point2(line.EndPoint.X, line.EndPoint.Y)
                    };
                }

                var polyline = entity as Polyline;
                if (polyline == null || polyline.NumberOfVertices < 2)
                {
                    ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Đường hướng không hợp lệ.", "\nHNL Tool - Ceiling Framing Pro: Invalid direction path."));
                    return null;
                }

                if (polyline.Closed)
                {
                    ed.WriteMessage(
                        "\nHNL Tool - Ceiling Framing Pro: Tuyến hướng phải là Polyline mở; không dùng Polyline kín.");
                    return null;
                }

                for (var i = 0; i + 1 < polyline.NumberOfVertices; i++)
                {
                    if (Math.Abs(polyline.GetBulgeAt(i)) > 1e-9)
                    {
                        ed.WriteMessage(
                            "\nHNL Tool - Ceiling Framing Pro: Tuyến hướng hiện chỉ nhận các đoạn thẳng; " +
                            "Polyline có cung/bulge chưa được dùng làm tuyến hướng.");
                        return null;
                    }
                }

                var points = new List<Point2>(polyline.NumberOfVertices);
                for (var i = 0; i < polyline.NumberOfVertices; i++)
                {
                    var point = polyline.GetPoint3dAt(i);
                    points.Add(new Point2(point.X, point.Y));
                }
                return points;
            }
        }

        private static double? PromptAngleByTwoPoints(Editor ed, string label)
        {
            var p1 = ed.GetPoint(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn điểm thứ 1 xác định ", "\nHNL Tool - Ceiling Framing Pro: Pick first point to define ") + label + ": ");
            if (p1.Status != PromptStatus.OK) return null;
            var p2opt = new PromptPointOptions(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn điểm thứ 2 xác định ", "\nHNL Tool - Ceiling Framing Pro: Pick second point to define ") + label + ": ")
            {
                BasePoint = p1.Value,
                UseBasePoint = true
            };
            var p2 = ed.GetPoint(p2opt);
            if (p2.Status != PromptStatus.OK) return null;
            var dx = p2.Value.X - p1.Value.X;
            var dy = p2.Value.Y - p1.Value.Y;
            if (Math.Sqrt(dx * dx + dy * dy) < 1e-8)
            {
                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Hai điểm quá gần nhau.", "\nHNL Tool - Ceiling Framing Pro: Points are too close."));
                return null;
            }
            return Math.Atan2(dy, dx) * 180.0 / Math.PI;
        }

        private static void TryHighlight(Document doc, ObjectId id, bool highlight)
        {
            if (doc == null || id.IsNull || id.IsErased || !id.IsValid) return;
            try
            {
                using (var tr = doc.TransactionManager.StartOpenCloseTransaction())
                {
                    var entity = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                    if (entity != null)
                    {
                        if (highlight) entity.Highlight();
                        else entity.Unhighlight();
                    }
                    tr.Commit();
                }
            }
            catch
            {
                // Highlight is guidance only; it must never block layout.
            }
        }

        private static void PickBlock(BlockTarget target)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var label = target == BlockTarget.Main ? "Xương chính" : target == BlockTarget.Furring ? "Xương phụ" : "Ty treo";
            var options = new PromptEntityOptions($"\nHNL Tool - Ceiling Framing Pro: Chọn Block mẫu {label}: ");
            options.SetRejectMessage("\nHNL Tool - Ceiling Framing Pro: Đối tượng phải là Block.");
            options.AddAllowedClass(typeof(BlockReference), true);
            var result = ed.GetEntity(options);
            if (result.Status != PromptStatus.OK) return;

            using (var tr = doc.TransactionManager.StartTransaction())
            {
                var br = tr.GetObject(result.ObjectId, OpenMode.ForRead) as BlockReference;
                if (br == null) return;
                var blockId = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                var btr = tr.GetObject(blockId, OpenMode.ForRead) as BlockTableRecord;
                var blockName = btr?.Name ?? string.Empty;
                if (string.IsNullOrWhiteSpace(blockName)) return;

                VxtSession.Current.RememberBlockLayerSample(target.ToString(),blockId,br.ObjectId);
                var settings = VxtSession.Current.Settings;
                switch (target)
                {
                    case BlockTarget.Main: settings.MainBlockName = blockName; break;
                    case BlockTarget.Furring: settings.FurringBlockName = blockName; break;
                    case BlockTarget.Hanger: settings.HangerBlockName = blockName; break;
                }
                VxtSession.Current.ViewModel?.SetBlock(target, blockName);
                ed.WriteMessage($"\nHNL Tool - Ceiling Framing Pro: Đã chọn Block {label}: {blockName}");
                tr.Commit();
            }
            VxtTransientPreview.Instance.Refresh();
        }

        private static void PickEquipment(EquipmentTarget target)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var label = target == EquipmentTarget.General ? "dùng chung" : target == EquipmentTarget.Main ? "cho Xương chính" : "cho Xương phụ";
            var options = new PromptSelectionOptions
            {
                MessageForAdding = "\nHNL Tool - Ceiling Framing Pro: Quét chọn đối tượng thiết bị " + label + " (Block/Polyline/Circle/Spline/Hatch/Line): ",
                MessageForRemoval = "\nHNL Tool - Ceiling Framing Pro: Bỏ đối tượng khỏi tập chọn: "
            };
            var filter = new SelectionFilter(new[]
            {
                new TypedValue((int)DxfCode.Start, "INSERT,LWPOLYLINE,POLYLINE,CIRCLE,SPLINE,HATCH,LINE")
            });
            var result = ed.GetSelection(options, filter);
            if (result.Status != PromptStatus.OK)
            {
                VxtSession.Current.ViewModel?.SetEquipmentStatus(target, 0);
                return;
            }

            var ids = result.Value.GetObjectIds();
            switch (target)
            {
                case EquipmentTarget.General: VxtSession.Current.GeneralEquipmentIds = ids; break;
                case EquipmentTarget.Main: VxtSession.Current.MainEquipmentIds = ids; break;
                case EquipmentTarget.Furring: VxtSession.Current.FurringEquipmentIds = ids; break;
            }
            VxtSession.Current.ViewModel?.SetEquipmentStatus(target, ids.Length);
            ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã chọn " + ids.Length + " đối tượng thiết bị " + label + ".");
            VxtTransientPreview.Instance.Refresh();
        }

        private static void PickDimension(DimensionTarget target)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var session = VxtSession.Current;
            if (!session.HasBoundary)
            {
                ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Hãy chọn biên trần trước.", "\nHNL Tool - Ceiling Framing Pro: Select ceiling boundary first."));
                return;
            }

            var result = ed.GetPoint(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn vị trí đặt đường Dim: ", "\nHNL Tool - Ceiling Framing Pro: Pick dimension line location: "));
            if (result.Status != PromptStatus.OK) return;
            var settings = session.Settings;
            var angle = ResolveCurrentMainAngle(settings);
            var radians = angle * Math.PI / 180.0;
            var localPick = Transform2.ToLocal(new Point2(result.Value.X, result.Value.Y), radians);
            var localBoundary = session.Boundaries
                .Select(b => new Boundary2(b.Vertices.Select(p => Transform2.ToLocal(p, radians))))
                .OrderBy(b =>
                {
                    var bb = b.GetBounds();
                    var dx = localPick.X < bb.Min.X ? bb.Min.X - localPick.X : localPick.X > bb.Max.X ? localPick.X - bb.Max.X : 0.0;
                    var dy = localPick.Y < bb.Min.Y ? bb.Min.Y - localPick.Y : localPick.Y > bb.Max.Y ? localPick.Y - bb.Max.Y : 0.0;
                    return dx * dx + dy * dy;
                })
                .First();
            var bounds = localBoundary.GetBounds();

            var dTop = Math.Abs(localPick.Y - bounds.Max.Y);
            var dBottom = Math.Abs(localPick.Y - bounds.Min.Y);
            var dLeft = Math.Abs(localPick.X - bounds.Min.X);
            var dRight = Math.Abs(localPick.X - bounds.Max.X);
            var min = Math.Min(Math.Min(dTop, dBottom), Math.Min(dLeft, dRight));
            DimensionPosition position;
            double distance;
            if (Math.Abs(min - dTop) < 1e-9) { position = DimensionPosition.Top; distance = dTop; }
            else if (Math.Abs(min - dBottom) < 1e-9) { position = DimensionPosition.Bottom; distance = dBottom; }
            else if (Math.Abs(min - dLeft) < 1e-9) { position = DimensionPosition.Left; distance = dLeft; }
            else { position = DimensionPosition.Right; distance = dRight; }

            settings.DimensionDistance = distance;
            switch (target)
            {
                case DimensionTarget.Main: settings.MainDimPosition = position; break;
                case DimensionTarget.Furring: settings.FurringDimPosition = position; break;
                case DimensionTarget.Hanger: settings.HangerDimPosition = position; break;
            }
            session.ViewModel?.SetDimensionPick(target, position, distance);
            VxtTransientPreview.Instance.Refresh();
        }
    }
}
