using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace HNL.HGP
{
    public static class BuildInfo
    {
        public const string Version="v0.1.0 TEST";
        public static readonly string Stamp=Read();
        static string Read(){foreach(AssemblyDescriptionAttribute a in typeof(BuildInfo).Assembly.GetCustomAttributes(typeof(AssemblyDescriptionAttribute),false)){string s=a.Description??"";DateTime d;if(s.StartsWith("HGP_BUILD:",StringComparison.Ordinal)&&DateTime.TryParseExact(s.Substring(10),"dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))return d.ToString("dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture);}return "--/--/---- --:--";}
        public static string Title{get{return "HNL Geometry Properties Pro • "+Stamp;}}
    }
    public enum HgpAction{Close,Add,Remove,Legacy}
    public sealed class HgpWindow:Window
    {
        static readonly Brush Bg=B("#101B2A"),Card=B("#1B2B40"),Field=B("#25364B"),Fg=B("#EFF5FC"),Muted=B("#B8CBE0"),Accent=B("#4ACDF4");
        static SolidColorBrush B(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
        readonly MeasureRow[] rows;readonly TextBox scale;readonly ScrollViewer scroll;readonly CheckBox mm;readonly TextBlock area,length,volume,count,status;
        readonly Button legacy,ca,cl,cv,all;readonly List<Button> routes=new List<Button>();public string LegacyCommand{get;private set;}readonly Border surface;
        public HgpAction Action{get;private set;}public double Scale{get;private set;}public Totals Current{get;private set;}
        public HgpWindow(IEnumerable<MeasureRow> rows,double initialScale,bool payloadReady,string payloadMessage){
            this.rows=rows.ToArray();Scale=initialScale;Title=BuildInfo.Title;Width=620;Height=710;MinWidth=540;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Bg;Foreground=Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;UseLayoutRounding=true;
            var root=new DockPanel();surface=new Border{Padding=new Thickness(12),Background=Bg,Child=root};Content=surface;
            var footer=new DockPanel{LastChildFill=true,Margin=new Thickness(0,10,0,0)};var close=Button("Đóng",false);close.Width=90;close.Click+=(s,e)=>Close();DockPanel.SetDock(close,Dock.Right);footer.Children.Add(close);footer.Children.Add(new TextBlock{Text=BuildInfo.Version+" • Cập nhật "+BuildInfo.Stamp,Foreground=Muted,FontSize=10,VerticalAlignment=VerticalAlignment.Center});DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            var body=new StackPanel();scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(scroll);
            var group=Panel("Đối tượng");body.Children.Add(group.Item1);var a=Button("+ Thêm",false);var b=Button("− Bớt",false);a.Width=b.Width=110;a.Click+=(s,e)=>Exit(HgpAction.Add);b.Click+=(s,e)=>Exit(HgpAction.Remove);var selection=new StackPanel{Orientation=Orientation.Horizontal};selection.Children.Add(a);selection.Children.Add(b);group.Item2.Children.Add(selection);count=new TextBlock{Foreground=Muted,Margin=new Thickness(0,6,0,0)};group.Item2.Children.Add(count);
            var totals=Panel("Tổng bóc tách");body.Children.Add(totals.Item1);area=Value();length=Value();volume=Value();ca=Button("Chép",false);cl=Button("Chép",false);cv=Button("Chép",false);Row(totals.Item2,"S · Diện tích",area,ca);Row(totals.Item2,"L · Chiều dài / chu vi",length,cl);Row(totals.Item2,"V · Thể tích",volume,cv);
            ca.Click+=(s,e)=>Copy(Geometry.Display(Current.S));cl.Click+=(s,e)=>Copy(Geometry.Display(Current.L));cv.Click+=(s,e)=>Copy(Geometry.Display(Current.V));all=Button("Chép cả 3",false);all.Width=120;all.Click+=(s,e)=>Copy(Geometry.Display(Current.S)+"\t"+Geometry.Display(Current.L)+"\t"+Geometry.Display(Current.V));totals.Item2.Children.Add(all);
            var sg=Panel("Tỷ lệ");body.Children.Add(sg.Item1);scale=new TextBox{Text=initialScale.ToString("G17",CultureInfo.InvariantCulture),Height=32,Background=Field,Foreground=Fg,Padding=new Thickness(7,0,7,0),VerticalContentAlignment=VerticalAlignment.Center,BorderBrush=B("#40536A")};
            var scaleRow=new DockPanel();var scaleText=new TextBlock{Text="Hệ số",Width=180,VerticalAlignment=VerticalAlignment.Center,Foreground=Muted};DockPanel.SetDock(scaleText,Dock.Left);scaleRow.Children.Add(scaleText);scaleRow.Children.Add(scale);sg.Item2.Children.Add(scaleRow);
            mm=new CheckBox{Content="Xác nhận bản vẽ dùng mm",Foreground=Fg,Margin=new Thickness(0,8,0,0)};sg.Item2.Children.Add(mm);mm.Checked+=(s,e)=>Update();mm.Unchecked+=(s,e)=>Update();
            sg.Item2.Children.Add(new TextBlock{Text="L × k · S × k² · V × k³. Với bản vẽ mm, k=0.001 cho m/m²/m³.",Foreground=Muted,TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,6,0,0)});
            var full=Panel("Bảng và cấu hình");body.Children.Add(full.Item1);
            legacy=Button("TKT · Bảng và cấu hình V101",true);legacy.Width=240;legacy.ToolTip="Mở bản gốc đã xác minh trong DCL: bảng, Block Attribute, Field, Excel, cấu hình TXT.";
            legacy.Click+=(s,e)=>Choose("TKT");full.Item2.Children.Add(legacy);
            var detail=new TextBlock{Text=payloadReady?"Các lệnh đầy đủ chạy bằng hộp thoại gốc.":payloadMessage,FontSize=11,Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)};full.Item2.Children.Add(detail);
            Group(body,"Kiểm tra và quản lý Field",new[]{"CFM|Quản lý tổng hợp","CFA|Trùng lặp","CFE|Lỗi","CFL|Liên kết","CFB|Block","CFS|Lọc Field"});
            Group(body,"Tạo Field",new[]{"AF|Diện tích mm → m²","AFM|Diện tích gốc","LF|Chiều dài mm → m","LFM|Chiều dài gốc","BF|Đếm block"});
            Group(body,"Thuộc tính và hình học",new[]{"BAS|Chọn đối tượng từ ATT","BASD|Chẩn đoán ATT","OFT|Offset giữ liên kết"});
            status=new TextBlock{Foreground=Muted,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,4,0,0)};body.Children.Add(status);
            PayloadReady=payloadReady;scale.TextChanged+=(s,e)=>Update();Update();b.IsEnabled=this.rows.Any(x=>x.Included);
        }
        void Group(StackPanel body,string title,string[] items){
            var g=Panel(title);body.Children.Add(g.Item1);var row=new WrapPanel();g.Item2.Children.Add(row);
            foreach(string item in items){var pair=item.Split('|');string command=pair[0];var b=Button(command+" · "+pair[1],false);b.Padding=new Thickness(8,0,8,0);b.MinWidth=120;b.Margin=new Thickness(3,2,3,2);b.ToolTip="Lệnh gốc: "+command+(command=="CFM"?", APFIELD":command=="BAS"?", HNLATTSEL, HNLSEL":"")+" · Lối tắt an toàn: HGP_"+command;b.Click+=(s,e)=>Choose(command);routes.Add(b);row.Children.Add(b);}
        }
        void Choose(string command){if(!PayloadReady)return;LegacyCommand=command;Exit(HgpAction.Legacy);}
        public bool PayloadReady{get;private set;}public bool LegacyEnabled{get{return legacy.IsEnabled;}}
        public void TestScale(string s){scale.Text=s;}
        public void TestUnits(bool isMm){mm.IsChecked=isMm;}
        public void TestScrollEnd(){scroll.ScrollToEnd();}
        public string TestAreaLabel{get{return area.Text;}}
        void Update(){try{Scale=Geometry.ParseScale(scale.Text);Current=Geometry.Calculate(rows,Scale);string unit=mm.IsChecked==true?(Scale==0.001?"m":Scale==1?"mm":""):"";area.Text=Geometry.Display(Current.S)+(unit==""?"":" "+unit+"²");length.Text=Geometry.Display(Current.L)+(unit==""?"":" "+unit);volume.Text=Geometry.Display(Current.V)+(unit==""?"":" "+unit+"³");count.Text=Current.Count+" đối tượng · "+Current.WithoutNumbers+" không có số đo · "+Current.Skipped+" bỏ qua";status.Text=(unit==""?"Đơn vị theo hệ số k; chưa quy đổi sang đơn vị xác nhận. ":"Đơn vị kết quả: "+unit+", "+unit+"², "+unit+"³. ")+"Không loại vùng chồng lấn.";status.Foreground=Muted;ca.IsEnabled=cl.IsEnabled=cv.IsEnabled=all.IsEnabled=true;legacy.IsEnabled=PayloadReady;foreach(var b in routes)b.IsEnabled=PayloadReady;}catch(Exception e){Current=null;area.Text=length.Text=volume.Text="--";status.Text=e.Message;status.Foreground=B("#FCA5A5");ca.IsEnabled=cl.IsEnabled=cv.IsEnabled=all.IsEnabled=legacy.IsEnabled=false;foreach(var b in routes)b.IsEnabled=false;}}
        void Copy(string s){try{Clipboard.SetText(s);status.Text="Đã chép.";status.Foreground=Muted;}catch(Exception ex){status.Text="Không chép được: "+ex.Message;}}
        void Exit(HgpAction a){if(a==HgpAction.Legacy&&!LegacyEnabled)return;Action=a;DialogResult=true;}
        static TextBlock Value(){return new TextBlock{Foreground=Fg,Background=Field,FontSize=17,FontWeight=FontWeights.SemiBold,Padding=new Thickness(6,3,6,3),TextAlignment=TextAlignment.Right};}
        static void Row(StackPanel p,string name,TextBlock value,Button copy){var g=new Grid{Margin=new Thickness(0,3,0,3)};g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(180)});g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(72)});g.Children.Add(new TextBlock{Text=name,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center});Grid.SetColumn(value,1);g.Children.Add(value);Grid.SetColumn(copy,2);g.Children.Add(copy);p.Children.Add(g);}
        static Tuple<Border,StackPanel> Panel(string title){var p=new StackPanel();p.Children.Add(new TextBlock{Text=title,Foreground=Accent,FontSize=15,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});return Tuple.Create(new Border{Background=Card,CornerRadius=new CornerRadius(5),Padding=new Thickness(10),Margin=new Thickness(0,0,0,8),Child=p},p);}
        static Button Button(string t,bool primary){var b=new Button{Content=t,Height=32,Margin=new Thickness(5,0,0,0),Background=primary?Accent:Field,Foreground=primary?Bg:Fg,BorderThickness=new Thickness(0)};var temp=new ControlTemplate(typeof(Button));var bd=new FrameworkElementFactory(typeof(Border));bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));bd.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);bd.AppendChild(cp);temp.VisualTree=bd;var tr=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};tr.Setters.Add(new Setter(UIElement.OpacityProperty,0.35));temp.Triggers.Add(tr);b.Template=temp;return b;}
    }
}