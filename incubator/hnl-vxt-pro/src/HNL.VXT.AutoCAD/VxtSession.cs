using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.UI.ViewModels;

namespace HNL.VXT.AutoCAD
{
    internal sealed class VxtSession
    {
        private static readonly VxtSession Instance = new VxtSession();
        private Document _ownerDocument;

        public static VxtSession Current
        {
            get
            {
                var doc = Application.DocumentManager.MdiActiveDocument;

                // AutoCAD can briefly expose no active MDI document while focus/modal state is
                // changing. That is not a DWG switch and must never erase a valid VXT selection.
                if (doc != null)
                    Instance.EnsureDocument(doc);
                return Instance;
            }
        }

        // Palette/settings are application-wide, but geometry/ObjectIds below belong to one
        // AutoCAD Document only. Track the Document itself instead of comparing Database wrapper
        // references: DocumentActivated can fire redundant notifications for the same drawing.
        internal static bool SynchronizeDocument(Document document) => Instance.EnsureDocument(document);

        internal static bool ReleaseDocument(Document document)
        {
            if (document != null && !ReferenceEquals(Instance._ownerDocument, document)) return false;
            if (Instance._ownerDocument == null && document != null) return false;
            Instance._ownerDocument = null;
            Instance.ClearDrawingState();
            return true;
        }

        private bool EnsureDocument(Document document)
        {
            if (document == null) return false;
            if (ReferenceEquals(_ownerDocument, document)) return false;

            _ownerDocument = document;
            ClearDrawingState();
            return true;
        }

        internal HNL.VXT.Core.Drafting.DraftRequestGate<HNL.VXT.Core.Drafting.DraftSettings> DraftGate { get; } =
            new HNL.VXT.Core.Drafting.DraftRequestGate<HNL.VXT.Core.Drafting.DraftSettings>();
        internal Dictionary<HNL.VXT.Core.Drafting.DraftMemberRole,ObjectId> WallBlockSamples { get; } = new Dictionary<HNL.VXT.Core.Drafting.DraftMemberRole,ObjectId>();
        // Sample identities are drawing-local, not persisted across DWGs/presets.
        private readonly Dictionary<string,System.Tuple<ObjectId,ObjectId>> _blockLayerSamples =
            new Dictionary<string,System.Tuple<ObjectId,ObjectId>>();
        internal void RememberBlockLayerSample(string role,ObjectId definition,ObjectId sample)
            => _blockLayerSamples[role]=System.Tuple.Create(definition,sample);
        internal ObjectId GetBlockLayerSample(string role,ObjectId definition)
            => _blockLayerSamples.TryGetValue(role,out var entry)&&entry.Item1==definition
                ?entry.Item2:ObjectId.Null;
        private DraftPreviewCache _draftCache;
        internal DraftPreviewCache DraftCache
        {
            get => _draftCache;
            set
            {
                if(ReferenceEquals(_draftCache,value))return;
                var old=_draftCache;_draftCache=value;old?.Watch?.Dispose();
            }
        }

        private void ClearDrawingState()
        {
            DraftGate.Cancel(); DraftCache=null; WallBlockSamples.Clear(); _blockLayerSamples.Clear();
            ViewModel?.WallDraft?.SetStatus("Đổi bản vẽ; chọn lại nguồn.", false);
            ViewModel?.CeilingDraft?.SetStatus("Đổi bản vẽ; chọn lại nguồn.", false);
            LastDirectionGuidePoints.Clear();
            LastDirectionPartitionStatus = string.Empty;
            ConfirmedManualDirectionMode = null;
            ClearPointPickSnapshot();
            Boundaries.Clear();
            BoundaryIds.Clear();
            SelectedBoundarySources.Clear();
            LayInExistingHatches.Clear();
            BoundaryRegionGroups.Clear();
            BoundaryHoleGroups.Clear();
            BoundaryFurringFromFarEdges.Clear();
            Regions.Clear();

            GeneralEquipmentIds = new ObjectId[0];
            MainEquipmentIds = new ObjectId[0];
            FurringEquipmentIds = new ObjectId[0];
            ManualMainIds = new ObjectId[0];
            ManualFurringIds = new ObjectId[0];
            ManualHangerIds = new ObjectId[0];

            ManualHangerReverseHorizontal = false;
            ManualHangerReverseVertical = false;
            GlobalFurringFromFarEdge = false;
            PendingBoundaryHighlightIndex = -1;

            // Lay-in preset/layer/block settings are application-wide, but manual/door points belong
            // to one DWG coordinate system and must never leak across document switches.
            LayInSettings.ManualStartPoint = null;
            LayInSettings.DoorPoint = null;
            LayInSettings.DoorCandidates = new Point2[0];
            LayInSettings.DoorBlockName = string.Empty;
            LayInSettings.ExistingHatchOrigin = null;
            LayInSettings.ExistingHatchAngleRadians = null;
            LayInSettings.DrawHatch = true;
            // Explicit DimStyle is a DWG symbol-table reference, not a global preset.
            LayInSettings.DimensionStyle = string.Empty;
            LayInSettings.StartMode = LayInStartMode.Balanced;
            ViewModel?.LayIn?.ClearDrawingPoints();

            // Keep the palette instance and all user settings, but clear drawing-specific UI facts.
            ViewModel?.SetBoundaryStatus("Chưa chọn biên trần.", false);
            // Refresh resource dropdowns AFTER clearing the old DWG boundary.
            // The concealed DimStyle becomes "Hiện hành" for the new drawing;
            // the stale style must not be passed to Preview/Create.
            ViewModel?.RefreshDrawingResourceChoices();
            ViewModel?.SetPreviewStats(0, 0, 0, 0);
            ViewModel?.SetConstraintDiagnostics(null);
        }

        // V6.7.4 parity: one command can receive a selection set containing many
        // closed ceiling polylines. Each polygon remains an independent ceiling area.
        internal List<Point2> LastDirectionGuidePoints { get; } = new List<Point2>();
        internal string LastDirectionPartitionStatus { get; set; } = string.Empty;

        public List<Boundary2> Boundaries { get; } = new List<Boundary2>();
        public List<ObjectId> BoundaryIds { get; } = new List<ObjectId>();
        internal VxtPointPickSnapshot PointPickSnapshot { get; private set; }

        internal void RememberPointPick(Document doc,IReadOnlyList<VxtPointPickSeed> seeds)
        {
            // Create the replacement before disposing the previous selection's watch.
            var replacement=new VxtPointPickSnapshot(doc,seeds);
            ClearPointPickSnapshot();
            PointPickSnapshot=replacement;
        }
        internal void ClearPointPickSnapshot()
        {
            var old=PointPickSnapshot;
            PointPickSnapshot=null;
            old?.Dispose();
        }
        public List<VxtBoundarySourceSnapshot> SelectedBoundarySources { get; } = new List<VxtBoundarySourceSnapshot>();
        public List<LayInExistingHatchInfo> LayInExistingHatches { get; } =
            new List<LayInExistingHatchInfo>();

        // Modeless palette -> AutoCAD command handoff for Mxx click-to-highlight.
        public int PendingBoundaryHighlightIndex { get; set; } = -1;

        // Backward-compatible first boundary for code paths that need one reference
        // point (for example a manual DIM pick). New Preview/Create paths use Boundaries.
        public Boundary2 Boundary
        {
            get => Boundaries.Count == 0 ? null : Boundaries[0];
            set
            {
                LastDirectionGuidePoints.Clear();
                LastDirectionPartitionStatus = string.Empty;
                ConfirmedManualDirectionMode = null;
                ClearPointPickSnapshot();
                Boundaries.Clear();
                BoundaryIds.Clear();
                SelectedBoundarySources.Clear();
                LayInExistingHatches.Clear();
                BoundaryRegionGroups.Clear();
                BoundaryHoleGroups.Clear();
                BoundaryFurringFromFarEdges.Clear();
                if (value != null) Boundaries.Add(value);
            }
        }

        // A mode selected in the palette is not a completed interactive direction.
        // Confirmation belongs to this drawing and boundary selection, not a preset.
        internal MainDirectionMode? ConfirmedManualDirectionMode { get; set; }
        public VxtSettings Settings { get; set; } = new VxtSettings();
        public LayInCeilingSettings LayInSettings { get; set; } = new LayInCeilingSettings();
        public VxtPaletteViewModel ViewModel { get; set; }

        public ObjectId[] GeneralEquipmentIds { get; set; } = new ObjectId[0];
        public ObjectId[] MainEquipmentIds { get; set; } = new ObjectId[0];
        public ObjectId[] FurringEquipmentIds { get; set; } = new ObjectId[0];

        // V6.7.2 legacy manual-source parity. These are populated at Create time when
        // a system is not redrawn but the Lisp would ask the user to select existing CAD
        // members for hanger placement and/or automatic dimensions.
        public ObjectId[] ManualMainIds { get; set; } = new ObjectId[0];
        public ObjectId[] ManualFurringIds { get; set; } = new ObjectId[0];
        public ObjectId[] ManualHangerIds { get; set; } = new ObjectId[0];

        // One-side manual-Ty direction. false = Trái/Dưới; true = Phải/Trên.
        public bool ManualHangerReverseHorizontal { get; set; }
        public bool ManualHangerReverseVertical { get; set; }

        // V6.7.4 ask_each: false = Trái/Dưới, true = Phải/Trên.
        // Global value stays as a fallback for old/single-boundary callers.
        public bool GlobalFurringFromFarEdge { get; set; }

        // Exact ask_each parity for a multi-Polyline selection. Index matches Boundaries/BoundaryIds.
        public List<bool> BoundaryFurringFromFarEdges { get; } = new List<bool>();

        // Backward-compatible flattened manual regions.
        public List<VxtLayoutRegion> Regions { get; } = new List<VxtLayoutRegion>();

        // Runtime direction regions owned by each selected ceiling Polyline.
        // Rectangle mode stores Box2 regions; polyline-path mode stores true polygon regions.
        // Group index == Boundaries/BoundaryIds index.
        public List<List<VxtLayoutRegion>> BoundaryRegionGroups { get; } = new List<List<VxtLayoutRegion>>();

        // Pick-point inner loops grouped by outer ceiling boundary index.
        public List<List<Boundary2>> BoundaryHoleGroups { get; } = new List<List<Boundary2>>();

        public bool HasBoundary => Boundaries.Count > 0;
        public bool HasBoundaryRegions => BoundaryRegionGroups.Count > 0;
        public bool HasManualMain => ManualMainIds != null && ManualMainIds.Length > 0;
    }
}
