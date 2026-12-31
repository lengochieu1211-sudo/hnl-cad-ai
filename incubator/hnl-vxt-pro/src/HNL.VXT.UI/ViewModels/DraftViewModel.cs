using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Utilities;
using HNL.VXT.UI.Hosting;
using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.UI.ViewModels
{
    public sealed class DraftViewModel : INotifyPropertyChanged
    {
        private readonly IVxtDraftHost host;
        private readonly IVxtHostBridge resourceHost;
        public string[] DimStyleOptions=>HcfDimStyleChoice.Options(resourceHost?.GetDimStyleNames());
        public string SelectedDimStyle { get => string.IsNullOrWhiteSpace(DimStyle)?HcfDimStyleChoice.Current:DimStyle; set => DimStyle=HcfDimStyleChoice.BaseName(value)==string.Empty&&!HcfDimStyleChoice.IsCreate(value)?string.Empty:value; }
        public bool IsCeiling { get; }
        public bool Available => host!=null;
        public bool CanRequestDraft => Available&&(!IsCeiling||DrawSheets);
        private string status="Chưa xem trước. TEST hình học 2D.";
        private bool ready;
        private bool busy;
        private string pendingFingerprint;
        public string Status=>VxtLanguage.Status(status);
        public string StatusHeadline=>Status.Split(new[]{'\n'},2)[0];
        public string StatusDetails=>Status.IndexOf('\n')>=0?Status.Substring(Status.IndexOf('\n')+1):"";
        public bool HasStatusHeadline=>!string.IsNullOrWhiteSpace(StatusHeadline);
        public bool HasStatusDetails=>!string.IsNullOrWhiteSpace(StatusDetails);
        public string[] WallModes {get;}=new[] {"Mặt bằng","Mặt đứng"};
        public string[] Directions {get;}
        public bool IsWallElevation=>!IsCeiling&&WallMode=="Mặt đứng";
        public bool IsSheetLayoutRequired=>IsCeiling||(IsWallElevation&&DrawSheets);
        private string wallMode="Mặt bằng";
        public string WallMode{get=>wallMode;set{if(!WallModes.Contains(value))return;Assign(ref wallMode,value,nameof(WallMode));}}
        private string direction;
        public string Direction{get=>direction;set{if(!Directions.Contains(value))return;Assign(ref direction,value,nameof(Direction));}}
        public string[] SheetStarts{get;}=new[]{"Tự động chọn","Từ biên đầu","Từ biên cuối"};
        private string sheetStart="Tự động chọn";
        public string SheetStart{get=>sheetStart;set{if(!SheetStarts.Contains(value))return;Assign(ref sheetStart,value,nameof(SheetStart));}}
        public string[] FrameRowOptions {get;}=new[]{"1 hàng","2 hàng"};
        private string frameRowChoice="1 hàng";
        public string FrameRowChoice{get=>frameRowChoice;set{if(FrameRowOptions.Contains(value))Assign(ref frameRowChoice,value,nameof(FrameRowChoice));}}
        public bool IsDoubleWall=>!IsCeiling&&FrameRowChoice=="2 hàng";
        public bool IsDoubleWallElevation=>IsDoubleWall&&IsWallElevation;
        public string[] RowAlignmentOptions {get;}=new[]{"Cùng tim","So le","Lệch đầu tùy chỉnh"};
        private string rowAlignmentChoice="So le";
        public string RowAlignmentChoice{get=>rowAlignmentChoice;set{if(RowAlignmentOptions.Contains(value))Assign(ref rowAlignmentChoice,value,nameof(RowAlignmentChoice));}}
        public bool IsRow2Custom=>IsDoubleWall&&RowAlignmentChoice=="Lệch đầu tùy chỉnh";
        private bool row2Same=true;
        public bool Row2Same{get=>row2Same;set=>Assign(ref row2Same,value,nameof(Row2Same));}
        public bool IsRow2Independent=>IsDoubleWall&&!Row2Same;
        private string _dualFrameGap="20";
        public string FrameGap{get=>_dualFrameGap;set=>Assign(ref _dualFrameGap,value,nameof(FrameGap));}
        private string _dualRow2StudWidth="76";
        public string Row2StudWidth{get=>_dualRow2StudWidth;set=>Assign(ref _dualRow2StudWidth,value,nameof(Row2StudWidth));}
        private string _dualRow2StudFlange="35";
        public string Row2StudFlange{get=>_dualRow2StudFlange;set=>Assign(ref _dualRow2StudFlange,value,nameof(Row2StudFlange));}
        private string _dualRow2StudLip="8";
        public string Row2StudLip{get=>_dualRow2StudLip;set=>Assign(ref _dualRow2StudLip,value,nameof(Row2StudLip));}
        private string _dualRow2StudGauge="0.55";
        public string Row2StudGauge{get=>_dualRow2StudGauge;set=>Assign(ref _dualRow2StudGauge,value,nameof(Row2StudGauge));}
        private string _dualRow2TrackWidth="76";
        public string Row2TrackWidth{get=>_dualRow2TrackWidth;set=>Assign(ref _dualRow2TrackWidth,value,nameof(Row2TrackWidth));}
        private string _dualRow2TrackFlange="35";
        public string Row2TrackFlange{get=>_dualRow2TrackFlange;set=>Assign(ref _dualRow2TrackFlange,value,nameof(Row2TrackFlange));}
        private string _dualRow2TrackGauge="0.55";
        public string Row2TrackGauge{get=>_dualRow2TrackGauge;set=>Assign(ref _dualRow2TrackGauge,value,nameof(Row2TrackGauge));}
        private string _dualRow2StudSpacing="610";
        public string Row2StudSpacing{get=>_dualRow2StudSpacing;set=>Assign(ref _dualRow2StudSpacing,value,nameof(Row2StudSpacing));}
        private string _dualRow2Offset="305";
        public string Row2Offset{get=>_dualRow2Offset;set=>Assign(ref _dualRow2Offset,value,nameof(Row2Offset));}
        private string _dualElevationViewGap="500";
        public string ElevationViewGap{get=>_dualElevationViewGap;set=>Assign(ref _dualElevationViewGap,value,nameof(ElevationViewGap));}
        private string _draftStudWidth="76";
        public string StudWidth{get=>_draftStudWidth;set=>Assign(ref _draftStudWidth,value,nameof(StudWidth));}
        private string _draftStudFlange="35";
        public string StudFlange{get=>_draftStudFlange;set=>Assign(ref _draftStudFlange,value,nameof(StudFlange));}
        private string _draftStudLip="8";
        public string StudLip{get=>_draftStudLip;set=>Assign(ref _draftStudLip,value,nameof(StudLip));}
        private string _draftStudGauge="0.55";
        public string StudGauge{get=>_draftStudGauge;set=>Assign(ref _draftStudGauge,value,nameof(StudGauge));}
        private string _draftTrackWidth="76";
        public string TrackWidth{get=>_draftTrackWidth;set=>Assign(ref _draftTrackWidth,value,nameof(TrackWidth));}
        private string _draftTrackFlange="35";
        public string TrackFlange{get=>_draftTrackFlange;set=>Assign(ref _draftTrackFlange,value,nameof(TrackFlange));}
        private string _draftTrackGauge="0.55";
        public string TrackGauge{get=>_draftTrackGauge;set=>Assign(ref _draftTrackGauge,value,nameof(TrackGauge));}
        private string _draftStudSpacing="610";
        public string StudSpacing{get=>_draftStudSpacing;set=>Assign(ref _draftStudSpacing,value,nameof(StudSpacing));}
        private string _draftMaxXpGap="1220/3";
        public string MaxXpGap{get=>_draftMaxXpGap;set=>Assign(ref _draftMaxXpGap,value,nameof(MaxXpGap));}
        // Preserve the exact expression (1220/3 by default) and expose a numeric adapter
        // to the same CAD-localized HnlNumericBox used by FurringSpacing.
        public double MaxXpGapNumeric
        {
            get=>NumericExpressionEvaluator.TryEvaluate(MaxXpGap,out var n)?n:1220.0/3.0;
            set
            {
                if(!NumericExpressionEvaluator.IsFinite(value)||value<=0)return;
                if(NumericExpressionEvaluator.TryEvaluate(MaxXpGap,out var previous)&&previous==value)return;
                MaxXpGap=value.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        private string _draftStartOffset="0";
        public string StartOffset{get=>_draftStartOffset;set=>Assign(ref _draftStartOffset,value,nameof(StartOffset));}
        private int studDirectionIndex;
        public string[] StudDirections=>IsWallElevation?new[]{"Tự động","Trái → phải","Phải → trái"}:new[]{"Tự động","Từ đầu tuyến","Từ cuối tuyến"};
        public string StudDirection
        {
            get=>StudDirections[studDirectionIndex];
            set{var i=Array.IndexOf(StudDirections,value);if(i>=0)Assign(ref studDirectionIndex,i,nameof(StudDirection));}
        }
        public bool Reverse=>studDirectionIndex==2;
        private bool _draftFlipProfile;
        public bool FlipProfile{get=>_draftFlipProfile;set=>Assign(ref _draftFlipProfile,value,nameof(FlipProfile));}
        private bool _draftDrawStuds=true;
        public bool DrawStuds{get=>_draftDrawStuds;set=>Assign(ref _draftDrawStuds,value,nameof(DrawStuds));}
        private bool _draftDrawTracks=true;
        public bool DrawTracks{get=>_draftDrawTracks;set=>Assign(ref _draftDrawTracks,value,nameof(DrawTracks));}
        private bool useDynamicStudBlock,useDynamicTrackBlock,useDynamicSheetBlock;
        public bool UseDynamicStudBlock{get=>useDynamicStudBlock;set=>Assign(ref useDynamicStudBlock,value,nameof(UseDynamicStudBlock));}
        public bool UseDynamicTrackBlock{get=>useDynamicTrackBlock;set=>Assign(ref useDynamicTrackBlock,value,nameof(UseDynamicTrackBlock));}
        public bool UseDynamicSheetBlock{get=>useDynamicSheetBlock;set=>Assign(ref useDynamicSheetBlock,value,nameof(UseDynamicSheetBlock));}
        private bool drawSheets;
        public bool DrawSheets{get=>drawSheets;set{Assign(ref drawSheets,value,nameof(DrawSheets));}}
        private bool _draftDrawDimensions=true;
        public bool DrawDimensions{get=>_draftDrawDimensions;set=>Assign(ref _draftDrawDimensions,value,nameof(DrawDimensions));}
        private bool _draftDoubleJamb;
        private bool selectWallOpenings;
        public bool SelectWallOpenings{get=>selectWallOpenings;set=>Assign(ref selectWallOpenings,value,nameof(SelectWallOpenings));}
        private string _draftOpeningSetback="0";
        public string OpeningSetback{get=>_draftOpeningSetback;set=>Assign(ref _draftOpeningSetback,value,nameof(OpeningSetback));}
        public bool DoubleJamb{get=>_draftDoubleJamb;set=>Assign(ref _draftDoubleJamb,value,nameof(DoubleJamb));}
        private bool _draftAllowCrossSeams;
        public bool AllowCrossSeams{get=>_draftAllowCrossSeams;set=>Assign(ref _draftAllowCrossSeams,value,nameof(AllowCrossSeams));}
        private bool _draftReuseOffcuts=true;
        public bool ReuseOffcuts{get=>IsCeiling||_draftReuseOffcuts;set=>Assign(ref _draftReuseOffcuts,IsCeiling||value,nameof(ReuseOffcuts));}
        private string _draftSheetWidth="1220";
        public string SheetWidth{get=>_draftSheetWidth;set=>Assign(ref _draftSheetWidth,value,nameof(SheetWidth));}
        private string _draftSheetLength="2440";
        public string SheetLength{get=>_draftSheetLength;set=>Assign(ref _draftSheetLength,value,nameof(SheetLength));}
        private string _draftMinimumPiece="100";
        public string MinimumPiece{get=>_draftMinimumPiece;set=>Assign(ref _draftMinimumPiece,value,nameof(MinimumPiece));}
        private string _draftMinimumStagger="100";
        public string MinimumStagger{get=>_draftMinimumStagger;set=>Assign(ref _draftMinimumStagger,value,nameof(MinimumStagger));}
        private string _draftKerf="0";
        public string Kerf{get=>_draftKerf;set=>Assign(ref _draftKerf,value,nameof(Kerf));}
        private string _draftFaceA="12.7";
        public string FaceA{get=>_draftFaceA;set=>Assign(ref _draftFaceA,value,nameof(FaceA));}
        private string _draftFaceB="12.7";
        public string FaceB{get=>_draftFaceB;set=>Assign(ref _draftFaceB,value,nameof(FaceB));}
        private string _draftCeilingLayers="9";
        public string CeilingLayers{get=>_draftCeilingLayers;set=>Assign(ref _draftCeilingLayers,value,nameof(CeilingLayers));}
        private string _draftStudLayer=HcfLayerNames.WallStud;
        public string StudLayer{get=>_draftStudLayer;set=>Assign(ref _draftStudLayer,value,nameof(StudLayer));}
        private string _draftTrackLayer=HcfLayerNames.WallTrack;
        public string TrackLayer{get=>_draftTrackLayer;set=>Assign(ref _draftTrackLayer,value,nameof(TrackLayer));}
        private string _draftOpeningLayer=HcfLayerNames.WallOpening;
        public string OpeningLayer{get=>_draftOpeningLayer;set=>Assign(ref _draftOpeningLayer,value,nameof(OpeningLayer));}
        private string _draftSheetLayerA=HcfLayerNames.WallSheetA;
        public string SheetLayerA{get=>_draftSheetLayerA;set=>Assign(ref _draftSheetLayerA,value,nameof(SheetLayerA));}
        private string _draftSheetLayerB=HcfLayerNames.WallSheetB;
        public string SheetLayerB{get=>_draftSheetLayerB;set=>Assign(ref _draftSheetLayerB,value,nameof(SheetLayerB));}
        private string _draftCeilingSheetLayer=HcfLayerNames.TcSheet;
        public string CeilingSheetLayer{get=>_draftCeilingSheetLayer;set=>Assign(ref _draftCeilingSheetLayer,value,nameof(CeilingSheetLayer));}
        private string _draftDimLayer;
        public string DimLayer{get=>_draftDimLayer;set=>Assign(ref _draftDimLayer,value,nameof(DimLayer));}
        private string _draftDimStyle="";
        public string DimStyle{get=>_draftDimStyle;set{Assign(ref _draftDimStyle,value,nameof(DimStyle));PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(SelectedDimStyle)));}}
        public void RefreshDimStyles(bool created=false)
        {
            _draftDimStyle=created?HcfDimStyleChoice.DimName:string.Empty;
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(DimStyleOptions)));
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(DimStyle)));
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(SelectedDimStyle)));
        }
        public void RefreshDecimalFormat(string separator)
        {
            void Update(ref string field,string property,bool layers=false)
            {
                var next=HcfDecimalFormat.ReformatExpression(field,separator,layers);
                if(next==field)return;
                field=next;PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(property));
            }
            Update(ref _dualFrameGap,nameof(FrameGap));
            Update(ref _dualRow2StudWidth,nameof(Row2StudWidth));
            Update(ref _dualRow2StudFlange,nameof(Row2StudFlange));
            Update(ref _dualRow2StudLip,nameof(Row2StudLip));
            Update(ref _dualRow2StudGauge,nameof(Row2StudGauge));
            Update(ref _dualRow2TrackWidth,nameof(Row2TrackWidth));
            Update(ref _dualRow2TrackFlange,nameof(Row2TrackFlange));
            Update(ref _dualRow2TrackGauge,nameof(Row2TrackGauge));
            Update(ref _dualRow2StudSpacing,nameof(Row2StudSpacing));
            Update(ref _dualRow2Offset,nameof(Row2Offset));
            Update(ref _dualElevationViewGap,nameof(ElevationViewGap));
            Update(ref _draftStudWidth,nameof(StudWidth));
            Update(ref _draftStudFlange,nameof(StudFlange));
            Update(ref _draftStudLip,nameof(StudLip));
            Update(ref _draftStudGauge,nameof(StudGauge));
            Update(ref _draftTrackWidth,nameof(TrackWidth));
            Update(ref _draftTrackFlange,nameof(TrackFlange));
            Update(ref _draftTrackGauge,nameof(TrackGauge));
            Update(ref _draftStudSpacing,nameof(StudSpacing));
            Update(ref _draftMaxXpGap,nameof(MaxXpGap));
            Update(ref _draftStartOffset,nameof(StartOffset));
            Update(ref _draftOpeningSetback,nameof(OpeningSetback));
            Update(ref _draftSheetWidth,nameof(SheetWidth));
            Update(ref _draftSheetLength,nameof(SheetLength));
            Update(ref _draftMinimumPiece,nameof(MinimumPiece));
            Update(ref _draftMinimumStagger,nameof(MinimumStagger));
            Update(ref _draftKerf,nameof(Kerf));
            Update(ref _draftFaceA,nameof(FaceA),true);
            Update(ref _draftFaceB,nameof(FaceB),true);
            Update(ref _draftCeilingLayers,nameof(CeilingLayers),true);
        }
        public ICommand PreviewCommand{get;}
        public ICommand CreateCommand{get;}
        public ICommand HideCommand{get;}
        public DraftViewModel(IVxtHostBridge bridge,bool ceiling)
        {
            host=bridge as IVxtDraftHost;resourceHost=bridge;IsCeiling=ceiling;
            if(ceiling)status=string.Empty;
            _draftDimLayer=ceiling?HcfLayerNames.TcSheetDim:HcfLayerNames.WallDim;
            Directions=ceiling?new[]{"Song song XP","Vuông góc XP","Tự động kết hợp"}:new[]{"Tấm đứng","Tấm ngang","Tự động kết hợp"};direction=Directions[0];
            PreviewCommand=new RelayCommand(()=>Request(false),()=>CanRequestDraft&&!busy);
            CreateCommand=new RelayCommand(()=>Request(true),()=>CanRequestDraft&&ready&&!busy);
            HideCommand=new RelayCommand(()=>{pendingFingerprint=null;host?.ClearDraft();SetStatus("Đã ẩn xem trước.",false);},()=>Available);
        }
        public void NotifyLanguageChanged()
        {
            foreach(var property in new[]{nameof(Status),nameof(StatusHeadline),nameof(StatusDetails),nameof(HasStatusHeadline),nameof(HasStatusDetails)})
                PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(property));
        }
        public void SetStatus(string value,bool canCreate)
        {
            if(canCreate)
            {
                bool same=false;
                try{same=pendingFingerprint!=null&&Snapshot().Fingerprint()==pendingFingerprint;}catch{}
                if(!same)
                {
                    canCreate=false;value="Thông số đã đổi trong lúc xem trước. Chọn và xem trước lại.";
                    try{host?.ClearDraft();}catch{}
                }
            }
            status=value??"";ready=canCreate;busy=false;
            (PreviewCommand as RelayCommand)?.RaiseCanExecuteChanged();
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Status)));
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(StatusHeadline)));
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(StatusDetails)));
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(HasStatusHeadline)));
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(HasStatusDetails)));
            (CreateCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
        private static double Read(string value,string field)
        {
            if(!NumericExpressionEvaluator.TryEvaluate(value,out var n))
                throw new InvalidOperationException("Biểu thức không hợp lệ: "+field);
            return n;
        }
        private static double[] Layers(string value)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Trim()=="0")return Array.Empty<double>();
            // Semicolons separate layers, decimal comma belongs to a single thickness.
            var list=value.Split(';').Select(t=>Read(t,"độ dày lớp tấm")).ToArray();
            if(list.Length>4)throw new InvalidOperationException("TEST tối đa 4 lớp mỗi mặt.");
            return list;
        }
        public DraftSettings Snapshot()
        {
            if(IsCeiling&&!DrawSheets) throw new InvalidOperationException(VxtLanguage.Pick("Bật Vẽ tấm rồi bấm Chọn và xem trước.","Enable Draw boards, then select and preview."));

            var s=new DraftSettings
            {
                Mode=IsCeiling?DraftMode.ConcealedSheets:IsWallElevation?DraftMode.WallElevation:DraftMode.WallPlan,
                DrawStuds=!IsCeiling&&DrawStuds,DrawTracks=!IsCeiling&&DrawTracks,DrawSheets=IsCeiling||DrawSheets,
                UseDynamicStudBlock=IsWallElevation&&DrawStuds&&UseDynamicStudBlock,UseDynamicTrackBlock=IsWallElevation&&DrawTracks&&UseDynamicTrackBlock,
                UseDynamicSheetBlock=IsWallElevation&&DrawSheets&&UseDynamicSheetBlock,
                DrawDimensions=DrawDimensions,DimLayer=DrawDimensions?DimLayer:(IsCeiling?HcfLayerNames.TcSheetDim:HcfLayerNames.WallDim),DimStyle=DrawDimensions?DimStyle:""
            };
            if(!IsCeiling)
            {
                s.StudWidth=Read(StudWidth,"C rộng");s.StudFlange=Read(StudFlange,"C cánh");
                s.StudLip=Read(StudLip,"C mép gập");s.StudGauge=Read(StudGauge,"C dày");
                s.TrackWidth=Read(TrackWidth,"U rộng");s.TrackFlange=Read(TrackFlange,"U cánh");s.TrackGauge=Read(TrackGauge,"U dày");
                if(DrawStuds||IsWallElevation&&DrawSheets)
                {s.StudSpacing=Read(StudSpacing,"Bước xương");s.StartOffset=Read(StartOffset,"Lệch đầu");}
                s.AutoStudDirection=studDirectionIndex==0;s.Reverse=Reverse;s.FlipProfile=FlipProfile;s.DoubleJamb=DoubleJamb;
                if(IsDoubleWall)
                {
                    s.FrameRows=2;s.FrameGap=Read(FrameGap,"Khe giữa hai hàng");
                    s.RowAlignment=RowAlignmentChoice=="Cùng tim"?DoubleWallAlignment.Aligned:RowAlignmentChoice=="So le"?DoubleWallAlignment.Staggered:DoubleWallAlignment.Custom;
                    s.Row2Same=Row2Same;
                    if(IsRow2Independent)
                    {
                        s.Row2StudWidth=Read(Row2StudWidth,"Bản C hàng 2");s.Row2StudFlange=Read(Row2StudFlange,"Cánh C hàng 2");
                        s.Row2StudLip=Read(Row2StudLip,"Mép gập C hàng 2");s.Row2StudGauge=Read(Row2StudGauge,"Dày C hàng 2");
                        s.Row2TrackWidth=Read(Row2TrackWidth,"Bản U hàng 2");s.Row2TrackFlange=Read(Row2TrackFlange,"Cánh U hàng 2");s.Row2TrackGauge=Read(Row2TrackGauge,"Dày U hàng 2");
                        if(DrawStuds||IsWallElevation&&DrawSheets)s.Row2StudSpacing=Read(Row2StudSpacing,"Bước C hàng 2");
                    }
                    if(IsRow2Custom&&(DrawStuds||IsWallElevation&&DrawSheets))s.Row2Offset=Read(Row2Offset,"Lệch đầu hàng 2");
                    if(IsWallElevation)s.ElevationViewGap=Read(ElevationViewGap,"Khoảng cách hai mặt đứng");
                }
                s.SelectWallOpenings=SelectWallOpenings;
                s.OpeningSetback=SelectWallOpenings?Read(OpeningSetback,"Lùi xương từ mép hoàn thiện"):0;
                s.StudLayer=DrawStuds?StudLayer:s.StudLayer;s.TrackLayer=DrawTracks?TrackLayer:s.TrackLayer;
                if(!IsWallElevation||DrawSheets){s.FaceA=Layers(FaceA);s.FaceB=Layers(FaceB);}
                if(DrawSheets){s.SheetLayerA=SheetLayerA;s.SheetLayerB=SheetLayerB;}
            }
            else
            {
                s.MaxXpGap=Read(MaxXpGap,"Bước XP tối đa");s.CeilingLayers=Layers(CeilingLayers);
                s.CeilingSheetLayer=CeilingSheetLayer;
            }
            if(IsSheetLayoutRequired)
            {
                s.PreferredStart=Array.IndexOf(SheetStarts,SheetStart);
                s.SheetDirection=Direction==Directions[1]?SheetDirection.Perpendicular:Direction==Directions[2]?SheetDirection.Mixed:SheetDirection.Parallel;
                s.AllowCrossSeamsWithoutContinuousBacking=IsCeiling||AllowCrossSeams;s.ReuseOffcuts=IsCeiling||ReuseOffcuts;
                s.SheetWidth=Read(SheetWidth,"Tấm rộng");s.SheetLength=Read(SheetLength,"Tấm dài");
                s.MinimumPiece=Read(MinimumPiece,"Mảnh nhỏ nhất");s.MinimumStagger=Read(MinimumStagger,"So le");
                s.Kerf=Read(Kerf,"Khe cắt");
            }
            return s;
        }
        private void Request(bool create)
        {
            try
            {
                var settings=Snapshot();
                settings.Validate(); // Reject invalid settings before entering CAD source selection.
                pendingFingerprint=settings.Fingerprint();
                SetStatus(create?"Đang kiểm tra trước khi tạo…":"Chọn nguồn trong AutoCAD; xem dòng lệnh (F2).",false);
                busy=true;(PreviewCommand as RelayCommand)?.RaiseCanExecuteChanged();
                (CreateCommand as RelayCommand)?.RaiseCanExecuteChanged();
                host?.RequestDraft(settings,create);
            }
            catch(Exception e){SetStatus(e.Message,false);}
        }
        private void Assign<T>(ref T backing,T value,string property)
        {
            if(EqualityComparer<T>.Default.Equals(backing,value))return;
            backing=value;
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(property));
            if(property==nameof(MaxXpGap))
                PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(MaxXpGapNumeric)));
            if(property==nameof(DrawSheets))
            {
                PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(CanRequestDraft)));
                (PreviewCommand as RelayCommand)?.RaiseCanExecuteChanged();
                (CreateCommand as RelayCommand)?.RaiseCanExecuteChanged();
            }
            if(property==nameof(WallMode)||property==nameof(DrawSheets))
            {
                PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(IsWallElevation)));
                PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(IsSheetLayoutRequired)));
                if(property==nameof(WallMode)){PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(StudDirections)));PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(StudDirection)));}
            }
            if(property==nameof(FrameRowChoice)||property==nameof(WallMode)||property==nameof(RowAlignmentChoice)||property==nameof(Row2Same))
                foreach(var name in new[]{nameof(IsDoubleWall),nameof(IsDoubleWallElevation),nameof(IsRow2Custom),nameof(IsRow2Independent)})
                    PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
            if(ready||busy)
            {
                // A changed parameter invalidates the pending operation too:
                // in particular Create can be waiting in CAD for confirmation.
                // Cancel its gate before it commits the formerly approved geometry.
                pendingFingerprint=null;
                try{host?.ClearDraft();}catch{}
                SetStatus("Thông số đã đổi. Chọn và xem trước lại.",false);
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }
}
