using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HNL.HDP
{
    public static class HdpBuildInfo
    {
        public const string Version="v0.1.5 TEST";
        public static readonly string BuildText=ReadBuildText();
        public static string WindowTitle {get{return "HNL Drawing Detail Pro • "+BuildText;}}
        public static string VersionLabel {get{return Version+" • Cập nhật "+BuildText;}}
        static string ReadBuildText(){
            var a=typeof(HdpBuildInfo).Assembly.GetCustomAttributes(typeof(AssemblyDescriptionAttribute),false);
            foreach(AssemblyDescriptionAttribute x in a){
                string s=x.Description??"";DateTime parsed;
                if(s.StartsWith("HDP_BUILD:",StringComparison.Ordinal)&&DateTime.TryParseExact(s.Substring(10),"dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed))
                    return parsed.ToString("dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture);
            }
            return "--/--/---- --:--";
        }
    }
    public sealed class DetailWindow : Window
    {
        internal static readonly Brush Bg=Brush("#101B2A"),Card=Brush("#1B2B40"),Field=Brush("#25364B"),Fg=Brush("#EFF5FC"),Muted=Brush("#B8CBE0"),Accent=Brush("#4ACDF4");
        internal static SolidColorBrush Brush(string s){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));}
        readonly Rect _source; readonly string[] _existing;
        readonly ObservedModel _observed;readonly HashSet<string> _excluded=new HashSet<string>(StringComparer.Ordinal);
        bool _building;
        readonly Dictionary<string,Rectangle> _tileShapes=new Dictionary<string,Rectangle>(StringComparer.Ordinal);
        readonly Dictionary<string,TextBlock> _tileLabels=new Dictionary<string,TextBlock>(StringComparer.Ordinal);
        readonly TextBox code,title,note,den,overlap,cols,rows;
        readonly ComboBox mode,paper,units;
        readonly CheckBox index,dims,slash;
        readonly Canvas diagram=new Canvas{Height=240,ClipToBounds=true,Background=Brush("#14253A")};
        readonly ListBox list=new ListBox{Background=Field,Foreground=Fg,BorderThickness=new Thickness(0),Height=150,FontSize=13};
        readonly TextBlock status=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12,Margin=new Thickness(0,5,0,0)};
        readonly Button create;
        readonly Button cancel,preview;
        readonly Border surface;
        public Plan Result {get;private set;}
        Plan _preview;

        public DetailWindow(Rect source,IEnumerable<string> existing,int knownInsUnits,ObservedModel observed=null)
        {
            _source=source;_existing=(existing??new string[0]).ToArray();_observed=observed??new ObservedModel(null,false,1);
            Title=HdpBuildInfo.WindowTitle;
            Width=940;Height=650;MinWidth=760;MinHeight=480;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Background=Bg;Foreground=Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;UseLayoutRounding=true;
            var root=new DockPanel{LastChildFill=true};
            surface=new Border{Background=Bg,Padding=new Thickness(12),Child=root};
            var footer=new DockPanel{LastChildFill=true,Margin=new Thickness(0,12,0,0)};
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            cancel=Button("Hủy",false);cancel.Width=95;cancel.IsCancel=true;cancel.Click+=(s,e)=>Close();
            preview=Button("Xem trước",false);preview.Width=126;preview.Click+=(s,e)=>Build();
            create=Button("Tạo layout",true);create.Width=132;create.IsEnabled=false;create.Click+=(s,e)=>{if(_preview!=null&&create.IsEnabled){Result=ApprovedPlan();DialogResult=true;}};
            buttons.Children.Add(cancel);buttons.Children.Add(preview);buttons.Children.Add(create);
            DockPanel.SetDock(buttons,Dock.Right);footer.Children.Add(buttons);
            footer.Children.Add(new TextBlock{Text=HdpBuildInfo.VersionLabel,ToolTip=HdpBuildInfo.VersionLabel,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center,FontSize=10,TextTrimming=TextTrimming.CharacterEllipsis});
            DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            var area=new Grid();area.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(310)});area.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});area.ColumnDefinitions.Add(new ColumnDefinition());
            root.Children.Add(area);
            var left=new StackPanel{Margin=new Thickness(10)};
            left.Children.Add(Heading("Thiết lập bản vẽ"));
            mode=Combo("Mặt bằng – chia khu","Mặt cắt – trích chi tiết 2D");mode.SelectedIndex=0;Row(left,"Chế độ",mode);
            code=Box("HDP");Row(left,"Mã layout",code);
            title=Box("Mặt bằng thi công");Row(left,"Tên bản vẽ",title);
            paper=Combo("A3 ngang","A2 ngang","A1 ngang","A0 ngang");paper.SelectedIndex=0;Row(left,"Khổ in",paper);
            units=Combo("Chọn đơn vị","mm","cm","m","inch","feet");units.SelectedIndex=knownInsUnits==4?1:knownInsUnits==5?2:knownInsUnits==6?3:knownInsUnits==1?4:knownInsUnits==2?5:0;Row(left,"Đơn vị model",units);
            den=Box("50");Row(left,"Tỷ lệ 1:",den);
            overlap=Box("0");Row(left,"Chồng lấn (mm)",overlap);
            cols=Box("0");Row(left,"Số cột (tự = 0)",cols);
            rows=Box("0");Row(left,"Số hàng (tự = 0)",rows);
            note=Box("");Row(left,"Ghi chú",note);
            index=Check("Tạo bản tổng / chỉ mục",true);left.Children.Add(index);
            dims=Check("DIM kích thước phạm vi (mm)",true);left.Children.Add(dims);
            slash=Check("DIM dấu gạch chéo (/)",true);left.Children.Add(slash);
            dims.Checked+=(s,e)=>slash.IsEnabled=true;dims.Unchecked+=(s,e)=>slash.IsEnabled=false;
            left.Children.Add(new TextBlock{Text="Chia theo khổ và tỷ lệ; mặt cắt phải có sẵn.",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12,Margin=new Thickness(0,8,0,0)});
            var sc=new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(sc,0);area.Children.Add(Wrap(sc));
            var right=new StackPanel{Margin=new Thickness(12)};
            right.Children.Add(Heading("Xem trước phạm vi"));
            right.Children.Add(new TextBlock{Text="Khung sơ đồ · không phải hình preview CAD",Foreground=Muted,FontSize=11,Margin=new Thickness(0,0,0,4)});
            right.Children.Add(diagram); right.Children.Add(new TextBlock{Text="Danh sách khu · bỏ tích nếu không tạo",Foreground=Fg,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,6)});
            right.Children.Add(list);right.Children.Add(status);
            var rightScroll=new ScrollViewer{Content=right,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var rightCard=Wrap(rightScroll);Grid.SetColumn(rightCard,2);area.Children.Add(rightCard);
            // All inputs invalidate the approved preview. Changes never silently arm create.
            foreach(var t in new[]{code,title,note,den,overlap,cols,rows})t.TextChanged+=(s,e)=>InvalidatePreview();
            foreach(var c in new[]{mode,paper,units})c.SelectionChanged+=(s,e)=>InvalidatePreview();
            foreach(var c in new[]{index,dims,slash}){c.Checked+=(s,e)=>InvalidatePreview();c.Unchecked+=(s,e)=>InvalidatePreview();}
            diagram.SizeChanged+=(s,e)=>Draw();
            Content=surface;
            InvalidatePreview();
        }
        internal static Border Wrap(object content){return new Border{CornerRadius=new CornerRadius(7),Background=Card,Child=(UIElement)content};}
        internal static TextBlock Heading(string text){return new TextBlock{Text=text,Foreground=Accent,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)};}
        internal static Button Button(string text,bool primary)
        {
            var b=new Button{Content=text,Height=36,Margin=new Thickness(6,0,0,0),Background=primary?Accent:Field,Foreground=primary?Bg:Fg,FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal,BorderThickness=new Thickness(0)};
            var template=new ControlTemplate(typeof(Button));var border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(cp);template.VisualTree=border;
            var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.4));template.Triggers.Add(disabled);
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(UIElement.OpacityProperty,0.86));template.Triggers.Add(hover);b.Template=template;return b;
        }
        internal static CheckBox Check(string label,bool selected){return new CheckBox{Content=label,IsChecked=selected,Foreground=Fg,Margin=new Thickness(0,5,0,0),VerticalContentAlignment=VerticalAlignment.Center};}
        internal static TextBox Box(string text){
            var box=new TextBox{Text=text,Background=Field,Foreground=Fg,BorderBrush=Brush("#40536A"),BorderThickness=new Thickness(1),VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,0,6,0),Height=28};
            var t=new ControlTemplate(typeof(TextBox));var b=new FrameworkElementFactory(typeof(Border));b.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));b.SetValue(Border.BackgroundProperty,Field);b.SetValue(Border.BorderBrushProperty,Brush("#40536A"));b.SetValue(Border.BorderThicknessProperty,new Thickness(1));b.SetValue(Border.PaddingProperty,new Thickness(6,0,6,0));var h=new FrameworkElementFactory(typeof(ScrollViewer),"PART_ContentHost");h.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);b.AppendChild(h);t.VisualTree=b;box.Template=t;return box;
        }
        internal static ComboBox Combo(params string[] items){
            var c=new ComboBox{Foreground=Fg,Background=Field,Height=28,VerticalContentAlignment=VerticalAlignment.Center};
            var t=new ControlTemplate(typeof(ComboBox));var grid=new FrameworkElementFactory(typeof(Grid));var toggle=new FrameworkElementFactory(typeof(ToggleButton));
            toggle.SetBinding(ToggleButton.IsCheckedProperty,new Binding("IsDropDownOpen"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent),Mode=BindingMode.TwoWay});
            toggle.SetValue(Control.BackgroundProperty,Field);toggle.SetValue(Control.ForegroundProperty,Fg);
            var tt=new ControlTemplate(typeof(ToggleButton));var tb=new FrameworkElementFactory(typeof(Border));tb.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));tb.SetValue(Border.BackgroundProperty,Field);tb.SetValue(Border.BorderBrushProperty,Brush("#40536A"));tb.SetValue(Border.BorderThicknessProperty,new Thickness(1));var arrow=new FrameworkElementFactory(typeof(TextBlock));arrow.SetValue(TextBlock.TextProperty,"▾");arrow.SetValue(TextBlock.ForegroundProperty,Fg);arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Right);arrow.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);arrow.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,8,0));tb.AppendChild(arrow);tt.VisualTree=tb;toggle.SetValue(Control.TemplateProperty,tt);grid.AppendChild(toggle);
            var present=new FrameworkElementFactory(typeof(ContentPresenter));present.SetBinding(ContentPresenter.ContentProperty,new Binding("SelectionBoxItem"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});present.SetValue(FrameworkElement.MarginProperty,new Thickness(7,0,25,0));present.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);present.SetValue(UIElement.IsHitTestVisibleProperty,false);grid.AppendChild(present);
            var pop=new FrameworkElementFactory(typeof(Popup),"PART_Popup");pop.SetValue(Popup.PlacementProperty,PlacementMode.Bottom);pop.SetBinding(Popup.IsOpenProperty,new Binding("IsDropDownOpen"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});pop.SetValue(Popup.AllowsTransparencyProperty,true);pop.SetValue(Popup.FocusableProperty,false);
            var panel=new FrameworkElementFactory(typeof(Border));panel.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));panel.SetValue(Border.BackgroundProperty,Field);panel.SetValue(Border.BorderBrushProperty,Brush("#40536A"));panel.SetValue(Border.BorderThicknessProperty,new Thickness(1));panel.SetBinding(FrameworkElement.MinWidthProperty,new Binding("ActualWidth"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});var scroll=new FrameworkElementFactory(typeof(ScrollViewer));scroll.SetValue(FrameworkElement.MaxHeightProperty,240.0);scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);var itemPresenter=new FrameworkElementFactory(typeof(ItemsPresenter));scroll.AppendChild(itemPresenter);panel.AppendChild(scroll);pop.AppendChild(panel);grid.AppendChild(pop);t.VisualTree=grid;c.Template=t;
            var style=new Style(typeof(ComboBoxItem));style.Setters.Add(new Setter(Control.ForegroundProperty,Fg));style.Setters.Add(new Setter(Control.BackgroundProperty,Field));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(7,5,7,5)));var itemTemplate=new ControlTemplate(typeof(ComboBoxItem));var ib=new FrameworkElementFactory(typeof(Border));ib.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});ib.SetValue(Border.PaddingProperty,new Thickness(7,5,7,5));var ip=new FrameworkElementFactory(typeof(ContentPresenter));ib.AppendChild(ip);itemTemplate.VisualTree=ib;var it=new Trigger{Property=ComboBoxItem.IsHighlightedProperty,Value=true};it.Setters.Add(new Setter(Control.BackgroundProperty,Brush("#355676")));itemTemplate.Triggers.Add(it);style.Setters.Add(new Setter(Control.TemplateProperty,itemTemplate));c.ItemContainerStyle=style;
            foreach(var item in items)c.Items.Add(item);return c;
        }
        internal static void Row(StackPanel host,string label,FrameworkElement input)
        {
            var g=new Grid{Margin=new Thickness(0,0,0,7)};g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(128)});g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(new TextBlock{Text=label,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center});Grid.SetColumn(input,1);g.Children.Add(input);host.Children.Add(g);
        }
        internal static double Number(TextBox b){double v;string s=b.Text.Trim();if(s.Contains(".")&&s.Contains(","))throw new ArgumentException("Không dùng dấu nhóm hàng nghìn.");if(!double.TryParse(s.Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out v))throw new ArgumentException("Giá trị số không hợp lệ.");return v;}
        internal static int Integer(TextBox b){double d=Number(b);if(d!=Math.Truncate(d)||d>int.MaxValue||d<int.MinValue)throw new ArgumentException("Yêu cầu số nguyên.");return (int)d;}
        void InvalidatePreview(){_preview=null;_excluded.Clear();create.IsEnabled=false;list.Items.Clear();diagram.Children.Clear();_tileShapes.Clear();_tileLabels.Clear();status.Foreground=Muted;status.Text="Nhấn Xem trước để kiểm tra phương án trước khi tạo.";}
        public bool Build()
        {
            InvalidatePreview();
            try{
                double[] unitsMm={0,1,10,1000,25.4,304.8};
                _preview=Planner.Build(_source,new Options{Section=mode.SelectedIndex==1,Code=code.Text.Trim(),Title=title.Text.Trim(),Note=note.Text.Trim(),Paper=3-paper.SelectedIndex,MillimetersPerUnit=unitsMm[units.SelectedIndex],Denominator=Integer(den),OverlapMm=Number(overlap),Columns=Integer(cols),Rows=Integer(rows),Index=index.IsChecked==true,Dimensions=dims.IsChecked==true,Slash=slash.IsChecked==true},_existing);
                _building=true;
                foreach(var sheet in _preview.Sheets){
                    if(sheet.Index){list.Items.Add(new TextBlock{Text=sheet.Name+" · Bản chỉ mục",Foreground=Fg,FontWeight=FontWeights.SemiBold});continue;}
                    var state=_observed.Classify(sheet.Source);
                    string label=state==ObservedStatus.VerifiedNoExtent?"Không thấy extents":state==ObservedStatus.IntersectsExtent?"Có giao extents":"Chưa kết luận";
                    var check=Check(sheet.Name+" · "+label,true);
                    check.ToolTip=sheet.ToString()+" | Extents là hình bao, không xác nhận chi tiết hình học.";
                    string id=sheet.ID;check.Checked+=(sender,args)=>Toggle(id,true);check.Unchecked+=(sender,args)=>Toggle(id,false);list.Items.Add(check);
                }
                _building=false;RefreshSelection(true);return true;
            }catch(Exception ex){_building=false;status.Foreground=Brush("#FCA5A5");status.Text=ex.Message;return false;}
        }
        void Toggle(string id,bool include){if(_building||_preview==null)return;if(include)_excluded.Remove(id);else _excluded.Add(id);RefreshSelection();}
        void RefreshSelection(bool redraw=false){if(_preview==null)return;int kept=_preview.Sheets.Count(x=>!x.Index)-_excluded.Count;status.Text=string.Format("{0} cột × {1} hàng · giữ {2}/{3} khu. {4}",_preview.Columns,_preview.Rows,kept,kept+_excluded.Count,_observed.Complete?"Extents chỉ tham khảo; không tự bỏ khu.":"Có nguồn chưa xác minh; tất cả khu mặc định giữ.");create.IsEnabled=kept>0;if(redraw)Draw();else ApplyTileSelection();}
        void Draw()
        {
            diagram.Children.Clear();_tileShapes.Clear();_tileLabels.Clear();if(_preview==null)return;
            double availW=Math.Max(50,diagram.ActualWidth-22),availH=diagram.Height-22;
            double f=Math.Min(availW/_source.Width,availH/_source.Height),ox=(Math.Max(50,diagram.ActualWidth)-_source.Width*f)/2,oy=(diagram.Height-_source.Height*f)/2;
            foreach(var s in _preview.Sheets.Where(x=>!x.Index)){
                double x=ox+(s.Source.L-_source.L)*f,y=oy+(_source.T-s.Source.T)*f,w=s.Source.Width*f,h=s.Source.Height*f;
                var r=new Rectangle{Width=w,Height=h,Stroke=Accent,StrokeThickness=1.2,Fill=Brush(s.Row%2==0?"#2D4563":"#26405C"),Opacity=_excluded.Contains(s.ID)?0.2:0.82};
                Canvas.SetLeft(r,x);Canvas.SetTop(r,y);diagram.Children.Add(r);_tileShapes.Add(s.ID,r);
                if(w>27&&h>16){var txt=new TextBlock{Text=s.ID,Foreground=Fg,FontSize=11,FontWeight=FontWeights.SemiBold};Canvas.SetLeft(txt,x+4);Canvas.SetTop(txt,y+2);diagram.Children.Add(txt);_tileLabels.Add(s.ID,txt);}
            }
            ApplyTileSelection();
        }
        void ApplyTileSelection(){foreach(var pair in _tileShapes){bool exclude=_excluded.Contains(pair.Key);pair.Value.Opacity=exclude?0.2:0.82;TextBlock label;if(_tileLabels.TryGetValue(pair.Key,out label))label.Opacity=exclude?0.35:1;}}
        public bool PreviewGeometryValid{get{if(_preview==null)return _tileShapes.Count==0&&diagram.Children.Count==0;int n=_preview.Sheets.Count(x=>!x.Index);return _tileShapes.Count==n&&_tileShapes.All(x=>x.Value.ActualWidth>0&&x.Value.ActualHeight>0&&Canvas.GetLeft(x.Value)>=-0.1&&Canvas.GetTop(x.Value)>=-0.1&&Canvas.GetLeft(x.Value)+x.Value.ActualWidth<=diagram.ActualWidth+0.5&&Canvas.GetTop(x.Value)+x.Value.ActualHeight<=diagram.ActualHeight+0.5&&Math.Abs(x.Value.Opacity-(_excluded.Contains(x.Key)?0.2:0.82))<0.001);}}
        public int PreviewTileCount{get{return _tileShapes.Count;}}
        // Native test harness calls the actual UI, never a generated mockup.
        public void TestSetMode(bool section){mode.SelectedIndex=section?1:0;den.Text=section?"20":"50";title.Text=section?"Chi tiết mặt cắt có sẵn":"Mặt bằng tổng";}
        public bool CreateArmed {get{return create.IsEnabled;}}
        public Plan ApprovedPlan(){if(!create.IsEnabled||_preview==null)throw new InvalidOperationException("Chưa có phương án được duyệt.");return SelectionPlanner.Filter(_preview,_excluded);}
        public bool SlashChecked {get{return slash.IsChecked==true;}}
        public bool BuildUsesSlash {get{return _preview!=null&&_preview.Settings.Slash;}}
        public int IncludedCount {get{return _preview==null?0:_preview.Sheets.Count(x=>!x.Index)-_excluded.Count;}}
        public void TestToggleAll(bool value){foreach(var item in list.Items.OfType<CheckBox>())item.IsChecked=value;}
        public void TestToggleFirst(bool value){var item=list.Items.OfType<CheckBox>().FirstOrDefault();if(item!=null)item.IsChecked=value;}
        public void TestSlash(bool value){slash.IsChecked=value;}
        public bool HeaderHasLogo {get{return FindImage(surface);}}
        static bool FindImage(DependencyObject node){if(node is Image)return true;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)if(FindImage(VisualTreeHelper.GetChild(node,i)))return true;return false;}
        public bool FooterVisible(){foreach(var b in new[]{cancel,preview,create}){var r=b.TransformToAncestor(surface).TransformBounds(new System.Windows.Rect(0,0,b.ActualWidth,b.ActualHeight));if(b.ActualHeight<35||r.Top<0||r.Left<0||r.Right>surface.ActualWidth+0.5||r.Bottom>surface.ActualHeight+0.5)return false;}return true;}
        public void TestInvalidScale(){den.Text="0";}
    }
}
