using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;

using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.AutoCAD
{
    /// <summary>
    /// Restores the create-time questions that VXT V6.7.2 asked after its DCL closed.
    /// Keeping these prompts in the AutoCAD bridge lets Core stay deterministic while the
    /// workflow remains familiar to users of the original Lisp.
    /// </summary>
    internal static class VxtLegacyParityCoordinator
    {
        public static void ExecuteCreate(bool allowConstraintOverride = false)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var session = VxtSession.Current;
            var settings = session.ViewModel != null ? session.ViewModel.Snapshot() : session.Settings.Clone();
            session.Settings = settings;
            var ed = doc.Editor;

            if (!VxtWorkflowEligibility.HasAnyTask(settings))
            {
                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Không có tính năng nào được chọn.");
                return;
            }

            var noBoundaryDimOnly = !session.HasBoundary &&
                VxtWorkflowEligibility.IsManualDimensionOnlyStart(settings);
            if (noBoundaryDimOnly &&
                session.ManualMainIds.Length + session.ManualFurringIds.Length +
                session.ManualHangerIds.Length > 0 &&
                !string.IsNullOrEmpty(VxtTransientPreview.Instance.LastManualDimensionFingerprint))
            {
                // Second click creates only after the same no-boundary DIM geometry was Previewed.
                VxtCreateEngine.Execute(allowConstraintOverride);
                return;
            }

            if (settings.MainDirection == MainDirectionMode.Auto &&
                (settings.DrawMain || settings.DrawFurring || settings.AutoDimension) &&
                !noBoundaryDimOnly && !settings.AutoShadowlineConfigured)
            {
                // Normally Shadowline is configured beforehand with the single "Thiết lập"
                // button beside Hướng bố trí. Ask only when the user forgot to configure it.
                if (!ConfigureAutoShadowlineInteractive(settings, refreshPreview: false, fallbackFromCreate: true))
                    return;

                settings = session.ViewModel != null ? session.ViewModel.Snapshot() : session.Settings.Clone();
                session.Settings = settings;
            }

            if (session.HasBoundary && settings.AskDirectionEachRegion &&
                settings.MainDirection != MainDirectionMode.RectangleRegions &&
                settings.MainDirection != MainDirectionMode.PolylinePath &&
                VxtWorkflowEligibility.NeedsFurringStartSide(settings))
            {
                if (!PromptFurringStartSides(doc, session, settings)) return;
                VxtTransientPreview.Instance.Refresh();
            }
            else if (!settings.AskDirectionEachRegion ||
                     settings.MainDirection == MainDirectionMode.RectangleRegions ||
                     settings.MainDirection == MainDirectionMode.PolylinePath)
            {
                session.BoundaryFurringFromFarEdges.Clear();
            }

            session.ManualMainIds = Array.Empty<ObjectId>();
            session.ManualFurringIds = Array.Empty<ObjectId>();
            session.ManualHangerIds = Array.Empty<ObjectId>();
            session.ManualHangerReverseHorizontal = false;
            session.ManualHangerReverseVertical = false;

            if (!settings.DrawMain && (settings.DrawHangers || (settings.AutoDimension && settings.DimMain)))
            {
                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã tắt Rải Xương Chính. Quét chọn Xương Chính có sẵn để rải Ty hoặc Dim.");
                if (!TrySelectExisting(ed, "LINE,LWPOLYLINE,POLYLINE,MLINE,INSERT", out var ids)) return;
                session.ManualMainIds = ids;
            }

            if (!settings.DrawFurring && settings.AutoDimension && settings.DimFurring)
            {
                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã tắt Rải Xương Phụ. Quét chọn Xương Phụ có sẵn để ghi kích thước.");
                if (!TrySelectExisting(ed, "LINE,LWPOLYLINE,POLYLINE,MLINE,INSERT", out var ids)) return;
                session.ManualFurringIds = ids;
            }

            if (!settings.DrawHangers && settings.AutoDimension && settings.DimHanger)
            {
                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Đã tắt Rải Ty. Quét chọn Ty treo có sẵn để ghi kích thước.");
                if (!TrySelectExisting(ed, "INSERT", out var ids)) return;
                session.ManualHangerIds = ids;
            }

            if (!settings.DrawMain && settings.DrawHangers &&
                settings.HangerLayout == HangerLayoutMode.OneSideFollowFurring && session.ManualMainIds.Length > 0)
            {
                if (!PromptManualHangerDirections(doc, session, settings))
                {
                    ed.WriteMessage("\nHNL Tool - HCF: Đã hủy chọn hướng dồn Ty; không tạo đối tượng.");
                    return;
                }
            }

            // A DIM-only request must not silently succeed with zero new dimensions
            // when Enter was used to skip all existing XC/XP/Ty source selections.
            if (settings.AutoDimension && !settings.DrawMain && !settings.DrawFurring &&
                !settings.DrawHangers && session.ManualMainIds.Length == 0 &&
                session.ManualFurringIds.Length == 0 && session.ManualHangerIds.Length == 0)
            {
                ed.WriteMessage("\nHNL Tool - HCF: Chưa chọn XC, XP hoặc Ty có sẵn để ghi DIM. Không tạo đối tượng nào.");
                return;
            }

            if (noBoundaryDimOnly)
            {
                // First click selects real members and previews. The second click commits.
                VxtTransientPreview.Instance.Refresh();
                if (VxtTransientPreview.Instance.LastRenderedDimensionCount == 0)
                {
                    ed.WriteMessage("\nHNL Tool - HCF: Không đủ ít nhất hai tim hợp lệ để DIM. Không tạo.");
                    return;
                }
                ed.WriteMessage("\nHNL Tool - HCF: Đã xem trước " +
                    VxtTransientPreview.Instance.LastRenderedDimensionCount +
                    " DIM từ XC/XP/Ty có sẵn. Kiểm tra rồi bấm Tạo lần nữa.");
                return;
            }

            if (settings.DrawHangers && !HasBlock(doc.Database, settings.HangerBlockName))
            {
                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Không tìm thấy Block Ty treo '" +
                                settings.HangerBlockName + "'. Không tạo đối tượng nào.");
                return;
            }

            if (!session.HasBoundary && VxtWorkflowEligibility.IsManualHangerOnlyStart(settings) &&
                session.ManualMainIds.Length == 0)
            {
                ed.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Chưa chọn Xương Chính có sẵn để rải Ty. Không tạo đối tượng nào.");
                return;
            }

            VxtCreateEngine.Execute(allowConstraintOverride);
        }

        internal static bool ConfigureAutoShadowlineInteractive(VxtSettings settings = null, bool refreshPreview = true, bool fallbackFromCreate = false)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return false;

            var session = VxtSession.Current;
            settings = settings ?? (session.ViewModel != null ? session.ViewModel.Snapshot() : session.Settings.Clone());
            settings.MainDirection = MainDirectionMode.Auto;

            var defaultKeyword = settings.AutoShadowline ? "Co" : "Khong";
            var prefix = fallbackFromCreate
                ? VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chưa thiết lập hướng tự động. Trần có khe âm không? ", "\nHNL Tool - Ceiling Framing Pro: Auto direction not configured. Is there a shadow gap? ")
                : VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro - Thiết lập hướng tự động: Trần có khe âm không? ", "\nHNL Tool - Ceiling Framing Pro - Auto direction: Is there a shadow gap? ");
            var options = new PromptKeywordOptions(prefix) { AllowNone = true };
            if (VxtLanguage.Instance.IsEnglish)
            {
                options.Keywords.Add("Co", "Yes", "Yes");
                options.Keywords.Add("Khong", "No", "No");
            }
            else
            {
                options.Keywords.Add("Co", "Co", "Có");
                options.Keywords.Add("Khong", "Khong", "Không");
                // Keep legacy Y/N keyboard input hidden from the Vietnamese choices.
                options.Keywords.Add("Yes", "Yes", "Yes", false, true);
                options.Keywords.Add("No", "No", "No", false, true);
            }
            options.Keywords.Default = defaultKeyword;

            var result = doc.Editor.GetKeywords(options);
            if (result.Status != PromptStatus.OK && result.Status != PromptStatus.None) return false;

            var shadowline = result.Status == PromptStatus.None
                ? settings.AutoShadowline
                : (string.Equals(result.StringResult, "Co", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(result.StringResult, "Yes", StringComparison.OrdinalIgnoreCase));

            settings.AutoShadowline = shadowline;
            settings.AutoShadowlineConfigured = true;
            session.Settings = settings;
            session.ViewModel?.SetAutoShadowlineFromHost(shadowline, configured: true, requestPreview: refreshPreview);

            if (refreshPreview && session.HasBoundary)
                VxtTransientPreview.Instance.Refresh();

            doc.Editor.WriteMessage("\nHNL Tool - Ceiling Framing Pro: Hướng tự động đã thiết lập khe âm: " + (shadowline ? "Có." : "Không."));
            return true;
        }

        private static bool TrySelectExisting(Editor ed, string dxfNames, out ObjectId[] ids)
        {
            ids = Array.Empty<ObjectId>();
            var options = new PromptSelectionOptions
            {
                MessageForAdding = VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn đối tượng có sẵn <Enter = bỏ qua, Esc = hủy>: ", "\nHNL Tool - Ceiling Framing Pro: Select existing objects <Enter = skip, Esc = cancel>: "),
                MessageForRemoval = VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Bỏ đối tượng khỏi tập chọn: ", "\nHNL Tool - Ceiling Framing Pro: Remove object from selection: ")
            };
            var filter = new SelectionFilter(new[]
            {
                new TypedValue((int)DxfCode.Start, dxfNames)
            });
            var result = ed.GetSelection(options, filter);
            if (result.Status != PromptStatus.OK && result.Status != PromptStatus.None) return false;
            if (result.Status == PromptStatus.OK) ids = result.Value.GetObjectIds();
            return true;
        }

        private static bool HasBlock(Database db, string blockName)
        {
            if (db == null || string.IsNullOrWhiteSpace(blockName)) return false;
            try
            {
                using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    var exists = bt != null && bt.Has(blockName);
                    tr.Commit();
                    return exists;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool PromptFurringStartSides(Document doc, VxtSession session, VxtSettings settings)
        {
            var ed = doc.Editor;
            var pendingSides = new List<bool>();

            for (var i = 0; i < session.Boundaries.Count; i++)
            {
                var boundary = session.Boundaries[i];
                var boundaryId = i < session.BoundaryIds.Count ? session.BoundaryIds[i] : ObjectId.Null;
                var angle = ResolveBoundaryMainAngle(settings, boundary);
                bool far;

                TryHighlight(doc, boundaryId, true);
                try
                {
                    if (!PromptFurringStartSide(ed, angle,
                        "mảng trần " + (i + 1) + "/" + session.Boundaries.Count, out far))
                    {
                        ed.WriteMessage("\nHNL Tool - HCF: Đã hủy chọn hướng rải; giữ thiết lập trước.");
                        return false;
                    }
                }
                finally
                {
                    TryHighlight(doc, boundaryId, false);
                }

                pendingSides.Add(far);
            }

            session.BoundaryFurringFromFarEdges.Clear();
            session.BoundaryFurringFromFarEdges.AddRange(pendingSides);
            if (pendingSides.Count > 0)
                session.GlobalFurringFromFarEdge = pendingSides[0];
            return true;
        }

        private static bool PromptFurringStartSide(Editor ed, double mainAngleDegrees, string label, out bool fromFarEdge)
        {
            fromFarEdge = false;
            var radians = NormalizeAngle(mainAngleDegrees) * Math.PI / 180.0;
            var verticalLike = Math.Abs(Math.Sin(radians)) > Math.Abs(Math.Cos(radians));
            PromptKeywordOptions options;
            if (verticalLike)
            {
                options = new PromptKeywordOptions(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn hướng rải xương phụ cho ", "\nHNL Tool - Ceiling Framing Pro: Choose furring start side for ") + label + " ");
                if (VxtLanguage.Instance.IsEnglish) options.Keywords.Add("Duoi", "Below", "Below");
                else options.Keywords.Add("Duoi", "Duoi", "Dưới");
                if (VxtLanguage.Instance.IsEnglish) options.Keywords.Add("Tren", "Above", "Above");
                else options.Keywords.Add("Tren", "Tren", "Trên");
                options.Keywords.Default = "Duoi";
            }
            else
            {
                options = new PromptKeywordOptions(VxtLanguage.Pick("\nHNL Tool - Ceiling Framing Pro: Chọn hướng rải xương phụ cho ", "\nHNL Tool - Ceiling Framing Pro: Choose furring start side for ") + label + " ");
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

        private static double ResolveBoundaryMainAngle(VxtSettings settings, Boundary2 boundary)
        {
            if (settings.MainDirection == MainDirectionMode.Vertical) return 90.0;
            if (settings.MainDirection == MainDirectionMode.TwoPoints ||
                settings.MainDirection == MainDirectionMode.PolylinePath ||
                settings.MainDirection == MainDirectionMode.RectangleRegions)
                return settings.DirectionDegrees;
            if (settings.MainDirection == MainDirectionMode.Auto && boundary != null)
            {
                var bounds = boundary.GetBounds();
                var wide = bounds.Max.X - bounds.Min.X > bounds.Max.Y - bounds.Min.Y;
                var legacyAngle = settings.AutoShadowline
                    ? (wide ? 0.0 : 90.0)
                    : (wide ? 90.0 : 0.0);

                if (settings.OptimizationMode != VxtOptimizationMode.Legacy)
                    return VxtProAutoDirectionPlanBuilder.ResolvePreferredAutoAngle(
                        boundary, settings.AutoShadowline, legacyAngle);

                return legacyAngle;
            }
            return 0.0;
        }

        private static double NormalizeAngle(double angle)
        {
            angle %= 180.0;
            return angle < 0.0 ? angle + 180.0 : angle;
        }

        private static void TryHighlight(Document doc, ObjectId id, bool highlight)
        {
            if (doc == null || id.IsNull || !id.IsValid || id.IsErased) return;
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
                // Highlight is only visual guidance; it must never block layout.
            }
        }

        private static bool PromptManualHangerDirections(Document doc, VxtSession session, VxtSettings settings)
        {
            var hasHorizontal = false;
            var hasVertical = false;
            using (var tr = doc.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (var id in session.ManualMainIds)
                {
                    var entity = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                    if (entity == null) continue;
                    try
                    {
                        var axis = VxtExistingMemberAxisResolver.Resolve(entity, tr, settings);
                        if (axis == null) continue;
                        if (axis.IsHorizontalLike) hasHorizontal = true;
                        else hasVertical = true;
                    }
                    catch
                    {
                        // Match the Lisp's failure tolerance: skip that object.
                    }
                }
                tr.Commit();
            }

            var reverseHorizontal = false;
            var reverseVertical = false;
            if (hasHorizontal && !PromptReverse(
                    doc.Editor,
                    VxtLanguage.Pick("\nHNL Tool - HCF: Dồn Ty một phía (Xương ngang) - hướng dồn ", "\nHNL Tool - HCF: Shift hangers to one side (horizontal channel) - side "),
                    "Trai", "Phai", out reverseHorizontal)) return false;

            if (hasVertical && !PromptReverse(
                    doc.Editor,
                    VxtLanguage.Pick("\nHNL Tool - HCF: Dồn Ty một phía (Xương dọc) - hướng dồn ", "\nHNL Tool - HCF: Shift hangers to one side (vertical channel) - side "),
                    "Duoi", "Tren", out reverseVertical)) return false;

            session.ManualHangerReverseHorizontal = reverseHorizontal;
            session.ManualHangerReverseVertical = reverseVertical;
            return true;
        }

        private static bool PromptReverse(Editor ed, string message, string normalKeyword, string reverseKeyword,
            out bool reverse)
        {
            reverse = false;
            var options = new PromptKeywordOptions(message) { AllowNone = true };
            var reverseEnglish = reverseKeyword == "Phai" ? "Right" : "Above";
            if (VxtLanguage.Instance.IsEnglish)
            {
                var normalEnglish = normalKeyword == "Trai" ? "Left" : "Below";
                options.Keywords.Add(normalKeyword, normalEnglish, normalEnglish);
                options.Keywords.Add(reverseKeyword, reverseEnglish, reverseEnglish);
            }
            else
            {
                options.Keywords.Add(normalKeyword, normalKeyword, normalKeyword == "Trai" ? "Trái" : "Dưới");
                options.Keywords.Add(reverseKeyword, reverseKeyword, reverseKeyword == "Phai" ? "Phải" : "Trên");
            }
            options.Keywords.Default = normalKeyword;
            var result = ed.GetKeywords(options);
            if (result.Status != PromptStatus.OK && result.Status != PromptStatus.None) return false;
            reverse = result.Status == PromptStatus.OK &&
                   (string.Equals(result.StringResult, reverseKeyword, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(result.StringResult, reverseEnglish, StringComparison.OrdinalIgnoreCase));
            return true;
        }
    }
}
