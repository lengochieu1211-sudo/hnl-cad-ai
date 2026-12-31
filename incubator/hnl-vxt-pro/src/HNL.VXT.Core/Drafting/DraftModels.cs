using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Models;

namespace HNL.VXT.Core.Drafting
{
    public enum DraftMode { WallPlan, WallElevation, ConcealedSheets }
    public enum SheetDirection { Parallel, Perpendicular, Mixed }
    public enum DraftKind { Stud, Track, Opening, SheetA, SheetB, SheetCeiling, Dimension, OpeningSymbol, SheetReturn }
    // Defaults for newly created layers; existing CAD resources keep their ByLayer style.
    public static class DraftColorPalette
    {
        public static short DefaultAci(DraftKind kind)
        {
            switch(kind)
            {
                case DraftKind.Stud:case DraftKind.Opening:return 2;
                case DraftKind.Track:return 4;
                case DraftKind.Dimension:return 151;
                case DraftKind.OpeningSymbol:return 7;
                case DraftKind.SheetA:case DraftKind.SheetB:case DraftKind.SheetCeiling:case DraftKind.SheetReturn:return 5;
                default:return 5;
            }
        }
    }
    public enum DraftMemberRole { None, VerticalStud, HorizontalTrack, SheetRectangle, VerticalStudRow2, HorizontalTrackRow2 }
    public enum DoubleWallAlignment { Aligned, Staggered, Custom }

    public sealed class DraftSettings
    {
        public DraftMode Mode { get; set; }
        public double StudWidth { get; set; } = 76;
        public double StudFlange { get; set; } = 35;
        public double StudLip { get; set; } = 8;
        public double StudGauge { get; set; } = .55;
        public double TrackWidth { get; set; } = 76;
        public double TrackFlange { get; set; } = 35;
        public double TrackGauge { get; set; } = .55;
        public int FrameRows { get; set; } = 1;
        public double FrameGap { get; set; } = 20;
        public DoubleWallAlignment RowAlignment { get; set; } = DoubleWallAlignment.Staggered;
        public bool Row2Same { get; set; } = true;
        public double Row2StudWidth { get; set; } = 76;
        public double Row2StudFlange { get; set; } = 35;
        public double Row2StudLip { get; set; } = 8;
        public double Row2StudGauge { get; set; } = .55;
        public double Row2TrackWidth { get; set; } = 76;
        public double Row2TrackFlange { get; set; } = 35;
        public double Row2TrackGauge { get; set; } = .55;
        public double Row2StudSpacing { get; set; } = 610;
        public double Row2Offset { get; set; } = 305;
        public double ElevationViewGap { get; set; } = 500;
        internal DraftSettings RowSettings(int row)
        {
            var a=Clone();a.FrameRows=1;a.AutoStudDirection=false;
            // Never create a longitudinal board on the centre/cavity side.
            if(row==1)a.FaceB=Array.Empty<double>();
            else
            {
                a.FaceA=Array.Empty<double>();
                if(!Row2Same)
                {
                    a.StudWidth=Row2StudWidth;a.StudFlange=Row2StudFlange;a.StudLip=Row2StudLip;a.StudGauge=Row2StudGauge;
                    a.TrackWidth=Row2TrackWidth;a.TrackFlange=Row2TrackFlange;a.TrackGauge=Row2TrackGauge;a.StudSpacing=Row2StudSpacing;
                }
                if(RowAlignment==DoubleWallAlignment.Custom)a.StartOffset=Row2Offset;
                else if(RowAlignment==DoubleWallAlignment.Staggered)a.StartOffset=(StartOffset+a.StudSpacing/2)%a.StudSpacing;
            }
            a.DrawSheets=DrawSheets&&(a.FaceA.Length+a.FaceB.Length>0);
            return a;
        }
        public double StudSpacing { get; set; } = 610;
        public double MaxXpGap { get; set; } = 1220.0 / 3;
        public double StartOffset { get; set; } = 0;
        public bool Reverse { get; set; }
        public bool AutoStudDirection { get; set; }
        public bool FlipProfile { get; set; }
        public bool DrawStuds { get; set; } = true;
        public bool DrawTracks { get; set; } = true;
        public bool UseDynamicStudBlock { get; set; }
        public bool UseDynamicTrackBlock { get; set; }
        public bool UseDynamicSheetBlock { get; set; }
        public bool UsesDynamicBlock(DraftMemberRole role) => Mode==DraftMode.WallElevation &&
            (role==DraftMemberRole.VerticalStud && DrawStuds && UseDynamicStudBlock || role==DraftMemberRole.HorizontalTrack && DrawTracks && UseDynamicTrackBlock ||
             role==DraftMemberRole.SheetRectangle && DrawSheets && UseDynamicSheetBlock ||
             role==DraftMemberRole.VerticalStudRow2 && FrameRows==2 && !Row2Same && DrawStuds && UseDynamicStudBlock ||
             role==DraftMemberRole.HorizontalTrackRow2 && FrameRows==2 && !Row2Same && DrawTracks && UseDynamicTrackBlock);
        public DraftMemberRole DynamicRole(DraftPath path)
        {
            if(path==null)return DraftMemberRole.None;
            if(path.FrameRow==2&&FrameRows==2&&!Row2Same)
            {
                if(path.MemberRole==DraftMemberRole.VerticalStud&&UsesDynamicBlock(DraftMemberRole.VerticalStudRow2))return DraftMemberRole.VerticalStudRow2;
                if(path.MemberRole==DraftMemberRole.HorizontalTrack&&UsesDynamicBlock(DraftMemberRole.HorizontalTrackRow2))return DraftMemberRole.HorizontalTrackRow2;
            }
            if(UsesDynamicBlock(path.MemberRole))return path.MemberRole;
            return UsesDynamicBlock(DraftMemberRole.SheetRectangle)&&path.IsBoardRectangle
                ?DraftMemberRole.SheetRectangle:DraftMemberRole.None;
        }
        public bool DrawSheets { get; set; }
        public bool DrawDimensions { get; set; } = true;
        public bool DoubleJamb { get; set; }
        public bool SelectWallOpenings { get; set; }
        public double OpeningSetback { get; set; }
        public bool AllowCrossSeamsWithoutContinuousBacking { get; set; }
        public bool ReuseOffcuts { get; set; } = true;
        public double SheetWidth { get; set; } = 1220;
        public double SheetLength { get; set; } = 2440;
        public double MinimumPiece { get; set; } = 100;
        public double MinimumStagger { get; set; } = 100;
        public double Kerf { get; set; } = 0;
        public int PreferredStart { get; set; }
        public SheetDirection SheetDirection { get; set; } = SheetDirection.Parallel;
        public double[] FaceA { get; set; } = new[] { 12.7 };
        public double[] FaceB { get; set; } = new[] { 12.7 };
        public double[] CeilingLayers { get; set; } = new[] { 9.0 };
        public string StudLayer { get; set; } = HcfLayerNames.WallStud;
        public string TrackLayer { get; set; } = HcfLayerNames.WallTrack;
        public string OpeningLayer { get; set; } = HcfLayerNames.WallOpening;
        public string SheetLayerA { get; set; } = HcfLayerNames.WallSheetA;
        public string SheetLayerB { get; set; } = HcfLayerNames.WallSheetB;
        public string CeilingSheetLayer { get; set; } = HcfLayerNames.TcSheet;
        private string dimLayer;
        public string DimLayer { get => dimLayer ?? (Mode == DraftMode.ConcealedSheets ? HcfLayerNames.TcSheetDim : HcfLayerNames.WallDim); set => dimLayer = value; }
        public string DimStyle { get; set; } = "";
        public DraftSettings Clone()
        {
            var clone = (DraftSettings)MemberwiseClone();
            clone.FaceA = (double[])FaceA.Clone(); clone.FaceB = (double[])FaceB.Clone();
            clone.CeilingLayers = (double[])CeilingLayers.Clone();
            return clone;
        }
        public string Layer(DraftKind kind, int layer = 0, int frameRow = 0)
        {
            string FrameLayer(string name)=>FrameRows==2&&frameRow>0?name+"_H"+frameRow:name;
            switch (kind)
            {
                case DraftKind.Stud: return FrameLayer(StudLayer);
                case DraftKind.Track: return FrameLayer(TrackLayer);
                case DraftKind.Opening: return FrameLayer(StudLayer); // legacy callers without an explicit member role
                case DraftKind.OpeningSymbol: return HcfLayerNames.WallOpeningSymbol;
                case DraftKind.SheetReturn: return HcfLayerNames.WallReturnSheet;
                case DraftKind.SheetA: return HcfLayerNames.SheetLayer(SheetLayerA, layer);
                case DraftKind.SheetB: return HcfLayerNames.SheetLayer(SheetLayerB, layer);
                case DraftKind.SheetCeiling: return HcfLayerNames.SheetLayer(CeilingSheetLayer, layer);
                default: return FrameLayer(DimLayer);
            }
        }
        public void ValidateOutputLayers(DraftPlan plan)
        {
            if(plan==null)throw new ArgumentNullException(nameof(plan));
            var roles=new Dictionary<string,(DraftKind kind,int index,int row)>(StringComparer.OrdinalIgnoreCase);
            void Register(DraftKind kind,int index,int row)
            {
                var layer=Layer(kind,index,row);
                if(string.IsNullOrWhiteSpace(layer))throw new InvalidOperationException("Thiếu tên layer đầu ra.");
                if(roles.TryGetValue(layer,out var prior))
                {
                    if(prior.kind!=kind||prior.index!=index||prior.row!=row)
                        throw new InvalidOperationException("Layer '"+layer+"' dùng chung cho hai nhóm/lớp đầu ra; đặt tên riêng để giữ đúng màu và quản lý từng lớp.");
                    return;
                }
                roles.Add(layer,(kind,index,row));
            }
            foreach(var path in plan.Paths)
                if(DynamicRole(path)==DraftMemberRole.None)Register(path.OutputKind,path.LayerIndex,path.FrameRow);
            foreach(var dim in plan.Dimensions)Register(DraftKind.Dimension,0,dim.FrameRow);
        }
        public string Fingerprint()
        {
            // Canonical independent of UI formatting, comparison culture and array identity.
            string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
            return string.Join("|", new [] {
                Mode.ToString(), FrameRows.ToString(), FrameRows==2?string.Join(":",new[]{N(FrameGap),RowAlignment.ToString(),Row2Same.ToString(),
                    Row2Same?"":string.Join(",",new[]{N(Row2StudWidth),N(Row2StudFlange),N(Row2StudLip),N(Row2StudGauge),N(Row2TrackWidth),N(Row2TrackFlange),N(Row2TrackGauge),N(Row2StudSpacing)}),
                    RowAlignment==DoubleWallAlignment.Custom?N(Row2Offset):"",Mode==DraftMode.WallElevation?N(ElevationViewGap):""}):"",
                N(StudWidth), N(StudFlange), N(StudLip), N(StudGauge),
                N(TrackWidth), N(TrackFlange), N(TrackGauge), N(StudSpacing), N(MaxXpGap), N(StartOffset),
                Reverse.ToString(), AutoStudDirection.ToString(), FlipProfile.ToString(), DrawStuds.ToString(), DrawTracks.ToString(),
                DrawSheets.ToString(), DrawDimensions.ToString(), DoubleJamb.ToString(),SelectWallOpenings.ToString(),N(OpeningSetback),
                UseDynamicStudBlock.ToString(), UseDynamicTrackBlock.ToString(), UseDynamicSheetBlock.ToString(),
                AllowCrossSeamsWithoutContinuousBacking.ToString(), ReuseOffcuts.ToString(), N(SheetWidth), N(SheetLength),
                N(MinimumPiece), N(MinimumStagger), N(Kerf), PreferredStart.ToString(), SheetDirection.ToString(),
                string.Join(",", FaceA.Select(N)), string.Join(",", FaceB.Select(N)), string.Join(",", CeilingLayers.Select(N)),
                StudLayer, TrackLayer, SheetLayerA, SheetLayerB, CeilingSheetLayer, DimLayer, DimStyle
            });
        }
        public void Validate()
        {
            void Range(double x, double min, double max, string label)
            {
                if (double.IsNaN(x) || double.IsInfinity(x) || x < min || x > max)
                    throw new InvalidOperationException("Thông số ngoài phạm vi: " + label);
            }
            if(!Enum.IsDefined(typeof(DraftMode),Mode))throw new InvalidOperationException("Chế độ vẽ không hợp lệ.");
            bool ceiling=Mode==DraftMode.ConcealedSheets;
            bool boardLayout=ceiling||Mode==DraftMode.WallElevation&&DrawSheets;
            void Layers(double[] list)
            {
                if(list==null||list.Length>4)throw new InvalidOperationException("Tối đa 4 lớp cho mỗi mặt trong TEST.");
                foreach(var t in list)Range(t,1,100,"Dày tấm");
            }
            void LayerName(string layer)
            {
                if (string.IsNullOrWhiteSpace(layer) || layer.Length > 180 ||
                    layer.Any(c => char.IsControl(c) || "<>/\\\":;?*|,=".IndexOf(c) >= 0))
                    throw new InvalidOperationException("Tên layer không hợp lệ.");
            }
            if(!ceiling)
            {
                Range(StudWidth,10,1000,"C rộng");Range(StudFlange,5,500,"C cánh");
                Range(StudLip,0,StudWidth/2-.01,"C mép");Range(StudGauge,.1,Math.Min(StudFlange,StudWidth)/3,"C dày thép");
                Range(TrackWidth,10,1000,"U rộng");Range(TrackFlange,5,500,"U cánh");
                Range(TrackGauge,.1,Math.Min(TrackFlange,TrackWidth)/3,"U dày thép");
                if(DrawStuds||Mode==DraftMode.WallElevation&&DrawSheets)
                {Range(StudSpacing,StudFlange+.1,5000,"Bước C");Range(StartOffset,0,StudSpacing,"Lệch đầu");}
                if(!DrawStuds&&!DrawTracks&&!DrawSheets)
                    throw new InvalidOperationException("Chưa chọn nhóm đối tượng cần vẽ.");
                if(Math.Abs(StudWidth-TrackWidth)>5)
                    throw new InvalidOperationException("C và U không đồng quy cách; kiểm tra trước khi tạo (TEST).");
                // Wall plan uses face thickness for its physical corner envelope even
                // when boards are not drawn; elevation framing does not need board values.
                if(Mode==DraftMode.WallPlan||DrawSheets){Layers(FaceA);Layers(FaceB);}
                if(DrawSheets&&FaceA.Length+FaceB.Length==0)
                    throw new InvalidOperationException("Chọn ít nhất một lớp tấm vách.");
                if(DrawStuds&&(Mode!=DraftMode.WallElevation||!UseDynamicStudBlock))LayerName(StudLayer);
                if(DrawTracks&&(Mode!=DraftMode.WallElevation||!UseDynamicTrackBlock))LayerName(TrackLayer);
                Range(OpeningSetback,0,500,"Lùi xương từ mép hoàn thiện");
                if(DrawSheets&&FaceA.Length>0)LayerName(SheetLayerA);
                if(DrawSheets&&FaceB.Length>0)LayerName(SheetLayerB);
            }
            else
            {
                Range(MaxXpGap,20,2000,"Bước XP tối đa");
                Layers(CeilingLayers);
                if(CeilingLayers.Length==0)throw new InvalidOperationException("Chọn ít nhất một lớp tấm trần chìm.");
                LayerName(CeilingSheetLayer);
            }
            if(boardLayout)
            {
                Range(SheetWidth,100,5000,"Rộng tấm");Range(SheetLength,SheetWidth,10000,"Dài tấm");
                Range(MinimumPiece,1,SheetWidth,"Mảnh nhỏ nhất");Range(MinimumStagger,0,SheetWidth,"So le nhỏ nhất");
                Range(Kerf,0,10,"Khe cắt");
                if(PreferredStart<0||PreferredStart>2)throw new InvalidOperationException("Điểm bắt đầu không hợp lệ.");
                if(!Enum.IsDefined(typeof(SheetDirection),SheetDirection))throw new InvalidOperationException("Hướng tấm không hợp lệ.");
            }
            if(DrawDimensions)LayerName(DimLayer);
            if(!ceiling)
            {
                if(FrameRows!=1&&FrameRows!=2)throw new InvalidOperationException("Chỉ hỗ trợ 1 hoặc 2 hàng khung.");
                if(FrameRows==2)
                {
                    Range(FrameGap,0,1000,"Khe giữa hai hàng");
                    if(!Enum.IsDefined(typeof(DoubleWallAlignment),RowAlignment))throw new InvalidOperationException("Bố trí hàng 2 không hợp lệ.");
                    if(Mode==DraftMode.WallElevation)
                    {
                        Range(ElevationViewGap,100,10000,"Khoảng cách mặt đứng hàng 2");
                        // The second elevation's overall height DIM is 150 mm
                        // left of its origin. Reserve clearance from row 1.
                        if(DrawDimensions&&ElevationViewGap<200)
                            throw new InvalidOperationException("Khoảng cách hai mặt đứng tối thiểu 200 mm khi bật kích thước.");
                    }
                    if(!Row2Same&&RowAlignment!=DoubleWallAlignment.Custom&&Math.Abs(Row2StudSpacing-StudSpacing)>.001)
                        throw new InvalidOperationException("Cùng tim/so le cần cùng bước C; chọn lệch đầu tùy chỉnh khi hai bước khác nhau.");
                    var row2=RowSettings(2);
                    // Validate the second physical section even if this face is hidden.
                    if(!row2.DrawStuds&&!row2.DrawTracks&&!row2.DrawSheets)row2.DrawTracks=true;
                    row2.Validate();
                }
            }
        }
    }
    public sealed class DraftPath
    {
        public List<Point2> Points { get; } = new List<Point2>();
        public bool Closed { get; }
        public DraftKind Kind { get; }
        public int LayerIndex { get; }
        public int FrameRow { get; }
        public DraftMemberRole MemberRole { get; }
        public bool IsBoardRectangle
        {
            get
            {
                if((Kind!=DraftKind.SheetA&&Kind!=DraftKind.SheetB)||!Closed||Points.Count!=4)return false;
                const double eps=1e-6;
                var x0=Points.Min(p=>p.X);var x1=Points.Max(p=>p.X);var y0=Points.Min(p=>p.Y);var y1=Points.Max(p=>p.Y);
                if(x1-x0<=eps||y1-y0<=eps)return false;
                var corners=Points.Select(p=>(Math.Abs(p.X-x0)<=eps?0:Math.Abs(p.X-x1)<=eps?1:-1,
                    Math.Abs(p.Y-y0)<=eps?0:Math.Abs(p.Y-y1)<=eps?1:-1)).ToArray();
                return corners.All(c=>c.Item1>=0&&c.Item2>=0)&&corners.Distinct().Count()==4&&
                    Enumerable.Range(0,4).All(i=>(corners[i].Item1==corners[(i+1)%4].Item1)!=(corners[i].Item2==corners[(i+1)%4].Item2));
            }
        }
        // Opening reinforcement is still semantically identifiable, but shares
        // the actual C/U layer and color in Preview and Create. Plan opening
        // paths are C sections (MemberRole.None prevents native block use).
        public DraftKind OutputKind => Kind!=DraftKind.Opening?Kind:MemberRole==DraftMemberRole.HorizontalTrack?DraftKind.Track:DraftKind.Stud;
        public DraftPath(IEnumerable<Point2> points, bool closed, DraftKind kind, int layerIndex = 0, DraftMemberRole memberRole = DraftMemberRole.None, int frameRow=0)
        { Points.AddRange(points); Closed = closed; Kind = kind; LayerIndex = layerIndex; MemberRole = memberRole; FrameRow=frameRow; }
    }
    public sealed class DraftDim
    {
        public Point2 A { get; }
        public Point2 B { get; }
        public Point2 Offset { get; }
        public int FrameRow {get;}
        public DraftDim(Point2 a, Point2 b, Point2 offset,int frameRow=0) { A = a; B = b; Offset = offset; FrameRow=frameRow; }
    }
    public sealed class DraftPlan
    {
        public DraftMode Mode { get; internal set; }
        public List<DraftPath> Paths { get; } = new List<DraftPath>();
        public List<DraftDim> Dimensions { get; } = new List<DraftDim>();
        public List<string> Notes { get; } = new List<string>();
        public List<SheetPick> Candidates { get; } = new List<SheetPick>();
        public int StudCount { get; internal set; }
        public bool ResolvedStudReverse { get; internal set; }
        internal int ShortStudBays { get; set; }
        internal double StudGapPenalty { get; set; }
        public int TrackCount { get; internal set; }
        public int OpeningCount { get; internal set; }
        public int SheetCount { get; internal set; }
        // Evidence from the chosen clipped sheet geometry, not from an allow flag.
        public bool HasUnverifiedCrossSeams { get; internal set; }
        public int OriginalSheets { get; internal set; }
        public double PurchasedArea { get; internal set; }
        public double CoveredArea { get; internal set; }
        public double ReusableRemainder { get; internal set; }
        public double ScrapArea => Math.Max(0, PurchasedArea - CoveredArea - ReusableRemainder);
        public string Summary
        {
            get
            {
                if(Mode==DraftMode.WallPlan)
                    return string.Format(CultureInfo.InvariantCulture,
                        "Mặt bằng • C: {0} • Nét U: {1} • Mép tấm: {2} • Lỗ mở: {3}. Không bóc số tấm từ mặt bằng.",
                        StudCount,Paths.Count(p=>p.Kind==DraftKind.Track),
                        Paths.Count(p=>p.Kind==DraftKind.SheetA||p.Kind==DraftKind.SheetB||p.Kind==DraftKind.SheetReturn),OpeningCount);
                var stock=string.Format(CultureInfo.InvariantCulture,
                    "Mảnh tấm {0} • Tấm nguyên {1} • Dư {2:0.###} m² • Hao {3:0.###} m²",
                    SheetCount,OriginalSheets,ReusableRemainder/1e6,ScrapArea/1e6);
                return Mode==DraftMode.ConcealedSheets?stock:
                    string.Format(CultureInfo.InvariantCulture,"Mặt đứng • C/U đã vẽ {0}/{1} • Lỗ mở {2} • {3}",
                        StudCount,TrackCount,OpeningCount,stock);
            }
        }
        public void Transform(Func<Point2, Point2> map)
        {
            foreach (var path in Paths)
                for (var i=0; i<path.Points.Count; i++) path.Points[i] = map(path.Points[i]);
            for (var i=0;i<Dimensions.Count;i++)
            { var d=Dimensions[i]; Dimensions[i]=new DraftDim(map(d.A),map(d.B),map(d.Offset),d.FrameRow); }
        }
    }
    public sealed class SheetPick
    {
        public string Direction { get; internal set; }
        public string Scope { get; internal set; }
        public int OriginalSheets { get; internal set; }
        public double CoveredArea { get; internal set; }
        public double ReusableArea { get; internal set; }
        public int Pieces { get; internal set; }
        public bool Selected { get; internal set; }
        public string Error { get; internal set; }
        public override string ToString() => (string.IsNullOrEmpty(Scope)?"":Scope+" • ")+(Error == null ?
            string.Format(CultureInfo.InvariantCulture,"{0}: {1} tấm nguyên, {2} mảnh, dư {3:0.###} m²{4}",
                Direction,OriginalSheets,Pieces,ReusableArea/1e6, Selected ? " ✓" : "") :
            Direction + ": " + Error);
    }
    public readonly struct OpenRect
    {
        public OpenRect(double left,double bottom,double right,double top)
        { Left=left; Bottom=bottom; Right=right; Top=top; }
        public double Left { get; }
        public double Bottom { get; }
        public double Right { get; }
        public double Top { get; }
        public bool Contains(double x,double y) => x>Left && x<Right && y>Bottom && y<Top;
    }
}
