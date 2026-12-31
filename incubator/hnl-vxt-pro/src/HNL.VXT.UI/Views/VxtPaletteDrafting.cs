using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using HNL.VXT.UI.Controls;
using HNL.VXT.UI.ViewModels;

namespace HNL.VXT.UI.Views
{
    public partial class VxtPaletteView
    {
        // Construct once with the draft VM; the common concealed cards host these rows.
        internal StackPanel CeilingSheetLayerPanel { get; private set; }

        private void InitializeDrafting()
        {
            WallDraftHost.Content=BuildDraftForm(ViewModel.WallDraft,false);
            ConcealedSheetHost.Content=BuildDraftForm(ViewModel.CeilingDraft,true);
        }

        private FrameworkElement BuildDraftForm(DraftViewModel vm,bool ceiling)
        {
            var root=new StackPanel{DataContext=vm,IsEnabled=vm.Available,HorizontalAlignment=HorizontalAlignment.Stretch,ClipToBounds=!ceiling};
            StackPanel Card(string title,bool expanded=true,string number=null,string toggleProperty=null,string toggleLabel=null)
            {
                var border=new Border{Style=(Style)Resources["SectionCard"]};
                var panel=new StackPanel{Margin=new Thickness(0,4,0,0)};
                object header=title;
                if(number!=null)
                {
                    var pair=new StackPanel{Orientation=Orientation.Horizontal};
                    pair.Children.Add(new TextBlock{Text=number,Style=(Style)Resources["SectionNumber"]});
                    pair.Children.Add(new TextBlock{Text=title,Style=(Style)Resources["SectionTitle"]});header=pair;
                }
                if(toggleProperty!=null)
                {
                    // Match concealed-ceiling header: title and independent primary
                    // toggle, with the existing Expander chevron kept on the far right.
                    var headerGrid=new Grid();
                    headerGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                    headerGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
                    FrameworkElement caption;
                    if(number!=null)
                    {
                        var pair=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,
                            Margin=new Thickness(0,0,7,0)};
                        pair.Children.Add(new TextBlock{Text=number,Style=(Style)Resources["SectionNumber"]});
                        pair.Children.Add(new TextBlock{Text=title,Style=(Style)Resources["SectionTitle"]});
                        caption=pair;
                    }
                    else caption=new TextBlock{Text=title,Style=(Style)Resources["SectionTitle"],
                        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,
                        Margin=new Thickness(0,0,7,0)};
                    var toggle=new CheckBox{Style=(Style)Resources["ToggleSwitch"],
                        HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,
                        ToolTip=toggleLabel};
                    System.Windows.Automation.AutomationProperties.SetName(toggle,toggleLabel);
                    toggle.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                        new Binding(toggleProperty){Mode=BindingMode.TwoWay});
                    Grid.SetColumn(toggle,1);headerGrid.Children.Add(caption);headerGrid.Children.Add(toggle);
                    header=headerGrid;
                }
                var expander=new Expander{Header=header,IsExpanded=expanded,Content=panel};
                border.Child=expander;root.Children.Add(border);return panel;
            }
                        Grid Row(Panel p,string label)
            {
                var g=new Grid{Margin=new Thickness(0,2,0,2)};
                g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.38,GridUnitType.Star)});
                g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.62,GridUnitType.Star)});
                var t=new TextBlock{Text=label,Style=(Style)Resources["FieldLabel"],TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,5,0)};
                g.Children.Add(t);p.Children.Add(g);return g;
            }
            void Input(Panel p,string title,string property,string tip=null)
            {
                var g=Row(p,title);var tb=new TextBox{MinWidth=0,ToolTip=tip};
                tb.SetBinding(TextBox.TextProperty,new Binding(property){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
                if(!ceiling)tb.LostKeyboardFocus+=(sender,args)=>RefreshCadDecimal(true);
                Grid.SetColumn(tb,1);g.Children.Add(tb);
            }
            void NumericInput(Panel p,string title,string property,double step,double minimum)
            {
                var g=Row(p,title);
                var box=new HnlNumericBox{MinWidth=0,Step=step,Minimum=minimum};
                box.SetBinding(HnlNumericBox.ValueProperty,new Binding(property){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
                Grid.SetColumn(box,1);g.Children.Add(box);
            }
            void Combo(Panel p,string title,string options,string selected)
            {
                var g=Row(p,title);var cb=new ComboBox{MinWidth=0,HorizontalAlignment=HorizontalAlignment.Stretch,ClipToBounds=true};
                // Bind generated string content to the palette brush instead of the
                // stock theme TextBlock (which can remain white after switching skins).
                var item=new FrameworkElementFactory(typeof(TextBlock));
                item.SetBinding(TextBlock.TextProperty,new Binding());
                item.SetResourceReference(TextBlock.ForegroundProperty,"PrimaryText");
                cb.ItemTemplate=new DataTemplate{VisualTree=item};
                cb.SetBinding(ItemsControl.ItemsSourceProperty,new Binding(options));
                cb.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,new Binding(selected){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
                Grid.SetColumn(cb,1);g.Children.Add(cb);
            }
            void Check(Panel p,string title,string property,string tip=null)
            {
                var g=Row(p,title);
                // Only wall secondary toggles: six DIP between neighbouring
                // rows and a compact centred label, without changing input rows.
                if(!ceiling)
                {
                    g.Margin=new Thickness(0,3,0,3);
                    g.MinHeight=18;
                    if(g.Children[0] is TextBlock label)label.VerticalAlignment=VerticalAlignment.Center;
                }
                // Switch rows reserve only the switch width, unlike input rows with 38/62 columns.
                // This keeps the label readable at 120% and permits wrapping on narrow docks.
                g.ColumnDefinitions[0].Width=new GridLength(1,GridUnitType.Star);
                g.ColumnDefinitions[1].Width=GridLength.Auto;
                var cb=new CheckBox{Style=(Style)Resources["SecondaryToggleSwitch"],HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,ToolTip=tip??title};
                cb.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,new Binding(property){Mode=BindingMode.TwoWay});
                Grid.SetColumn(cb,1);g.Children.Add(cb);
            }
            if(!ceiling)
            {
                var main=Card("1. Chế độ vẽ vách");
                Combo(main,"Cách vẽ",nameof(vm.WallModes),nameof(vm.WallMode));
                Combo(main,"Số hàng khung",nameof(vm.FrameRowOptions),nameof(vm.FrameRowChoice));
                var frame2=new StackPanel();
                frame2.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsDoubleWall)){Converter=new BooleanToVisibilityConverter()});
                Input(frame2,"Khe giữa hai hàng (mm)",nameof(vm.FrameGap));
                Combo(frame2,"Bố trí C hàng 2",nameof(vm.RowAlignmentOptions),nameof(vm.RowAlignmentChoice));
                var viewGap=new StackPanel();viewGap.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsDoubleWallElevation)){Converter=new BooleanToVisibilityConverter()});
                Input(viewGap,"Khoảng cách hai mặt đứng",nameof(vm.ElevationViewGap),"Tối thiểu 200 mm khi bật kích thước; 100 mm khi tắt.");frame2.Children.Add(viewGap);
                main.Children.Add(frame2);

                var c=Card("2. Xương đứng C",toggleProperty:nameof(vm.DrawStuds),toggleLabel:"Vẽ xương đứng");
                Input(c,"Bản C (mm)",nameof(vm.StudWidth));Input(c,"Cánh C",nameof(vm.StudFlange));
                Input(c,"Mép gập C",nameof(vm.StudLip));Input(c,"Dày thép C",nameof(vm.StudGauge));
                Input(c,"Bước xương",nameof(vm.StudSpacing));Input(c,"Lệch đầu",nameof(vm.StartOffset));
                Combo(c,"Hướng rải C",nameof(vm.StudDirections),nameof(vm.StudDirection));Check(c,"Đảo tiết diện C",nameof(vm.FlipProfile));
                var dynamicC=new StackPanel();dynamicC.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsWallElevation)){Converter=new BooleanToVisibilityConverter()});
                Check(dynamicC,"Dùng Block động C",nameof(vm.UseDynamicStudBlock),"Chọn Block mẫu C khi xem trước.");
                dynamicC.SetBinding(IsEnabledProperty,new Binding(nameof(vm.DrawStuds)));
                c.Children.Add(dynamicC);
                var u=Card("3. Xương nằm U",false,toggleProperty:nameof(vm.DrawTracks),toggleLabel:"Vẽ xương nằm");
                Input(u,"Bản U (mm)",nameof(vm.TrackWidth));Input(u,"Cánh U",nameof(vm.TrackFlange));Input(u,"Dày thép U",nameof(vm.TrackGauge));
                var dynamicU=new StackPanel();dynamicU.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsWallElevation)){Converter=new BooleanToVisibilityConverter()});
                Check(dynamicU,"Dùng Block động U",nameof(vm.UseDynamicTrackBlock),"Chọn Block mẫu U khi xem trước.");
                dynamicU.SetBinding(IsEnabledProperty,new Binding(nameof(vm.DrawTracks)));
                u.Children.Add(dynamicU);
                var row2=Card("3a. Hàng khung thứ hai",false);
                ((Border)root.Children[root.Children.Count-1]).SetBinding(VisibilityProperty,new Binding(nameof(vm.IsDoubleWall)){Converter=new BooleanToVisibilityConverter()});
                Check(row2,"Dùng thông số hàng 1",nameof(vm.Row2Same));
                var independent=new StackPanel();independent.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsRow2Independent)){Converter=new BooleanToVisibilityConverter()});
                Input(independent,"Bản C hàng 2",nameof(vm.Row2StudWidth));Input(independent,"Cánh C hàng 2",nameof(vm.Row2StudFlange));
                Input(independent,"Mép gập C hàng 2",nameof(vm.Row2StudLip));Input(independent,"Dày C hàng 2",nameof(vm.Row2StudGauge));
                Input(independent,"Bước C hàng 2",nameof(vm.Row2StudSpacing),"Nếu bước C khác hàng 1, chọn Lệch đầu tùy chỉnh.");Input(independent,"Bản U hàng 2",nameof(vm.Row2TrackWidth));
                Input(independent,"Cánh U hàng 2",nameof(vm.Row2TrackFlange));Input(independent,"Dày U hàng 2",nameof(vm.Row2TrackGauge));row2.Children.Add(independent);
                var custom=new StackPanel();custom.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsRow2Custom)){Converter=new BooleanToVisibilityConverter()});
                Input(custom,"Lệch đầu hàng 2",nameof(vm.Row2Offset));row2.Children.Add(custom);
                var holes=Card("4. Lỗ mở",false,toggleProperty:nameof(vm.SelectWallOpenings),toggleLabel:"Chọn lỗ mở");
                holes.SetBinding(IsEnabledProperty,new Binding(nameof(vm.SelectWallOpenings)));
                Input(holes,"Lùi xương (mm)",nameof(vm.OpeningSetback),"Từ mép hoàn thiện: cửa đi 3 cạnh, cửa sổ 4 cạnh. Nhập 0 nếu không lùi.");
                Check(holes,"Gia cố C đôi hai bên",nameof(vm.DoubleJamb),"Mặt bằng: chọn hai điểm tim tuyến. Mặt đứng: chọn Polyline kín lỗ mở. Enter kết thúc.");
            }
            var sheets=ceiling?Card("Tấm trần",false,"6.",toggleProperty:nameof(vm.DrawSheets),toggleLabel:"Vẽ tấm"):Card("5. Tấm thạch cao",true,toggleProperty:nameof(vm.DrawSheets),toggleLabel:"Vẽ tấm");
            var layout=new StackPanel();
            if(ceiling)
            {
                // Same header switch and disabled-body behaviour as Xương chính / Xương phụ.
                // Keep the separate preview/create workflow and all values unchanged when OFF.
                sheets.SetBinding(IsEnabledProperty,new Binding(nameof(vm.DrawSheets)));
                Combo(layout,"Hướng tấm",nameof(vm.Directions),nameof(vm.Direction));
                Combo(layout,"Điểm bắt đầu",nameof(vm.SheetStarts),nameof(vm.SheetStart));
                NumericInput(layout,"Bước XP max",nameof(vm.MaxXpGapNumeric),10,1);
                Input(layout,"Dày từng lớp",nameof(vm.CeilingLayers),"Dày từng lớp, cách nhau bằng dấu ; (ví dụ: 9;12). Số thập phân theo CAD.");
            }
            else
            {
                Input(sheets,"Mặt A – các lớp",nameof(vm.FaceA),"Dày từng lớp, cách nhau bằng dấu ; (ví dụ: 9;12). Số thập phân theo CAD. Nhập 0 để bỏ một mặt vách.");
                Input(sheets,"Mặt B – các lớp",nameof(vm.FaceB),"Dày từng lớp, cách nhau bằng dấu ; (ví dụ: 9;12). Số thập phân theo CAD. Nhập 0 để bỏ một mặt vách.");
                var dynamicBoard=new StackPanel();
                dynamicBoard.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsWallElevation)){Converter=new BooleanToVisibilityConverter()});
                dynamicBoard.SetBinding(IsEnabledProperty,new Binding(nameof(vm.DrawSheets)));
                Check(dynamicBoard,"Dùng Block động tấm",nameof(vm.UseDynamicSheetBlock),"Chọn Block mẫu tấm khi xem trước; tấm cắt không chữ nhật giữ Polyline.");
                sheets.Children.Add(dynamicBoard);
                Combo(layout,"Hướng tấm",nameof(vm.Directions),nameof(vm.Direction));
                // Mặt bằng chỉ vẽ mép từng lớp; cắt tấm/thống kê stock thuộc mặt đứng.
                layout.SetBinding(VisibilityProperty,new Binding(nameof(vm.IsSheetLayoutRequired)){Converter=new BooleanToVisibilityConverter()});
            }
            Input(layout,"Rộng tấm",nameof(vm.SheetWidth));Input(layout,"Dài tấm",nameof(vm.SheetLength));
            Input(layout,"Mảnh tối thiểu",nameof(vm.MinimumPiece));Input(layout,"So le tối thiểu",nameof(vm.MinimumStagger));
            Input(layout,"Khe cắt",nameof(vm.Kerf));
            if(!ceiling)
            {
                 Check(layout,"Tận dụng tấm dư",nameof(vm.ReuseOffcuts),"Tận dụng tấm cắt dư");
                Check(layout,"Nối ngang không đỡ",nameof(vm.AllowCrossSeams),"Chỉ dùng theo cấu tạo được duyệt. Mặc định kiểm tra thanh đỡ; không tự công nhận EI/chịu lực.");
            }
            sheets.Children.Add(layout);
            var confirmNote=new TextBlock{Text="Xác nhận cấu tạo khi tạo",Style=(Style)Resources["HintText"],TextWrapping=TextWrapping.Wrap,ToolTip="Chỉ tạo tấm sau khi kiểm tra hướng và mối nối theo cấu tạo được duyệt. Xem trước không thay đổi bản vẽ."};
            if(!ceiling){confirmNote.SetBinding(VisibilityProperty,new Binding(nameof(vm.DrawSheets)){Converter=new BooleanToVisibilityConverter()});sheets.Children.Add(confirmNote);}
            var dimInputs=new StackPanel();dimInputs.SetBinding(VisibilityProperty,new Binding(nameof(vm.DrawDimensions)){Converter=new BooleanToVisibilityConverter()});
            if(!ceiling)
            {
                var dim=Card("6. Kích thước",false,toggleProperty:nameof(vm.DrawDimensions),toggleLabel:"Vẽ DIM");
                Combo(dimInputs,"Kiểu DIM",nameof(vm.DimStyleOptions),nameof(vm.SelectedDimStyle));
                dim.Children.Add(dimInputs);

                var resource=Card("7. Lớp và hiển thị",false);
                Input(resource,"Layer C",nameof(vm.StudLayer));Input(resource,"Layer U",nameof(vm.TrackLayer));
                Input(resource,"Layer tấm A",nameof(vm.SheetLayerA));Input(resource,"Layer tấm B",nameof(vm.SheetLayerB));
                var dimLayerInputs=new StackPanel();
                dimLayerInputs.SetBinding(VisibilityProperty,new Binding(nameof(vm.DrawDimensions)){Converter=new BooleanToVisibilityConverter()});
                Input(dimLayerInputs,"Layer DIM",nameof(vm.DimLayer));
                resource.Children.Add(dimLayerInputs);
            }
            else
            {
                CeilingSheetLayerPanel=new StackPanel{DataContext=vm,IsEnabled=vm.Available,Margin=new Thickness(0,5,0,3)};
                CeilingSheetLayerPanel.SetBinding(IsEnabledProperty,new Binding(nameof(vm.CanRequestDraft)));
                Input(CeilingSheetLayerPanel,"Layer tấm",nameof(vm.CeilingSheetLayer));
                var boardDimPanel=new StackPanel{DataContext=vm,IsEnabled=vm.Available,Margin=new Thickness(0,7,0,0)};
                boardDimPanel.SetBinding(IsEnabledProperty,new Binding(nameof(vm.CanRequestDraft)));
                Check(boardDimPanel,"Vẽ DIM tấm",nameof(vm.DrawDimensions));
                Input(dimInputs,"Layer DIM tấm",nameof(vm.DimLayer));
                Combo(dimInputs,"DimStyle tấm",nameof(vm.DimStyleOptions),nameof(vm.SelectedDimStyle));
                boardDimPanel.Children.Add(dimInputs);
                ConcealedSheetDimHost.Content=boardDimPanel;
            }
            var actions=ceiling?sheets:Card("8. Xem trước / vật tư");
            var headline=new TextBlock{Style=(Style)Resources["FieldLabel"],TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,4)};
            headline.SetBinding(TextBlock.TextProperty,new Binding(nameof(vm.StatusHeadline)));headline.SetBinding(VisibilityProperty,new Binding(nameof(vm.HasStatusHeadline)){Converter=new BooleanToVisibilityConverter()});actions.Children.Add(headline);
            var btns=new Grid{Margin=new Thickness(0,5,0,0)};
            btns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            btns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var preview=new Button{Content="Chọn và xem trước",Style=(Style)Resources["CompactButton"],Command=vm.PreviewCommand,Margin=new Thickness(0,0,3,0)};
            var hide=new Button{Content="Ẩn",Style=(Style)Resources["CompactButton"],Command=vm.HideCommand,Margin=new Thickness(3,0,0,0)};
            Grid.SetColumn(hide,1);btns.Children.Add(preview);btns.Children.Add(hide);actions.Children.Add(btns);
            if(ceiling)actions.Children.Add(new Button{Content="Tạo tấm",Style=(Style)Resources["PrimaryButton"],Command=vm.CreateCommand,Margin=new Thickness(0,5,0,0)});
            var output=new TextBlock{Style=(Style)Resources["HintText"],TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)};
            output.SetBinding(TextBlock.TextProperty,new Binding(nameof(vm.StatusDetails)));output.SetBinding(VisibilityProperty,new Binding(nameof(vm.HasStatusDetails)){Converter=new BooleanToVisibilityConverter()});actions.Children.Add(output);
            preview.ToolTip=ceiling?"Chọn biên và tim XP thật. Xem trước bản chia tấm 2D, không thay đổi bản vẽ.":"Chọn nguồn trong AutoCAD theo dòng lệnh. Tấm sẽ được xác nhận khi Tạo; xem trước không thay đổi bản vẽ.";
            return root;
        }
    }
}
