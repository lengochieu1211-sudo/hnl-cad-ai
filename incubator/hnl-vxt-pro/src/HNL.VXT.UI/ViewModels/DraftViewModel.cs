using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Utilities;
using HNL.VXT.UI.Hosting;
using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.UI.ViewModels
{
    public sealed class DraftViewModel : INotifyPropertyChanged
    {
        private readonly IVxtDraftHost host;
        public bool IsCeiling { get; }
        public bool Available => host!=null;
        private string status="Chưa xem trước. TEST hình học 2D.";
        private bool ready;
        private bool busy;
        public string Status=>status;
        public string[] WallModes {get;}=new[] {"Mặt bằng","Mặt đứng"};
        public string[] Directions {get;}
        private string wallMode="Mặt bằng";
        public string WallMode{get=>wallMode;set{if(!WallModes.Contains(value))return;wallMode=value;Changed(nameof(WallMode));}}
        private string direction;
        public string Direction{get=>direction;set{if(!Directions.Contains(value))return;direction=value;Changed(nameof(Direction));}}
        public string[] SheetStarts{get;}=new[]{"Tự động chọn","Từ biên đầu","Từ biên cuối"};
        private string sheetStart="Tự động chọn";
        public string SheetStart{get=>sheetStart;set{if(!SheetStarts.Contains(value))return;sheetStart=value;Changed(nameof(SheetStart));}}
        public string StudWidth{get;set;}="76";
        public string StudFlange{get;set;}="35";
        public string StudLip{get;set;}="8";
        public string StudGauge{get;set;}="0,55";
        public string TrackWidth{get;set;}="76";
        public string TrackFlange{get;set;}="35";
        public string TrackGauge{get;set;}="0,55";
        public string StudSpacing{get;set;}="1220/3";
        public string MaxXpGap{get;set;}="1220/3";
        public string StartOffset{get;set;}="0";
        public bool Reverse{get;set;}
        public bool FlipProfile{get;set;}
        public bool DrawStuds{get;set;}=true;
        public bool DrawTracks{get;set;}=true;
        private bool drawSheets;
        public bool DrawSheets{get=>drawSheets;set{drawSheets=value;Changed(nameof(DrawSheets));}}
        public bool DrawDimensions{get;set;}=true;
        public bool DoubleJamb{get;set;}=true;
        public bool AssemblyVerified{get;set;}
        public bool AllowCrossSeams{get;set;}
        public bool ReuseOffcuts{get;set;}=true;
        public string SheetWidth{get;set;}="1220";
        public string SheetLength{get;set;}="2440";
        public string MinimumPiece{get;set;}="100";
        public string MinimumStagger{get;set;}="100";
        public string Kerf{get;set;}="0";
        public string FaceA{get;set;}="12,7";
        public string FaceB{get;set;}="12,7";
        public string CeilingLayers{get;set;}="9";
        public string StudLayer{get;set;}="HNL-VACH-C";
        public string TrackLayer{get;set;}="HNL-VACH-U";
        public string OpeningLayer{get;set;}="HNL-VACH-GIA-CO";
        public string SheetLayerA{get;set;}="HNL-VACH-TAM-A";
        public string SheetLayerB{get;set;}="HNL-VACH-TAM-B";
        public string CeilingSheetLayer{get;set;}="HNL-TRAN-CHIM-TAM";
        public string DimLayer{get;set;}="HNL-TAM-DIM";
        public string DimStyle{get;set;}="";
        public ICommand PreviewCommand{get;}
        public ICommand CreateCommand{get;}
        public ICommand HideCommand{get;}
        public DraftViewModel(IVxtHostBridge bridge,bool ceiling)
        {
            host=bridge as IVxtDraftHost;IsCeiling=ceiling;
            Directions=ceiling?new[]{"Song song XP","Vuông góc XP","Tự động kết hợp"}:new[]{"Tấm đứng","Tấm ngang","Tự động kết hợp"};direction=Directions[0];
            PreviewCommand=new RelayCommand(()=>Request(false),()=>Available&&!busy);
            CreateCommand=new RelayCommand(()=>Request(true),()=>Available&&ready&&!busy);
            HideCommand=new RelayCommand(()=>{host?.ClearDraft(); SetStatus("Đã ẩn xem trước.",false);},()=>Available);
        }
        public void SetStatus(string value,bool canCreate)
        {
            status=value??"";ready=canCreate;busy=false;
            (PreviewCommand as RelayCommand)?.RaiseCanExecuteChanged();
            PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Status)));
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
            if(IsCeiling&&!DrawSheets) throw new InvalidOperationException("Bật Vẽ tấm trước khi xem trước.");
            if((IsCeiling||DrawSheets)&&!AssemblyVerified)
                throw new InvalidOperationException("Xác nhận hướng/mép nối tấm theo cấu tạo được duyệt trước khi vẽ.");
            return new DraftSettings
            {
                Mode=IsCeiling?DraftMode.ConcealedSheets:WallMode=="Mặt đứng"?DraftMode.WallElevation:DraftMode.WallPlan,
                PreferredStart=Array.IndexOf(SheetStarts,SheetStart),
                SheetDirection=Direction==Directions[1]?SheetDirection.Perpendicular:Direction==Directions[2]?SheetDirection.Mixed:SheetDirection.Parallel,
                StudWidth=Read(StudWidth,"C rộng"),StudFlange=Read(StudFlange,"C cánh"),StudLip=Read(StudLip,"C mép gập"),StudGauge=Read(StudGauge,"C dày"),
                TrackWidth=Read(TrackWidth,"U rộng"),TrackFlange=Read(TrackFlange,"U cánh"),TrackGauge=Read(TrackGauge,"U dày"),
                StudSpacing=Read(StudSpacing,"Bước xương"),MaxXpGap=Read(MaxXpGap,"Bước XP tối đa"),StartOffset=Read(StartOffset,"Lệch đầu"),
                Reverse=Reverse,FlipProfile=FlipProfile,DrawStuds=DrawStuds,DrawTracks=DrawTracks,DrawSheets=IsCeiling||DrawSheets,
                DrawDimensions=DrawDimensions,DoubleJamb=DoubleJamb,AllowCrossSeamsWithoutContinuousBacking=AllowCrossSeams,ReuseOffcuts=ReuseOffcuts,
                SheetWidth=Read(SheetWidth,"Tấm rộng"),SheetLength=Read(SheetLength,"Tấm dài"),
                MinimumPiece=Read(MinimumPiece,"Mảnh nhỏ nhất"),MinimumStagger=Read(MinimumStagger,"So le"),Kerf=Read(Kerf,"Khe cắt"),
                FaceA=Layers(FaceA),FaceB=Layers(FaceB),CeilingLayers=Layers(CeilingLayers),StudLayer=StudLayer,TrackLayer=TrackLayer,
                OpeningLayer=OpeningLayer,SheetLayerA=SheetLayerA,SheetLayerB=SheetLayerB,CeilingSheetLayer=CeilingSheetLayer,DimLayer=DimLayer,DimStyle=DimStyle
            };
        }
        private void Request(bool create)
        {
            try
            {
                var settings=Snapshot();
                SetStatus(create?"Đang kiểm tra xem trước và tạo…":"Đang đợi chọn hình học trong AutoCAD…",false);
                busy=true;(PreviewCommand as RelayCommand)?.RaiseCanExecuteChanged();
                (CreateCommand as RelayCommand)?.RaiseCanExecuteChanged();
                host?.RequestDraft(settings,create);
            }
            catch(Exception e){SetStatus(e.Message,false);}
        }
        private void Changed(string property)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(property));
        public event PropertyChangedEventHandler PropertyChanged;
    }
}
