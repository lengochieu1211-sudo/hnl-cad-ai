using System;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using HNL.VXT.Core.Models;

using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.AutoCAD
{
    internal static class VxtSelectionParity
    {
        public static void PickBlock(BlockTarget target)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var label = target == BlockTarget.Main ? "Xương chính" : target == BlockTarget.Furring ? "Xương phụ" : "Ty treo";

            // GetNestedEntity is intentionally used instead of GetEntity so users can pick a
            // block through nested geometry / dynamic block content / associative-array items.
            var options = new PromptNestedEntityOptions(
                VxtLanguage.Pick("\nHNL Tool - HCF: Chọn Block mẫu ", "\nHNL Tool - HCF: Select sample block for ") + label + VxtLanguage.Pick(" (có thể chọn Block lồng/Array): ", " (nested block/array accepted): "));
            var result = ed.GetNestedEntity(options);
            if (result.Status != PromptStatus.OK) return;

            using (var tr = doc.TransactionManager.StartTransaction())
            {
                var br = ResolveSelectedBlockReference(result, tr);
                if (br == null)
                {
                    ed.WriteMessage(VxtLanguage.Pick("\nHNL Tool - HCF: Không tìm thấy BlockReference tại vị trí chọn.", "\nHNL Tool - HCF: No BlockReference at picked location."));
                    return;
                }

                var blockId = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                var btr = tr.GetObject(blockId, OpenMode.ForRead) as BlockTableRecord;
                var blockName = btr?.Name ?? string.Empty;
                if (string.IsNullOrWhiteSpace(blockName)) return;
                var layer = br.Layer;

                string lengthProperty = string.Empty;
                var arraySensitive = false;
                if (target == BlockTarget.Main || target == BlockTarget.Furring)
                {
                    lengthProperty = VxtDynamicBlockAdapter.InspectAndRemember(br, blockName);
                    arraySensitive = VxtDynamicBlockAdapter.IsArraySensitive(br);
                }

                var session = VxtSession.Current;
                switch (target)
                {
                    case BlockTarget.Main:
                        session.Settings.MainBlockName = blockName;
                        break;
                    case BlockTarget.Furring:
                        session.Settings.FurringBlockName = blockName;
                        break;
                    case BlockTarget.Hanger:
                        session.Settings.HangerBlockName = blockName;
                        break;
                }

                // Selecting a sample changes the block definition only, not the output layer.
                session.ViewModel?.SetBlock(target, blockName);
                var vm = session.ViewModel;
                var outputLayer = target == BlockTarget.Main ? (vm?.MainLayer ?? session.Settings.MainLayer) : target == BlockTarget.Furring ? (vm?.FurringLayer ?? session.Settings.FurringLayer) : (vm?.HangerLayer ?? session.Settings.HangerLayer);

                var adapterText = string.Empty;
                if (target == BlockTarget.Main || target == BlockTarget.Furring)
                {
                    if (!string.IsNullOrWhiteSpace(lengthProperty))
                        adapterText = " • Thuộc tính chiều dài: " + lengthProperty;
                    else if (arraySensitive)
                        adapterText = " • Có mảng/khoảng cách nhưng chưa xác định thuộc tính chiều dài; sẽ không tạo nếu không xác minh được Block";
                    else
                        adapterText = " • Chưa xác định thuộc tính kéo dài; chỉ dùng co giãn trục X nếu xác minh được hình học";
                }

                ed.WriteMessage(
                    "\nHNL Tool - HCF: Đã chọn Block " + label + ": " + blockName +
                    " • Layer nguồn: " + layer + " • Layer đầu ra (giữ nguyên): " + outputLayer + adapterText);
                tr.Commit();
            }
            VxtTransientPreview.Instance.Refresh();
        }

        public static void PickEquipment(EquipmentTarget target)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var session = VxtSession.Current;
            var label = target == EquipmentTarget.General ? "dùng chung" : target == EquipmentTarget.Main ? "cho Xương chính" : "cho Xương phụ";
            var options = new PromptSelectionOptions
            {
                MessageForAdding = VxtLanguage.Pick("\nHNL Tool - HCF: Quét chọn đối tượng thiết bị ", "\nHNL Tool - HCF: Select equipment objects ") + label + " (Block/Polyline/Circle/Spline/Hatch/Line): ",
                MessageForRemoval = VxtLanguage.Pick("\nHNL Tool - HCF: Bỏ đối tượng khỏi tập chọn: ", "\nHNL Tool - HCF: Remove object from selection: ")
            };
            var filter = new SelectionFilter(new[]
            {
                new TypedValue((int)DxfCode.Start, "INSERT,LWPOLYLINE,POLYLINE,CIRCLE,SPLINE,HATCH,LINE")
            });
            var result = ed.GetSelection(options, filter);

            // V6.7.2 assigns the result of ssget directly. Cancel/Enter therefore leaves NIL;
            // it must not silently retain the previous obstacle set.
            if (result.Status != PromptStatus.OK)
            {
                StoreEquipmentIds(session, target, Array.Empty<ObjectId>());
                session.ViewModel?.SetEquipmentStatus(target, 0);
                VxtTransientPreview.Instance.Refresh();
                ed.WriteMessage("\nHNL Tool - HCF: Đã xóa tập thiết bị " + label + ".");
                return;
            }

            var ids = result.Value.GetObjectIds();
            StoreEquipmentIds(session, target, ids);
            session.ViewModel?.SetEquipmentStatus(target, ids.Length);
            ed.WriteMessage("\nHNL Tool - HCF: Đã chọn " + ids.Length + " đối tượng thiết bị " + label + ".");
            VxtTransientPreview.Instance.Refresh();
        }

        private static BlockReference ResolveSelectedBlockReference(PromptNestedEntityResult result, Transaction tr)
        {
            if (result == null || tr == null) return null;

            try
            {
                var direct = tr.GetObject(result.ObjectId, OpenMode.ForRead, false) as BlockReference;
                if (direct != null) return direct;
            }
            catch { }

            try
            {
                var containers = result.GetContainers();
                if (containers == null) return null;
                // Prefer the nearest enclosing block. If API order differs between releases,
                // either direction still resolves a real BlockReference rather than a line/arc.
                for (var i = containers.Length - 1; i >= 0; i--)
                {
                    try
                    {
                        var br = tr.GetObject(containers[i], OpenMode.ForRead, false) as BlockReference;
                        if (br != null) return br;
                    }
                    catch { }
                }
                for (var i = 0; i < containers.Length; i++)
                {
                    try
                    {
                        var br = tr.GetObject(containers[i], OpenMode.ForRead, false) as BlockReference;
                        if (br != null) return br;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        private static void StoreEquipmentIds(VxtSession session, EquipmentTarget target, ObjectId[] ids)
        {
            switch (target)
            {
                case EquipmentTarget.General: session.GeneralEquipmentIds = ids; break;
                case EquipmentTarget.Main: session.MainEquipmentIds = ids; break;
                case EquipmentTarget.Furring: session.FurringEquipmentIds = ids; break;
            }
        }
    }
}
