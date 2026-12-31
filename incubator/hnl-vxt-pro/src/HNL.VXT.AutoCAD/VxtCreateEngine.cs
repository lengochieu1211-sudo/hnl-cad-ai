using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;

namespace HNL.VXT.AutoCAD
{
    internal static class VxtCreateEngine
    {
        public static void Execute(bool allowConstraintOverride = false)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var session = VxtSession.Current;
            var settings = session.ViewModel?.Snapshot() ?? session.Settings.Clone();
            var manualHangerOnly = !settings.DrawMain && !settings.DrawFurring && settings.DrawHangers &&
                                   !settings.AutoDimension && session.ManualMainIds.Length > 0;
            var manualDimOnly = !session.HasBoundary &&
                VxtWorkflowEligibility.IsManualDimensionOnlyStart(settings) &&
                session.ManualMainIds.Length + session.ManualFurringIds.Length +
                session.ManualHangerIds.Length > 0;
            var dimPreviewFingerprint = VxtTransientPreview.Instance.LastManualDimensionFingerprint;
            if (!session.HasBoundary && !manualHangerOnly && !manualDimOnly)
            {
                doc.Editor.WriteMessage("\nHNL Tool - HCF: Chưa chọn biên trần. Nếu chỉ rải Ty trên Xương chính có sẵn, hãy tắt XC/XP, bật Ty rồi Tạo.");
                return;
            }

            if (!settings.IsValid(out var error))
            {
                doc.Editor.WriteMessage("\nHNL Tool - HCF: " + error);
                return;
            }

            if (manualDimOnly && string.IsNullOrEmpty(dimPreviewFingerprint))
            {
                doc.Editor.WriteMessage("\nHNL Tool - HCF: Chỉ ghi kích thước chưa có xem trước hợp lệ. Bấm Tạo để cập nhật hình xem trước.");
                return;
            }

            var db = doc.Database;
            if(VxtCadResources.NeedsDimensionResources(settings)&&HcfDimStyleChoice.IsCreate(settings.DimensionStyle))
            {
                try{using(var styleTr=db.TransactionManager.StartTransaction())
                    HcfDimStyles.RequirePreview(VxtTransientPreview.Instance.DimStyleStamp,db,styleTr,settings.DimensionStyle);}
                catch(System.Exception ex){doc.Editor.WriteMessage("\\nHNL Tool - HCF: "+ex.Message);return;}
            }
            VxtTransientPreview.Instance.Clear();
            var counts = new CreateCounts();
            var constraintReport = string.Empty;
            var manualNotchBoundaryCount = 0;
            VxtPreviewPlan diagnosticPlan = null;
            var committed = false;

            try
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var modelSpace = VxtSelectedBoundaryGuard.RequireModelSpace(db,tr);
                    VxtPreviewPlan plan;
                    if (session.HasBoundary)
                    {
                        var context = VxtLayoutContextFactory.Build(session, tr, settings);
                        plan = VxtMultiBoundaryPlanBuilder.Build(session.Boundaries, settings, context);
                    }
                    else
                    {
                        plan = new VxtPreviewPlan();
                    }

                    if (manualDimOnly)
                    {
                        var sourceDims = VxtManualExistingEngine.BuildBoundaryFreeDimensions(session, settings, tr);
                        if (sourceDims.Count == 0 ||
                            !string.Equals(VxtManualExistingEngine.DimensionFingerprint(sourceDims),
                                dimPreviewFingerprint, StringComparison.Ordinal))
                            throw new InvalidOperationException(
                                "Chỉ ghi kích thước đã đổi hình học từ lúc xem trước. Đã hoàn tác; hãy xem trước lại.");
                    }

                    diagnosticPlan = plan;
                    constraintReport = plan.Diagnostics.Any(x => x != null)
                        ? VxtConstraintReport.FormatSummary(plan.Diagnostics)
                        : string.Empty;
                    session.ViewModel?.SetConstraintDiagnostics(plan.Diagnostics);
                    manualNotchBoundaryCount = plan.Diagnostics
                        .Where(x => x != null && x.Kind == VxtConstraintKind.ManualMainRequiredWarning)
                        .Select(x => x.BoundaryIndex)
                        .Distinct()
                        .Count();

                    var hardDiagnostics = plan.Diagnostics.Where(x => x != null && x.IsHard).ToList();
                    var nonOverrideableHard = hardDiagnostics
                        .Where(x => !VxtConstraintOverridePolicy.IsManualOverrideAllowed(x))
                        .ToList();
                    if (nonOverrideableHard.Count > 0)
                    {
                        throw new InvalidOperationException(
                            "Có " + nonOverrideableHard.Count +
                            " lỗi bố trí không được phép bỏ qua. Tạo bị chặn.");
                    }

                    if (hardDiagnostics.Count > 0 && !allowConstraintOverride)
                    {
                        throw new InvalidOperationException(
                            "Có " + hardDiagnostics.Count +
                            " lỗi bố trí. Tạo chuẩn bị chặn để không vi phạm điều kiện Max/bội số. " +
                            "Có thể dùng 'Tạo có cảnh báo' nếu cần tạo đúng hình xem trước để chỉnh thủ công.");
                    }

                    if (hardDiagnostics.Count > 0 && allowConstraintOverride)
                    {
                        doc.Editor.WriteMessage(
                            "\nHNL Tool - HCF: TẠO CÓ CẢNH BÁO - đang tạo đúng hình xem trước với " +
                            hardDiagnostics.Count +
                            " lỗi bố trí cần chỉnh thủ công sau khi tạo.");
                    }

                    ValidateRequiredResources(settings, plan, session, db, tr);
                    var mainSourceLayer=settings.DrawMain&&settings.UseDynamicMainBlock&&plan.Lines.Any(x=>x.Kind==PreviewLineKind.Main)
                        ?VxtCadResources.ResolveNamedBlockSourceLayer(db,tr,session,"Main",settings.MainBlockName):ObjectId.Null;
                    var furringSourceLayer=settings.DrawFurring&&settings.UseDynamicFurringBlock&&plan.Lines.Any(x=>x.Kind==PreviewLineKind.Furring)
                        ?VxtCadResources.ResolveNamedBlockSourceLayer(db,tr,session,"Furring",settings.FurringBlockName):ObjectId.Null;
                    var hangerSourceLayer=settings.DrawHangers&&(plan.HangerPoints.Count>0||(!settings.DrawMain&&session.ManualMainIds.Length>0))
                        ?VxtCadResources.ResolveNamedBlockSourceLayer(db,tr,session,"Hanger",settings.HangerBlockName):ObjectId.Null;
                    VxtCadResources.EnsureAll(db,tr,settings,!mainSourceLayer.IsNull,!furringSourceLayer.IsNull,!hangerSourceLayer.IsNull);

                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(modelSpace, OpenMode.ForWrite);
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);

                    var mainLayer = settings.DrawMain ? (!mainSourceLayer.IsNull?mainSourceLayer:lt[settings.MainLayer]) : ObjectId.Null;
                    var furringLayer = settings.DrawFurring ? (!furringSourceLayer.IsNull?furringSourceLayer:lt[settings.FurringLayer]) : ObjectId.Null;
                    var hangerLayer = settings.DrawHangers ? (!hangerSourceLayer.IsNull?hangerSourceLayer:lt[settings.HangerLayer]) : ObjectId.Null;
                    var dimLayer = VxtCadResources.NeedsDimensionResources(settings)
                        ? lt[settings.DimensionLayer]
                        : ObjectId.Null;

                    var mainBlockRequested = settings.DrawMain && settings.UseDynamicMainBlock;
                    var furringBlockRequested = settings.DrawFurring && settings.UseDynamicFurringBlock;
                    var mainBlockAvailable = mainBlockRequested &&
                                             !string.IsNullOrWhiteSpace(settings.MainBlockName) &&
                                             bt.Has(settings.MainBlockName);
                    var furringBlockAvailable = furringBlockRequested &&
                                                !string.IsNullOrWhiteSpace(settings.FurringBlockName) &&
                                                bt.Has(settings.FurringBlockName);
                    var mainBlockId = mainBlockAvailable ? bt[settings.MainBlockName] : ObjectId.Null;
                    var furringBlockId = furringBlockAvailable ? bt[settings.FurringBlockName] : ObjectId.Null;

                    foreach (var item in plan.Lines)
                    {
                        if (item.Kind == PreviewLineKind.Main)
                        {
                            var blockDone = mainBlockAvailable &&
                                            AppendMemberBlock(ms, tr, db, mainBlockId, settings.MainBlockName,
                                                item, mainLayer, session, allowConstraintOverride, counts.MemberWarnings, ref counts.Main, ref counts.ContactFits);
                            if (!blockDone)
                            {
                                if (mainBlockRequested)
                                    throw new InvalidOperationException("XC: Không xác minh được Block động '" +
                                        settings.MainBlockName + "'. Đã hoàn tác, không đổi thành Polyline.");
                                AppendPolyline(ms, tr, db, item, mainLayer, ref counts.Main);
                            }
                        }
                        else if (item.Kind == PreviewLineKind.Furring)
                        {
                            var priorFootprintFallbacks = counts.FootprintFallbacks;
                            var blockDone = furringBlockAvailable &&
                                            AppendMemberBlock(ms, tr, db, furringBlockId, settings.FurringBlockName,
                                                item, furringLayer, session, allowConstraintOverride, counts.MemberWarnings, ref counts.Furring, ref counts.ContactFits);
                            if (!blockDone)
                            {
                                if (furringBlockRequested)
                                    throw new InvalidOperationException("XP: Không xác minh được Block động '" +
                                        settings.FurringBlockName + "'. Đã hoàn tác, không đổi thành Polyline/MLINE.");
                                if (counts.FootprintFallbacks > priorFootprintFallbacks ||
                                    !TryAppendFurringMline(ms, tr, db, item, furringLayer, session, ref counts.FootprintFallbacks))
                                    AppendPolyline(ms, tr, db, item, furringLayer, ref counts.Furring);
                                else
                                    counts.Furring++;
                            }
                        }
                    }

                    if (settings.DrawHangers && plan.HangerPoints.Count > 0)
                    {
                        var hangerBlockId = bt[settings.HangerBlockName];
                        foreach (var point in plan.HangerPoints)
                        {
                            var br = new BlockReference(ToPoint3d(point), hangerBlockId)
                            {
                                Rotation = ResolveHangerRotation(plan, point)
                            };
                            br.SetDatabaseDefaults(db);
                            VxtCadResources.ApplyBlockLayer(db,tr,br,hangerLayer);
                            ms.AppendEntity(br);
                            tr.AddNewlyCreatedDBObject(br, true);
                            counts.Hangers++;
                        }
                    }

                    var dimStyleId=ObjectId.Null;
                    if (settings.AutoDimension && plan.Dimensions.Count > 0)
                    {
                        dimStyleId = HcfDimStyles.Resolve(db,tr,settings.DimensionStyle,true);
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
                            VxtCadResources.ApplyByLayer(dim, dimLayer);
                            ms.AppendEntity(dim);
                            tr.AddNewlyCreatedDBObject(dim, true);
                            counts.Dimensions++;
                        }
                    }

                    ValidatePlanMaterializationParity(settings, plan, counts);

                    var manualCounts = VxtManualExistingEngine.Append(
                        db, tr, ms, bt, lt, dst, session, settings,dimStyleId,hangerLayer);
                    counts.Hangers += manualCounts.Hangers;
                    counts.Dimensions += manualCounts.Dimensions;

                    tr.Commit();
                    committed = true;
                    if(counts.Main+counts.Furring+counts.Hangers+counts.Dimensions>0)session.PointPickSnapshot?.MarkCreated();
                    session.Settings = settings.Clone();
                }

                session.ViewModel?.ClearCreateWarning();
                if(counts.Dimensions>0&&HcfDimStyleChoice.IsCreate(settings.DimensionStyle))
                {
                    settings.DimensionStyle=HcfDimStyleChoice.DimName;session.Settings.DimensionStyle=HcfDimStyleChoice.DimName;
                    session.ViewModel?.UseCreatedDimStyle();
                }
                var committedOverrideDiagnostics = diagnosticPlan == null
                    ? new List<VxtConstraintDiagnostic>()
                    : diagnosticPlan.Diagnostics
                        .Where(x => x != null && x.IsHard &&
                                    VxtConstraintOverridePolicy.IsManualOverrideAllowed(x))
                        .ToList();

                VxtDiagnosticService.RecordCreateSuccess(
                    settings, counts.Main, counts.Furring, counts.Hangers, counts.Dimensions,
                    allowConstraintOverride && (committedOverrideDiagnostics.Count > 0 || counts.MemberWarnings.Count > 0),
                    committedOverrideDiagnostics, counts.MemberWarnings);

                var fallbackWarning = BuildFallbackWarning(counts);
                doc.Editor.WriteMessage(
                    "\nHNL Tool - HCF: Đã tạo thành công " + counts.Main + " Xương chính, " +
                    counts.Furring + " Xương phụ, " + counts.Hangers + " Ty treo, " +
                    counts.Dimensions + " Dim. Dùng UNDO để hoàn tác toàn bộ thao tác tạo." +
                    fallbackWarning +
                    (counts.ContactFits > 0 ? " Đã căn sát biên " + counts.ContactFits + " thanh trong sai số 0,1 mm." : string.Empty) +
                    BuildManualNotchWarning(manualNotchBoundaryCount) +
                    (allowConstraintOverride && committedOverrideDiagnostics.Count > 0
                        ? " | TẠO CÓ CẢNH BÁO: đã tạo với " + committedOverrideDiagnostics.Count +
                          " lỗi bố trí; cần chỉnh thủ công trước khi phát hành bản vẽ."
                        : string.Empty) +
                    (string.IsNullOrWhiteSpace(constraintReport)
                        ? string.Empty
                        : " | Kiểm tra bố trí: " + constraintReport));

                if (counts.MemberWarnings.Count > 0)
                {
                    doc.Editor.WriteMessage("\nHNL Tool - HCF: TẠO CÓ CẢNH BÁO: " + counts.MemberWarnings.Count +
                        " Block XC/XP có hình bao cần kiểm tra trước khi sử dụng. Giữ đúng tim, chiều dài và Block; không đổi Polyline.");
                    foreach (var warning in counts.MemberWarnings) doc.Editor.WriteMessage("\n  - " + warning);
                }

                if(session.PointPickSnapshot?.Created==true)
                {
                    VxtTransientPreview.Instance.Clear();
                    session.ViewModel?.SetPreviewError("Đã tạo vùng Chọn điểm. Chọn lại vùng nếu muốn tạo tiếp, tránh trùng.");
                }
                else if (session.HasBoundary) VxtTransientPreview.Instance.Refresh();
                else VxtTransientPreview.Instance.Clear();
                if (counts.MemberWarnings.Count > 0)
                    session.ViewModel?.SetPreviewError("Đã tạo với " + counts.MemberWarnings.Count +
                        " Block có hình bao cần kiểm tra. Xem chi tiết tại dòng lệnh; không bấm Tạo lại.");
            }
            catch (System.Exception ex)
            {
                if (committed)
                {
                    // A notification/preview refresh after Commit cannot undo the
                    // transaction. Never encourage a duplicate Create by claiming rollback.
                    doc.Editor.WriteMessage("\nHNL Tool - HCF: Đã tạo và lưu đối tượng; lỗi cập nhật giao diện sau khi tạo: " +
                        ex.Message + ". Không bấm Tạo lại; UNDO nếu cần hoàn tác.");
                    return;
                }
                var diagnosticPath = VxtDiagnosticService.CaptureCreateFailure(
                    settings, ex, "VxtCreateEngine.Execute", diagnosticPlan);

                doc.Editor.WriteMessage(
                    "\nHNL Tool - HCF: Không tạo được khung xương. Đã hoàn tác toàn bộ. " + ex.Message +
                    (string.IsNullOrWhiteSpace(diagnosticPath) ? string.Empty : " | Diagnostic: " + diagnosticPath));
                session.ViewModel?.SetPreviewError(
                    "Tạo thất bại - đã hoàn tác. Tệp chẩn đoán ZIP đã được ghi tự động.");
                // Restore the transient preview after rollback, but do not print the same
                // constraint summary a second time; the Create failure line already explains the block.
                try { if (session.HasBoundary) VxtTransientPreview.Instance.Refresh(writeConstraintSummary: false); } catch { }
                if (ex is NativeFootprintWarningException)
                    session.ViewModel?.SetNativeFootprintWarning();
            }
        }

        private static void ValidatePlanMaterializationParity(
            VxtSettings settings,
            VxtPreviewPlan plan,
            CreateCounts counts)
        {
            var metrics = VxtFinalPlanMetrics.FromPlan(plan);
            var expectedMain = settings.DrawMain ? metrics.MainCount : 0;
            var expectedFurring = settings.DrawFurring ? metrics.FurringCount : 0;
            var expectedHangers = settings.DrawHangers ? metrics.HangerCount : 0;
            var expectedDimensions = settings.AutoDimension ? metrics.DimensionCount : 0;

            if (counts.Main == expectedMain &&
                counts.Furring == expectedFurring &&
                counts.Hangers == expectedHangers &&
                counts.Dimensions == expectedDimensions)
                return;

            throw new InvalidOperationException(
                "Kiểm tra sự khớp giữa xem trước và tạo: xem trước XC=" + expectedMain +
                ", XP=" + expectedFurring +
                ", Ty=" + expectedHangers +
                ", Dim=" + expectedDimensions +
                " nhưng Create đã materialize XC=" + counts.Main +
                ", XP=" + counts.Furring +
                ", Ty=" + counts.Hangers +
                ", Dim=" + counts.Dimensions + ". Đã hoàn tác để tránh tạo bản vẽ khác xem trước.");
        }

        private static string BuildManualNotchWarning(int boundaryCount)
        {
            return boundaryCount <= 0
                ? string.Empty
                : " Cảnh báo: Có " + boundaryCount +
                  " mảng cạnh khuyết cần bổ sung XC thủ công. Bấm Mxx trong Kiểm tra bố trí để xác định vị trí.";
        }

        private static string BuildFallbackWarning(CreateCounts counts)
        {
            if (counts == null || (counts.MainFallbacks <= 0 && counts.FurringFallbacks <= 0 && counts.FootprintFallbacks <= 0))
                return string.Empty;

            var parts = new List<string>();
            if (counts.MainFallbacks > 0)
                parts.Add("XC " + counts.MainFallbacks);
            if (counts.FurringFallbacks > 0)
                parts.Add("XP " + counts.FurringFallbacks);
            return (parts.Count > 0
                       ? " Cảnh báo: Block động không dùng được cho " + string.Join(", ", parts) +
                         "; HNL Tool đã dùng hình học dự phòng an toàn."
                       : string.Empty) +
                   (counts.FootprintFallbacks > 0
                       ? " Có " + counts.FootprintFallbacks + " Block XC/XP hoặc MLine XP vượt biên hay chưa xác minh được hình học; giữ nguyên đoạn tim xem trước bằng Polyline."
                       : string.Empty);
        }

        private static void ValidateRequiredResources(VxtSettings settings, VxtPreviewPlan plan, VxtSession session, Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var needsManualHangers = settings.DrawHangers && !settings.DrawMain && session.ManualMainIds.Length > 0;
            if (settings.DrawHangers && (plan.HangerPoints.Count > 0 || needsManualHangers) &&
                (string.IsNullOrWhiteSpace(settings.HangerBlockName) || !bt.Has(settings.HangerBlockName)))
                throw new InvalidOperationException("Không tìm thấy Block Ty treo '" + settings.HangerBlockName + "'. Hãy chọn Block Ty trước khi tạo.");

            var needsPlanDimensions = settings.AutoDimension && plan.Dimensions.Count > 0;
            var needsManualDimensions = settings.AutoDimension && (session.HasBoundary ||
                VxtWorkflowEligibility.IsManualDimensionOnlyStart(settings)) &&
                                        ((settings.DimMain && !settings.DrawMain && session.ManualMainIds.Length > 0) ||
                                         (settings.DimFurring && !settings.DrawFurring && session.ManualFurringIds.Length > 0) ||
                                         (settings.DimHanger && !settings.DrawHangers && session.ManualHangerIds.Length > 0));
            if (needsPlanDimensions || needsManualDimensions)
                HcfDimStyles.Resolve(db,tr,settings.DimensionStyle,false);
        }

        private static bool AppendMemberBlock(
            BlockTableRecord ms,
            Transaction tr,
            Database db,
            ObjectId blockId,
            string effectiveName,
            PreviewLine item,
            ObjectId layerId,
            VxtSession session,
            bool allowConstraintOverride,
            List<string> memberWarnings,
            ref int count,
            ref int contactFits)
        {
            var start = ToPoint3d(item.A);
            var end = ToPoint3d(item.B);
            var vector = end - start;
            if (vector.Length <= 1e-9) return false;

            var br = new BlockReference(start, blockId)
            {
                Rotation = Math.Atan2(vector.Y, vector.X)
            };
            br.SetDatabaseDefaults(db);
            VxtCadResources.ApplyBlockLayer(db,tr,br,layerId);
            ms.AppendEntity(br);
            tr.AddNewlyCreatedDBObject(br, true);

            var mode = VxtDynamicBlockAdapter.ApplyMemberLength(br, effectiveName, vector.Length);
            if (string.Equals(mode, "unchanged", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mode, "none", StringComparison.OrdinalIgnoreCase))
            {
                try { br.Erase(); } catch { }
                return false;
            }

            if (!VxtDynamicBlockAdapter.TryAlignEvaluatedMember(br, start, end, out var anchorDetail))
                throw new InvalidOperationException("Block động '" + effectiveName +
                    "': Không căn được hai đầu theo xem trước. " + anchorDetail +
                    " Đã hoàn tác, không đổi Block thành Polyline.");

            if (!IsMemberFootprintSafe(br, session))
            {
                // At a nearly perpendicular sloped boundary, a rectangular profile
                // may contact one corner outside even though both centerline endpoints
                // are exact. Retry a symmetric fit within the existing 0.1 mm length
                // tolerance. Normal Create never waives the strict check.
                // Warning mode preserves the original exact evaluated member.
                var fit = false;
                var dir = vector.GetNormal();
                foreach (var inset in allowConstraintOverride ? new double[0] : new[] { 0.01, 0.025, 0.05 })
                {
                    if (vector.Length - 2 * inset <= VxtDynamicMemberAnchor.EndpointTolerance) break;
                    var newStart = start + dir * inset;
                    var newEnd = end - dir * inset;
                    br.Position = newStart;
                    var retryMode = VxtDynamicBlockAdapter.ApplyMemberLength(br, effectiveName, vector.Length - 2 * inset);
                    if (retryMode != mode) break;
                    if (!VxtDynamicBlockAdapter.TryAlignEvaluatedMember(br, newStart, newEnd, out var retryDetail))
                        break;
                    if (!VxtDynamicBlockAdapter.TryGetAlignedBounds(br, out var measured))
                        break;
                    // Ensure actual endpoints remain within the ORIGINAL Preview tolerance.
                    var originalOffset = (br.Position - start).DotProduct(dir);
                    if (!VxtDynamicMemberAnchor.VerifyEndpoints(
                        measured.MinPoint.X - br.Position.X, measured.MaxPoint.X - br.Position.X,
                        originalOffset, vector.Length)) break;
                    if (!IsMemberFootprintSafe(br, session)) continue;
                    fit = true;
                    contactFits++;
                    break;
                }
                if (!fit)
                {
                    // Retry attempts may have shortened/moved the native reference.
                    // Restore the exact preview segment, re-evaluate and verify the
                    // native member before any override; no partial or synthetic block.
                    var restoredMode = mode;
                    if (!allowConstraintOverride)
                    {
                        br.Position = start;
                        restoredMode = VxtDynamicBlockAdapter.ApplyMemberLength(br, effectiveName, vector.Length);
                    }
                    if (restoredMode != mode ||
                        !VxtDynamicBlockAdapter.TryAlignEvaluatedMember(br, start, end, out anchorDetail) ||
                        !TryVerifyWarningGeometry(br, vector.Length, out var nativeDetail))
                        throw new InvalidOperationException("Block động '" + effectiveName +
                            "': Không xác minh được hình học native/chiều dài sau khi khôi phục. " +
                            anchorDetail + " Đã hoàn tác; không cho phép bỏ qua.");
                    if (!IsEntityFootprintSafe(br, br.Position, br.Rotation, session, out var reason))
                    {
                        var detail = item.Kind + " '" + effectiveName + "' " +
                            "(" + start.X.ToString("0.###") + "," + start.Y.ToString("0.###") + ") → (" +
                            end.X.ToString("0.###") + "," + end.Y.ToString("0.###") + "): " +
                            reason + " " + anchorDetail + " " + nativeDetail;
                        if (!allowConstraintOverride)
                            throw new NativeFootprintWarningException(detail +
                                " Tạo chuẩn đã hoàn tác. Có thể chọn Tạo có cảnh báo để kiểm tra/chỉnh thủ công.");
                        memberWarnings.Add(detail);
                    }
                }
            }

            count++;
            return true;
        }

        private sealed class NativeFootprintWarningException : InvalidOperationException
        {
            public NativeFootprintWarningException(string message) : base(message) { }
        }

        private static bool TryVerifyWarningGeometry(BlockReference br, double length, out string detail)
        {
            detail = string.Empty;
            try
            {
                if (!VxtDynamicBlockAdapter.TryGetAlignedBounds(br, out var aligned)) return false;
                var actual = br.GeometricExtents;
                var origin = br.Position;
                if (!VxtMemberWarningPolicy.IsFiniteOrdered(actual.MinPoint.X, actual.MaxPoint.X) ||
                    !VxtMemberWarningPolicy.IsFiniteOrdered(actual.MinPoint.Y, actual.MaxPoint.Y) ||
                    !VxtMemberWarningPolicy.IsFiniteOrdered(actual.MinPoint.Z, actual.MaxPoint.Z) ||
                    !VxtMemberWarningPolicy.IsBoundedAlignedGeometry(length,
                    aligned.MaxPoint.X - aligned.MinPoint.X,
                    aligned.MinPoint.Y-origin.Y, aligned.MaxPoint.Y-origin.Y,
                    aligned.MinPoint.Z-origin.Z, aligned.MaxPoint.Z-origin.Z)) return false;
                detail = "Hình bao aligned (Y " + (aligned.MinPoint.Y-origin.Y).ToString("0.###") +
                    " … " + (aligned.MaxPoint.Y-origin.Y).ToString("0.###") + "); WCS " +
                    actual.MinPoint.ToString() + " → " + actual.MaxPoint.ToString() + ".";
                return true;
            }
            catch { return false; }
        }

        private static bool IsMemberFootprintSafe(BlockReference br, VxtSession session)
        {
            try
            {
                if (Math.Abs(br.Normal.Z - 1.0) > 1e-8) return false;
                return IsEntityFootprintSafe(br, br.Position, br.Rotation, session);
            }
            catch { return false; }
        }

        private static bool IsEntityFootprintSafe(Entity entity, Point3d origin, double axisAngle, VxtSession session) => IsEntityFootprintSafe(entity, origin, axisAngle, session, out _);

        private static bool IsEntityFootprintSafe(Entity entity, Point3d origin, double axisAngle, VxtSession session, out string reason)
        {
            reason = "Chưa xác minh hình bao.";
            try
            {
                if (session == null || !session.HasBoundary) return false;
                var toLocalAxes = Matrix3d.Rotation(-axisAngle, Vector3d.ZAxis, origin);
                var toWorldAxes = toLocalAxes.Inverse();
                // Use a rotated evaluated reference, not projection of its WCS box.
                // A world-aligned rectangle is too conservative along rotated members.
                if (!VxtDynamicBlockAdapter.TryGetAlignedEntityBounds(entity, origin, axisAngle, out var ext))
                    return false;
                if (ext.MaxPoint.X - ext.MinPoint.X <= 1e-8 ||
                    ext.MaxPoint.Y < ext.MinPoint.Y) return false;
                // Only exactly zero evaluated span qualifies as the line case.
                // Preserve even very small positive width as a real footprint.
                var lineLike = ext.MaxPoint.Y == ext.MinPoint.Y;
                var z = origin.Z;
                var worldCorners = new[]
                {
                    new Point3d(ext.MinPoint.X, ext.MinPoint.Y, z).TransformBy(toWorldAxes),
                    new Point3d(ext.MaxPoint.X, ext.MinPoint.Y, z).TransformBy(toWorldAxes),
                    new Point3d(ext.MaxPoint.X, ext.MaxPoint.Y, z).TransformBy(toWorldAxes),
                    new Point3d(ext.MinPoint.X, ext.MaxPoint.Y, z).TransformBy(toWorldAxes)
                };
                // Refuse a stale/undersized clone extent after dynamic evaluation.
                var actual = entity.GeometricExtents;
                const double eps = 1e-7;
                if (!VxtMemberWarningPolicy.IsFiniteOrdered(actual.MinPoint.X,actual.MaxPoint.X) ||
                    !VxtMemberWarningPolicy.IsFiniteOrdered(actual.MinPoint.Y,actual.MaxPoint.Y) ||
                    !VxtMemberWarningPolicy.IsFiniteOrdered(actual.MinPoint.Z,actual.MaxPoint.Z)) return false;
                if (lineLike && (Math.Abs(actual.MinPoint.Z-z)>eps || Math.Abs(actual.MaxPoint.Z-z)>eps))
                    return false;
                if (actual.MinPoint.X < worldCorners.Min(p => p.X) - eps ||
                    actual.MaxPoint.X > worldCorners.Max(p => p.X) + eps ||
                    actual.MinPoint.Y < worldCorners.Min(p => p.Y) - eps ||
                    actual.MaxPoint.Y > worldCorners.Max(p => p.Y) + eps) return false;
                var footprint = lineLike ? null : new Boundary2(worldCorners.Select(p => new Point2(p.X, p.Y)));
                var segmentA = new Point2(worldCorners[0].X,worldCorners[0].Y);
                var segmentB = new Point2(worldCorners[1].X,worldCorners[1].Y);
                var safeRegions = 0;
                for (var i = 0; i < session.Boundaries.Count; i++)
                {
                    IReadOnlyList<Boundary2> holes = i < session.BoundaryHoleGroups.Count
                        ? session.BoundaryHoleGroups[i] : null;
                    if (lineLike
                        ? VxtMemberFootprintSafety.IsSegmentContained(segmentA,segmentB,session.Boundaries[i],holes)
                        : VxtMemberFootprintSafety.IsContained(footprint, session.Boundaries[i], holes))
                        safeRegions++;
                }
                // Ambiguous overlapping ownership is not resolved by the center point.
                if (safeRegions == 0) reason = "Hình bao bảo thủ vượt biên/lỗ.";
                else if (safeRegions > 1) reason = "Hình bao thuộc nhiều biên chồng nhau; chưa xác minh duy nhất.";
                return safeRegions == 1;
            }
            catch
            {
                // Unavailable evaluated extents or transform: no unsafe block.
                return false;
            }
        }

        private static void AppendPolyline(
            BlockTableRecord ms,
            Transaction tr,
            Database db,
            PreviewLine item,
            ObjectId layerId,
            ref int count)
        {
            var pl = new Polyline(2);
            pl.SetDatabaseDefaults(db);
            pl.AddVertexAt(0, new Point2d(item.A.X, item.A.Y), 0.0, 0.0, 0.0);
            pl.AddVertexAt(1, new Point2d(item.B.X, item.B.Y), 0.0, 0.0, 0.0);
            VxtCadResources.ApplyByLayer(pl, layerId);
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            count++;
        }

        private static bool TryAppendFurringMline(
            BlockTableRecord ms,
            Transaction tr,
            Database db,
            PreviewLine item,
            ObjectId layerId,
            VxtSession session,
            ref int footprintFallbacks)
        {
            Mline ml = null;
            bool appended = false;
            try
            {
                var styleId = EnsureXp35Style(db, tr);
                if (styleId.IsNull) return false;

                ml = new Mline
                {
                    Style = styleId,
                    Scale = 1.0,
                    Justification = MlineJustification.Zero,
                    Normal = Vector3d.ZAxis
                };
                ml.SetDatabaseDefaults(db);
                VxtCadResources.ApplyByLayer(ml, layerId);
                ml.AppendSegment(ToPoint3d(item.A));
                ml.AppendSegment(ToPoint3d(item.B));
                ms.AppendEntity(ml);
                appended = true;
                tr.AddNewlyCreatedDBObject(ml, true);
                if (!IsEntityFootprintSafe(ml, ToPoint3d(item.A),
                    Math.Atan2(item.B.Y - item.A.Y, item.B.X - item.A.X), session))
                {
                    ml.Erase();
                    footprintFallbacks++;
                    return false;
                }
                return true;
            }
            catch
            {
                // Do not allow an already appended failed MLine and its Polyline
                // fallback to coexist. An erase error propagates to rollback.
                if (appended)
                {
                    if (!ml.IsErased) ml.Erase();
                }
                else ml?.Dispose();
                return false;
            }
        }

        private static ObjectId EnsureXp35Style(Database db, Transaction tr)
        {
            const string dictionaryName = "ACAD_MLINESTYLE";
            const string styleName = "XP_35";
            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (!nod.Contains(dictionaryName)) return ObjectId.Null;
            var dict = (DBDictionary)tr.GetObject(nod.GetAt(dictionaryName), OpenMode.ForRead);
            if (dict.Contains(styleName)) return dict.GetAt(styleName);

            try { db.LoadLineTypeFile("ACAD_ISO10W100", "acadiso.lin"); } catch { }
            var ltypes = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            var byLayerId = ltypes.Has("ByLayer") ? ltypes["ByLayer"] : db.Celtype;
            var centerId = ltypes.Has("ACAD_ISO10W100") ? ltypes["ACAD_ISO10W100"] : byLayerId;

            dict.UpgradeOpen();
            var style = new MlineStyle
            {
                Name = styleName,
                Description = "HNL Tool - Xương Phụ 35mm",
                StartAngle = Math.PI * 0.5,
                EndAngle = Math.PI * 0.5
            };
            style.Elements.Add(new MlineStyleElement(17.5, Color.FromColorIndex(ColorMethod.ByAci, 256), byLayerId), true);
            style.Elements.Add(new MlineStyleElement(0.0, Color.FromColorIndex(ColorMethod.ByAci, 9), centerId), false);
            style.Elements.Add(new MlineStyleElement(-17.5, Color.FromColorIndex(ColorMethod.ByAci, 256), byLayerId), false);
            var id = dict.SetAt(styleName, style);
            tr.AddNewlyCreatedDBObject(style, true);
            return id;
        }

        private static double ResolveHangerRotation(VxtPreviewPlan plan, Point2 point)
        {
            var nearest = plan.Lines
                .Where(x => x.Kind == PreviewLineKind.Main)
                .Select(x => new { Line = x, Distance = DistanceToSegment(point, x.A, x.B) })
                .OrderBy(x => x.Distance)
                .FirstOrDefault();
            return nearest == null ? 0.0 : Math.Atan2(nearest.Line.B.Y - nearest.Line.A.Y, nearest.Line.B.X - nearest.Line.A.X);
        }

        private static double DistanceToSegment(Point2 p, Point2 a, Point2 b)
        {
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var l2 = dx * dx + dy * dy;
            if (l2 <= 1e-12) return p.DistanceTo(a);
            var t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2;
            t = Math.Max(0.0, Math.Min(1.0, t));
            return p.DistanceTo(new Point2(a.X + t * dx, a.Y + t * dy));
        }

        private static Point3d ToPoint3d(Point2 p) => new Point3d(p.X, p.Y, 0.0);

        private sealed class CreateCounts
        {
            public int Main;
            public int Furring;
            public int Hangers;
            public int Dimensions;
            public int MainFallbacks;
            public int FurringFallbacks;
            public int FootprintFallbacks;
            public int ContactFits;
            public readonly List<string> MemberWarnings = new List<string>();
        }
    }
}
