using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;
using HNL.VXT.UI.Hosting;

namespace HNL.VXT.AutoCAD
{
    internal sealed class VxtHostBridge : IVxtHostBridge, IVxtLayerCatalog, IVxtDraftHost, IVxtDecimalHost
    {
        private readonly DispatcherTimer _previewTimer;
        private readonly DispatcherTimer _layInPreviewTimer;
        private VxtSettings _pendingPreviewSettings;
        private Autodesk.AutoCAD.ApplicationServices.Document _pendingPreviewDocument;
        private LayInCeilingSettings _pendingLayInPreviewSettings;
        private Autodesk.AutoCAD.ApplicationServices.Document _pendingLayInPreviewDocument;
        private bool _stopRequested;

        public VxtHostBridge()
        {
            _previewTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            _previewTimer.Tick += PreviewTimer_Tick;

            // Lay-in redraw may create thousands of transient tees and native DIM layouts.
            // Keep concealed preview responsive while coalescing laptop-heavy lay-in edits.
            _layInPreviewTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(650)
            };
            _layInPreviewTimer.Tick += LayInPreviewTimer_Tick;
        }

        public bool IsDarkTheme
        {
            get
            {
                try { return Convert.ToInt32(Application.GetSystemVariable("COLORTHEME")) == 0; }
                catch { return true; }
            }
        }

        public string GetDecimalSeparator()
        {
            if(Application.DocumentManager.MdiActiveDocument==null)return null;
            try
            {
                var raw=Application.GetSystemVariable("DIMDSEP");
                if(raw is string s)return s==","||s=="44"?",":".";
                return Convert.ToInt32(raw)==44?",":".";
            }
            catch{return null;}
        }

        public string[] GetLayerNames()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            return doc == null ? Array.Empty<string>() :
                ReadSymbolNames(doc.Database, doc.Database.LayerTableId);
        }

        public string[] GetLinetypeNames()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            return doc == null ? Array.Empty<string>() : ReadSymbolNames(doc.Database, doc.Database.LinetypeTableId);
        }

        public string[] GetDimStyleNames()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            return doc == null ? Array.Empty<string>() : ReadSymbolNames(doc.Database, doc.Database.DimStyleTableId);
        }

        // Read the actual sample layer, never the non-block output preference.
        public string GetSelectedBlockLayer(BlockTarget target)
        {
            var doc=Application.DocumentManager.MdiActiveDocument;
            if(doc==null)return string.Empty;
            var session=VxtSession.Current;
            var settings=session.Settings;
            var name=target==BlockTarget.Main?settings.MainBlockName:
                target==BlockTarget.Furring?settings.FurringBlockName:settings.HangerBlockName;
            try
            {
                using(var tr=doc.Database.TransactionManager.StartTransaction())
                {
                    var id=VxtCadResources.ResolveNamedBlockSourceLayer(doc.Database,tr,session,target.ToString(),name);
                    return id.IsNull?string.Empty:((LayerTableRecord)tr.GetObject(id,OpenMode.ForRead)).Name;
                }
            }
            catch{return string.Empty;}
        }

        public void SelectBoundary()
        {
            CancelPendingPreview();
            CancelPendingLayInPreview();
            Send("HNLVXTBOUNDARY ");
        }

        public void PickBoundaryPoint()
        {
            CancelPendingPreview();
            CancelPendingLayInPreview();
            Send("HNLVXTPICKBOUNDARYPOINT ");
        }

        public void PickDirection(MainDirectionMode mode)
        {
            CancelPendingPreview();
            var session = VxtSession.Current;
            if (session.Settings.MainDirection != mode)
                session.ConfirmedManualDirectionMode = null;
            session.Settings.MainDirection = mode;
            switch (mode)
            {
                case MainDirectionMode.Auto: Send("HNLVXTAUTOSETUP "); break;
                case MainDirectionMode.TwoPoints:
                case MainDirectionMode.PolylinePath:
                    Send("HNLVXTDIRECTION ");
                    break;
                case MainDirectionMode.RectangleRegions: Send("HNLVXTREGION "); break;
                default: Write("\nHNL Tool - HCF: Hướng hiện tại không cần thiết lập thêm."); break;
            }
        }

        public void PickBlock(BlockTarget target)
        {
            CancelPendingPreview();
            switch (target)
            {
                case BlockTarget.Main: Send("HNLVXTPICKMAIN "); break;
                case BlockTarget.Furring: Send("HNLVXTPICKFURRING "); break;
                case BlockTarget.Hanger: Send("HNLVXTPICKHANGER "); break;
            }
        }

        public void PickEquipment(EquipmentTarget target)
        {
            CancelPendingPreview();
            switch (target)
            {
                case EquipmentTarget.General: Send("HNLVXTMEP "); break;
                case EquipmentTarget.Main: Send("HNLVXTMEPMAIN "); break;
                case EquipmentTarget.Furring: Send("HNLVXTMEPFURRING "); break;
            }
        }

        public void PickDimensionPosition(DimensionTarget target)
        {
            CancelPendingPreview();
            switch (target)
            {
                case DimensionTarget.Main: Send("HNLVXTDIMMAIN "); break;
                case DimensionTarget.Furring: Send("HNLVXTDIMFURRING "); break;
                case DimensionTarget.Hanger: Send("HNLVXTDIMHANGER "); break;
            }
        }

        private static bool HasManualDimensionSources(VxtSession session)
        {
            return VxtWorkflowEligibility.IsManualDimensionOnlyStart(session.Settings) &&
                   session.ManualMainIds.Length + session.ManualFurringIds.Length +
                   session.ManualHangerIds.Length > 0;
        }

        public void RequestPreview(VxtSettings settings)
        {
            if (_stopRequested || settings == null) return;
            var session = VxtSession.Current;
            var previousMode = session.Settings?.MainDirection ?? MainDirectionMode.Horizontal;
            if (settings.MainDirection != previousMode)
                session.ConfirmedManualDirectionMode = null;
            session.Settings = settings.Clone();

            // Modeless WPF callbacks run in AutoCAD application context. Never call Database or
            // TransientManager preview code directly from here. Interactive modes are queued as
            // AutoCAD commands so all graphics/database work executes on AutoCAD's command stack.
            if (settings.MainDirection != previousMode)
            {
                CancelPendingPreview();
                if (settings.MainDirection == MainDirectionMode.TwoPoints ||
                    settings.MainDirection == MainDirectionMode.PolylinePath)
                {
                    if (session.HasBoundary)
                        Send("HNLVXTCLEARPREVIEW HNLVXTDIRECTION ");
                    else
                    {
                        Send("HNLVXTCLEARPREVIEW ");
                        Write("\nHNL Tool - HCF: Đã chọn 'Chọn hướng'. Hãy dùng Chọn Polyline hoặc Chọn điểm; sau khi nhận vùng trần HNL Tool sẽ cho chọn 2 điểm hoặc tuyến gấp khúc.");
                    }
                    return;
                }
                if (settings.MainDirection == MainDirectionMode.RectangleRegions)
                {
                    if (session.HasBoundary)
                        Send("HNLVXTCLEARPREVIEW HNLVXTREGION ");
                    else
                    {
                        Send("HNLVXTCLEARPREVIEW ");
                        Write("\nHNL Tool - HCF: Đã chọn chế độ HCN. Hãy dùng Chọn Polyline hoặc Chọn điểm; sau khi nhận vùng trần HNL Tool sẽ vào chia vùng.");
                    }
                    return;
                }
            }

            // Numeric typing can produce several Value changes per second. Coalesce those changes
            // on the WPF dispatcher, but perform the actual preview inside HNLVXTPREVIEW.
            var previewDocument = Application.DocumentManager.MdiActiveDocument;
            if (previewDocument == null)
            {
                CancelPendingPreview();
                return;
            }

            _pendingPreviewSettings = settings.Clone();
            _pendingPreviewDocument = previewDocument;
            _previewTimer.Stop();
            _previewTimer.Start();
        }

        public void RequestDraft(HNL.VXT.Core.Drafting.DraftSettings settings, bool create)
        {
            var document=Application.DocumentManager.MdiActiveDocument;
            if (_stopRequested || settings == null || document == null)
                throw new InvalidOperationException("HCF hoặc bản vẽ chưa sẵn sàng.");
            if(IsCadCommandActive())
                throw new InvalidOperationException(HNL.VXT.UI.Infrastructure.VxtLanguage.Pick("AutoCAD đang chạy lệnh. Nhấn Esc kết thúc lệnh rồi bấm Chọn và xem trước/Tạo.","AutoCAD has an active command. Press Esc to finish it, then click Preview/Create."));
            var session=VxtSession.Current;
            var ticket=session.DraftGate.Queue(settings.Clone(),create);
            try
            {
                CancelPendingPreview();
                CancelPendingLayInPreview();
                if(!create)
                {
                    var other=settings.Mode==HNL.VXT.Core.Drafting.DraftMode.ConcealedSheets
                        ?session.ViewModel?.WallDraft:session.ViewModel?.CeilingDraft;
                    other?.SetStatus("Xem trước khác đang hoạt động; chọn lại nguồn.",false);
                }
                document.SendStringToExecute(create?"HNLCFDRAFTCREATE ":"HNLCFDRAFTPREVIEW ",true,false,false);
            }
            catch
            {
                if(session.DraftGate.Owns(ticket))session.DraftGate.Cancel();
                throw;
            }
        }

        public void ClearDraft(bool eraseNative=true)
        {
            var session=VxtSession.Current;
            var hadDraft=session.DraftCache!=null||VxtTransientPreview.Instance.DraftPlanActive;
            session.DraftGate.Cancel();
            session.DraftCache=null;
            session.ViewModel?.WallDraft?.SetStatus("Đã ẩn xem trước; chọn lại nguồn.",false);
            session.ViewModel?.CeilingDraft?.SetStatus("Đã ẩn xem trước; chọn lại nguồn.",false);
            if(hadDraft&&eraseNative)Send("HNLVXTCLEARPREVIEW ");
        }

        public void ClearPreview()
        {
            CancelPendingPreview();
            Send("HNLVXTCLEARPREVIEW ");
        }

        public string AnalyzeDiagnostics(VxtSettings settings)
        {
            CancelPendingPreview();
            VxtSession.Current.Settings = settings.Clone();
            VxtDiagnosticService.AnalyzeAndReport(settings);
            return VxtDiagnosticService.LastAnalysis;
        }

        public string ExportDiagnostics(VxtSettings settings)
        {
            CancelPendingPreview();
            VxtSession.Current.Settings = settings.Clone();
            return VxtDiagnosticService.ExportInteractive(settings);
        }

        public void RequestRuntimeGolden()
        {
            CancelPendingPreview();
            Send("HNLVXTGOLDEN ");
        }

        public void HighlightBoundary(int boundaryIndex)
        {
            CancelPendingPreview();
            var session = VxtSession.Current;
            session.PendingBoundaryHighlightIndex = boundaryIndex;
            Send("HNLVXTFOCUSBOUNDARY ");
        }

        public void RequestCreate()
            => RequestCreateCore(allowConstraintOverride: false);

        public void RequestCreateWithWarning()
            => RequestCreateCore(allowConstraintOverride: true);

        public void RequestLayInPreview(LayInCeilingSettings settings)
        {
            if (_stopRequested || settings == null) return;
            VxtSession.Current.LayInSettings = settings.Clone();
            _pendingLayInPreviewSettings = settings.Clone();
            _pendingLayInPreviewDocument = Application.DocumentManager.MdiActiveDocument;
            _layInPreviewTimer.Stop();
            _layInPreviewTimer.Start();
        }

        public void ClearLayInPreview()
        {
            CancelPendingLayInPreview();
            Send("HNLCFLAYINCLEAR ");
        }

        public void RequestLayInCreate(LayInCeilingSettings settings)
        {
            if (_stopRequested || settings == null) return;

            // Match concealed Create's WYSIWYG gate: a debounced Preview can still
            // display old dimensions, hatch or Ty when Create is pressed immediately
            // after an input change. Never silently discard that pending update.
            if (_pendingLayInPreviewSettings != null &&
                !ReferenceEquals(Application.DocumentManager.MdiActiveDocument,
                    _pendingLayInPreviewDocument))
                CancelPendingLayInPreview();

            if (_pendingLayInPreviewSettings != null)
            {
                var pending = _pendingLayInPreviewSettings.Clone();
                CancelPendingLayInPreview();
                var session = VxtSession.Current;
                session.LayInSettings = pending;
                Send(session.HasBoundary ? "HNLCFLAYINPREVIEW " : "HNLCFLAYINCLEAR ");
                Write("\nHNL Tool - Trần nổi: Preview vừa thay đổi. Đã cập nhật xem trước; hãy kiểm tra rồi bấm Tạo lại.");
                return;
            }

            VxtSession.Current.LayInSettings = settings.Clone();
            Send("HNLCFLAYINCREATE ");
        }

        public void PickLayInExistingHatches(LayInCeilingSettings settings)
        {
            if (settings == null) return;
            CancelPendingLayInPreview();
            VxtSession.Current.LayInSettings = settings.Clone();
            Send("HNLCFLAYINHATCHSOURCE ");
        }

        public void PickLayInManualStart(LayInCeilingSettings settings)
        {
            if (settings == null) return;
            CancelPendingLayInPreview();
            VxtSession.Current.LayInSettings = settings.Clone();
            Send("HNLCFLAYINSTART ");
        }

        public void PickLayInDoor(LayInCeilingSettings settings)
        {
            if (settings == null) return;
            CancelPendingLayInPreview();
            VxtSession.Current.LayInSettings = settings.Clone();
            Send("HNLCFLAYINDOOR ");
        }

        public void PickLayInHangerBlock(LayInCeilingSettings settings)
        {
            if (settings == null) return;
            CancelPendingLayInPreview();
            VxtSession.Current.LayInSettings = settings.Clone();
            Send("HNLCFLAYINHANGERBLOCK ");
        }

        public void PickLayInDimensionPosition(bool horizontal, LayInCeilingSettings settings)
        {
            if (settings == null) return;
            CancelPendingLayInPreview();
            VxtSession.Current.LayInSettings = settings.Clone();
            Send(horizontal ? "HNLCFLAYINDIMH " : "HNLCFLAYINDIMV ");
        }

        public void PickLayInStartMarkerBlock(LayInCeilingSettings settings)
        {
            if (settings == null) return;
            CancelPendingLayInPreview();
            VxtSession.Current.LayInSettings = settings.Clone();
            Send("HNLCFLAYINSTARTBLOCK ");
        }

        private void RequestCreateCore(bool allowConstraintOverride)
        {
            var session = VxtSession.Current;

            // WYSIWYG gate: a palette edit may have updated session.Settings immediately while the
            // transient redraw is still waiting inside the 180 ms debounce window. Creating at that
            // moment would use the new settings against an older on-screen Preview. Never allow
            // normal Create or manual-override Create to overtake a pending Preview.
            // An input edit may have been queued in a DWG that has since lost focus.
            // Never inject its deferred Preview into a newly active AutoCAD document.
            if (_pendingPreviewSettings != null &&
                !ReferenceEquals(Application.DocumentManager.MdiActiveDocument, _pendingPreviewDocument))
                CancelPendingPreview();

            if (_pendingPreviewSettings != null)
            {
                var pending = _pendingPreviewSettings.Clone();
                CancelPendingPreview();
                session.Settings = pending;
                Send(session.HasBoundary || HasManualDimensionSources(session) ? "HNLVXTPREVIEW " : "HNLVXTCLEARPREVIEW ");
                if (allowConstraintOverride) session.ViewModel?.RetainExplicitWarningRetry();
                Write("\nHNL Tool - HCF: Preview vừa có thay đổi chưa kịp vẽ. HNL Tool đã cập nhật Preview trước; hãy kiểm tra rồi bấm " +
                    (allowConstraintOverride ? "Tạo có cảnh báo lại" : "Tạo lại") + " để bảo đảm WYSIWYG.");
                return;
            }

            if (session.ViewModel != null)
                session.Settings = session.ViewModel.Snapshot();

            // Explicit warning intent is authoritative even when the latest
            // plan has zero HARD constraints: native-only footprint diagnostics
            // are discovered during Create. Never silently send strict Create.
            // HNLVXTCREATEWARN still asks for confirmation and revalidates native geometry.
            // Do not synchronously touch TransientManager from the palette callback. Both paths use
            // the same latest Snapshot and run entirely inside AutoCAD's queued command context.
            Send(allowConstraintOverride ? "HNLVXTCREATEWARN " : "HNLVXTCREATE ");
        }

        private void PreviewTimer_Tick(object sender, EventArgs e)
        {
            _previewTimer.Stop();
            if (_stopRequested) return;
            if (_pendingPreviewSettings == null) return;
            if (!ReferenceEquals(Application.DocumentManager.MdiActiveDocument, _pendingPreviewDocument))
            {
                CancelPendingPreview();
                return;
            }

            // If a native/interactive AutoCAD command is active, do not inject preview work into it.
            // Keep only the latest settings and retry after another quiet interval.
            if (IsCadCommandActive())
            {
                _previewTimer.Start();
                return;
            }

            var settings = _pendingPreviewSettings;
            CancelPendingPreview();
            var session = VxtSession.Current;
            session.Settings = settings.Clone();
            Send(session.HasBoundary || HasManualDimensionSources(session) ? "HNLVXTPREVIEW " : "HNLVXTCLEARPREVIEW ");
        }

        private void LayInPreviewTimer_Tick(object sender, EventArgs e)
        {
            _layInPreviewTimer.Stop();
            if (_stopRequested) return;
            if (_pendingLayInPreviewSettings == null) return;
            if (!ReferenceEquals(Application.DocumentManager.MdiActiveDocument, _pendingLayInPreviewDocument))
            {
                CancelPendingLayInPreview();
                return;
            }

            if (IsCadCommandActive())
            {
                _layInPreviewTimer.Start();
                return;
            }

            var settings = _pendingLayInPreviewSettings;
            _pendingLayInPreviewSettings = null;
            _pendingLayInPreviewDocument = null;
            var session = VxtSession.Current;
            session.LayInSettings = settings.Clone();
            Send(session.HasBoundary ? "HNLCFLAYINPREVIEW " : "HNLCFLAYINCLEAR ");
        }

        public void RequestStopHcf()
        {
            // Only cancel pending modeless work here. Native graphics must be cleared later
            // from the HNLCFSTOP modal command context, never directly from WPF callbacks.
            PausePreviews();
            Send("HNLCFSTOP ");
        }

        internal void PausePreviews()
        {
            _stopRequested = true;
            CancelPendingPreview();
            CancelPendingLayInPreview();
        }

        internal void ResumePreviews()
        {
            CancelPendingPreview();
            CancelPendingLayInPreview();
            _stopRequested = false;
        }

        private void CancelPendingPreview()
        {
            _previewTimer.Stop();
            _pendingPreviewSettings = null;
            _pendingPreviewDocument = null;
        }

        private void CancelPendingLayInPreview()
        {
            _layInPreviewTimer.Stop();
            _pendingLayInPreviewSettings = null;
            _pendingLayInPreviewDocument = null;
        }

        private static bool IsCadCommandActive()
        {
            try { return Convert.ToInt32(Application.GetSystemVariable("CMDACTIVE")) != 0; }
            catch { return false; }
        }

        private static string[] ReadSymbolNames(Database db, ObjectId tableId)
        {
            var names = new List<string>();
            try
            {
                using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var table = tr.GetObject(tableId, OpenMode.ForRead) as SymbolTable;
                    if (table != null)
                    {
                        foreach (ObjectId id in table)
                        {
                            var record = tr.GetObject(id, OpenMode.ForRead) as SymbolTableRecord;
                            if (record != null && !string.IsNullOrWhiteSpace(record.Name)) names.Add(record.Name);
                        }
                    }
                    tr.Commit();
                }
            }
            catch { }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names.ToArray();
        }

        private static void Send(string command)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            doc?.SendStringToExecute(command, true, false, false);
        }

        private static void Write(string message)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            doc?.Editor.WriteMessage(message);
        }
    }
}
