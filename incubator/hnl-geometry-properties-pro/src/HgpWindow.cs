using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using MediaGeometry=System.Windows.Media.Geometry;
namespace HNL.HGP
{
    public static class BuildInfo
    {
        public const string Version="v0.1.30 TEST";
        public static readonly string Stamp=Read();
        static string Read(){foreach(AssemblyDescriptionAttribute a in typeof(BuildInfo).Assembly.GetCustomAttributes(typeof(AssemblyDescriptionAttribute),false)){string s=a.Description??"";DateTime d;if(s.StartsWith("HGP_BUILD:",StringComparison.Ordinal)&&DateTime.TryParseExact(s.Substring(10),"dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))return d.ToString("dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture);}return "--/--/---- --:--";}
        public static string Title{get{return "HNL Geometry Properties Pro • "+Stamp;}}
    }
    public sealed class HgpPreferences { public bool Millimeters,Dark=true;
#if !HGP_NATIVE_ONLY
        public bool NativeTrial;
#endif
        public ShortcutChoices Shortcuts=new ShortcutChoices();public Action<ShortcutChoices> SaveShortcuts;public int Precision=4;public char Decimal='.';public double Scale=0.001; }
    public enum HgpAction{Close,Add,Remove,Legacy,Native}
    public sealed class HgpWindow:Window
    {
        readonly SolidColorBrush Bg=B("#1B1F23"),Card=B("#252A30"),Field=B("#1E2328"),Fg=B("#F1F5F9"),Muted=B("#AEB8C4"),Accent=B("#38BDF8"),CardBorder=B("#3B424A"),InputBorder=B("#4A535D"),ActionText=B("#0B1118");
        static SolidColorBrush B(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
        readonly MeasureRow[] rows;readonly TextBox scale;readonly ScrollViewer scroll,settingsScroll;readonly CheckBox mm;
#if !HGP_NATIVE_ONLY
        readonly CheckBox nativeTrial;
#endif
        readonly Button stop,gear;readonly Grid contentGrid;readonly TextBox precision;readonly RadioButton darkMode,lightMode;readonly HgpPreferences preferences;readonly TextBlock area,length,volume,count,status,settingsStatus;
        readonly Button legacy,ca,cl,cv,all;
#if HGP_NATIVE_ONLY
        readonly Dictionary<string,CheckBox> shortcutBoxes=new Dictionary<string,CheckBox>();readonly TextBlock shortcutStatus;bool updatingShortcuts;
#endifreadonly List<Button> routes=new List<Button>();public string LegacyCommand{get;private set;}readonly Border surface;
        public HgpAction Action{get;private set;}public double Scale{get;private set;}public Totals Current{get;private set;}
        public HgpWindow(IEnumerable<MeasureRow> rows,double initialScale,bool payloadReady,string payloadMessage,HgpPreferences options=null){
            this.rows=rows.ToArray();preferences=options??new HgpPreferences();Scale=initialScale;Title=BuildInfo.Title;Width=620;Height=710;MinWidth=540;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Bg;Foreground=Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;HgpDialogTheme.Install(this);UseLayoutRounding=true;
            var outer=new Grid();outer.ColumnDefinitions.Add(new ColumnDefinition());outer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(40)});
            surface=new Border{Background=Bg,Child=outer};Content=surface;
            contentGrid=new Grid{Margin=new Thickness(9)};outer.Children.Add(contentGrid);
            var rail=new Grid{Margin=new Thickness(2,5,2,5)};
            var railBorder=new Border{Background=Card,BorderBrush=CardBorder,BorderThickness=new Thickness(1,0,0,0),Child=rail};Grid.SetColumn(railBorder,1);outer.Children.Add(railBorder);
            stop=RailButton("Tắt HGP","M10,2 L10,10 M5,5 A8,8 0 1 0 15,5",true);stop.VerticalAlignment=VerticalAlignment.Top;stop.Margin=new Thickness(0,4,0,0);stop.Click+=(s,e)=>Close();rail.Children.Add(stop);
            gear=RailButton("Cài đặt","M10 3 L14 3 L14.7 6.2 L16.2 7.1 L19.3 6.2 L21.3 9.7 L19 12 L19 13 L21.3 15.3 L19.3 18.8 L16.2 17.9 L14.7 18.8 L14 22 L10 22 L9.3 18.8 L7.8 17.9 L4.7 18.8 L2.7 15.3 L5 13 L5 12 L2.7 9.7 L4.7 6.2 L7.8 7.1 L9.3 6.2 Z M9 12.5 A3 3 0 1 0 15 12.5 A3 3 0 1 0 9 12.5",false);
            gear.VerticalAlignment=VerticalAlignment.Bottom;gear.Margin=new Thickness(0,5,0,5);gear.Click+=(s,e)=>ToggleSettings();rail.Children.Add(gear);
            var body=new StackPanel();scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};contentGrid.Children.Add(scroll);
            var settingsBody=new StackPanel();settingsScroll=new ScrollViewer{Content=settingsBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed};contentGrid.Children.Add(settingsScroll);
            var group=Panel("Đối tượng");body.Children.Add(group.Item1);var a=Button("+ Thêm",false);var b=Button("− Bớt",false);a.Width=b.Width=110;a.Click+=(s,e)=>Exit(HgpAction.Add);b.Click+=(s,e)=>Exit(HgpAction.Remove);var selection=new StackPanel{Orientation=Orientation.Horizontal};selection.Children.Add(a);selection.Children.Add(b);group.Item2.Children.Add(selection);count=new TextBlock{Foreground=Muted,Margin=new Thickness(0,6,0,0)};group.Item2.Children.Add(count);
            var totals=Panel("Tổng bóc tách");body.Children.Add(totals.Item1);area=Value();length=Value();volume=Value();ca=Button("Chép",false);cl=Button("Chép",false);cv=Button("Chép",false);Row(totals.Item2,"S · Diện tích",area,ca);Row(totals.Item2,"L · Chiều dài / chu vi",length,cl);Row(totals.Item2,"V · Thể tích",volume,cv);
            ca.Click+=(s,e)=>Copy(Number(Current.S));cl.Click+=(s,e)=>Copy(Number(Current.L));cv.Click+=(s,e)=>Copy(Number(Current.V));all=Button("Chép cả 3",false);all.Width=120;all.Click+=(s,e)=>Copy(Number(Current.S)+"\t"+Number(Current.L)+"\t"+Number(Current.V));totals.Item2.Children.Add(all);
            var sg=Panel("Đơn vị và tỷ lệ");settingsBody.Children.Add(sg.Item1);scale=new TextBox{Text=initialScale.ToString("G17",CultureInfo.InvariantCulture),Height=32,Background=Field,Foreground=Fg,Padding=new Thickness(7,0,7,0),VerticalContentAlignment=VerticalAlignment.Center,BorderBrush=InputBorder};
            var scaleRow=new DockPanel();var scaleText=new TextBlock{Text="Hệ số",Width=180,VerticalAlignment=VerticalAlignment.Center,Foreground=Muted};DockPanel.SetDock(scaleText,Dock.Left);scaleRow.Children.Add(scaleText);scaleRow.Children.Add(scale);sg.Item2.Children.Add(scaleRow);
            mm=new CheckBox{Content="Xác nhận bản vẽ dùng mm",Foreground=Fg,Margin=new Thickness(0,8,0,0),IsChecked=preferences.Millimeters};sg.Item2.Children.Add(mm);mm.Checked+=(s,e)=>Update();mm.Unchecked+=(s,e)=>Update();
            scale.ToolTip="L × k · S × k² · V × k³. Với bản vẽ mm, k=0.001 cho m/m²/m³.";mm.ToolTip=scale.ToolTip;
            var fmt=Panel("Hiển thị số");settingsBody.Children.Add(fmt.Item1);
            precision=new TextBox{Text=preferences.Precision.ToString(CultureInfo.InvariantCulture),Height=30,Foreground=Fg,Background=Field,BorderBrush=InputBorder,Padding=new Thickness(6)};
            var fmtRow=new DockPanel();var fmtLabel=new TextBlock{Text="Số chữ số thập phân (0–6)",Width=180,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(fmtLabel,Dock.Left);fmtRow.Children.Add(fmtLabel);fmtRow.Children.Add(precision);fmt.Item2.Children.Add(fmtRow);
            var appearance=Panel("Giao diện");settingsBody.Children.Add(appearance.Item1);
            darkMode=new RadioButton{Content="Tối",GroupName="HgpTheme",IsChecked=preferences.Dark,Foreground=Fg,Margin=new Thickness(0,4,0,4)};
            lightMode=new RadioButton{Content="Sáng",GroupName="HgpTheme",IsChecked=!preferences.Dark,Foreground=Fg,Margin=new Thickness(0,4,0,4)};
            appearance.Item2.Children.Add(darkMode);appearance.Item2.Children.Add(lightMode);settingsStatus=new TextBlock{Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,4,5,5)};HgpDialogTheme.CompactStatus(settingsStatus);settingsBody.Children.Add(settingsStatus);
 #if !HGP_NATIVE_ONLY
            var trialPanel=Panel("Chuyển đổi C#");settingsBody.Children.Add(trialPanel.Item1);nativeTrial=new CheckBox{Content="Thử các lệnh đang chuyển đổi sang C#",IsChecked=preferences.NativeTrial,Foreground=Fg,Margin=new Thickness(0,5,0,5)};trialPanel.Item2.Children.Add(nativeTrial);nativeTrial.ToolTip="Chế độ chuyển đổi TEST; tắt để dùng lệnh gốc. Không tự chuyển ngầm.";nativeTrial.Checked+=(s,e)=>Update();nativeTrial.Unchecked+=(s,e)=>Update();
#endif
#if HGP_NATIVE_ONLY
            var shortcuts=Panel("Lệnh tắt");settingsBody.Children.Add(shortcuts.Item1);
            var switches=new StackPanel{Orientation=Orientation.Horizontal};shortcuts.Item2.Children.Add(switches);var on=Button("Bật tất cả",false);var off=Button("Tắt tất cả",false);switches.Children.Add(on);switches.Children.Add(off);on.Click+=(s,e)=>SetShortcuts(true);off.Click+=(s,e)=>SetShortcuts(false);
            var names=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,5,0,0)};shortcuts.Item2.Children.Add(names);
            foreach(var name in NativeCommands.All){var box=new CheckBox{Content=name,IsChecked=preferences.Shortcuts.Enabled(name),Foreground=Fg,MinHeight=30,VerticalContentAlignment=VerticalAlignment.Center,ToolTip="Nếu CAD không nhận lệnh "+name+", cho phép đề nghị dùng HGP_"+name+". Không ghi đè lệnh có sẵn."};shortcutBoxes.Add(name,box);names.Children.Add(box);box.Checked+=(s,e)=>UpdateShortcut(name,true);box.Unchecked+=(s,e)=>UpdateShortcut(name,false);}
            shortcutStatus=new TextBlock{Foreground=Muted,FontSize=13,Margin=new Thickness(0,3,0,2),Text="Ưu tiên lệnh có sẵn; hỏi trước khi thay thế.",TextWrapping=TextWrapping.Wrap};shortcutStatus.ToolTip="Chỉ hoạt động sau khi CAD báo không nhận lệnh. Không đăng ký tên trần, không chỉnh PGP hoặc LISP. HGP_ luôn dùng được.";shortcuts.Item2.Children.Add(shortcutStatus);
#endif
            var returnButton=Button("Quay lại",false);returnButton.Height=30;returnButton.Width=110;returnButton.Click+=(s,e)=>ToggleSettings();settingsBody.Children.Add(returnButton);
            var full=Panel("Bảng và cấu hình");body.Children.Add(full.Item1);
            #if HGP_NATIVE_ONLY
            legacy=Button("TKT · Bảng và cấu hình",true);legacy.Width=240;legacy.ToolTip="TKT C# TEST: bảng, Block Attribute, Field, Excel, cấu hình TXT.";
#else
            legacy=Button("TKT · Bảng và cấu hình V101",true);legacy.Width=240;legacy.ToolTip="Mở bản gốc đã xác minh trong DCL: bảng, Block Attribute, Field, Excel, cấu hình TXT.";
#endif
            legacy.Click+=(s,e)=>Choose("TKT");full.Item2.Children.Add(legacy);
            #if HGP_NATIVE_ONLY
            legacy.ToolTip="C# độc lập · TEST; cần kiểm thử AutoCAD thực tế. Bảng, Block, Field, Excel, TXT.";
#else
            if(!payloadReady)legacy.ToolTip=payloadMessage;
#endif
            Group(body,"Kiểm tra và quản lý Field",new[]{"CFM|Quản lý tổng hợp","CFA|Trùng lặp","CFE|Lỗi","CFL|Liên kết","CFB|Block","CFS|Lọc Field"});
            Group(body,"Tạo Field",new[]{"AF|Diện tích mm → m²","AFM|Diện tích gốc","LF|Chiều dài mm → m","LFM|Chiều dài gốc","BF|Đếm block"});
            Group(body,"Thuộc tính và hình học",new[]{"BAS|Chọn đối tượng từ ATT","BASD|Chẩn đoán ATT","OFT|Offset giữ liên kết"});
#if HGP_NATIVE_ONLY
            Group(body,"Tên lệnh tương đương",new[]{"APFIELD|Quản lý Field","HNLATTSEL|Chọn liên kết ATT","HNLSEL|Chọn liên kết ATT"});
#endif
            status=new TextBlock{Foreground=Muted,Margin=new Thickness(0,4,0,0)};HgpDialogTheme.CompactStatus(status);totals.Item2.Children.Add(status);
            PayloadReady=payloadReady;scale.TextChanged+=(s,e)=>Update();precision.TextChanged+=(s,e)=>Update();darkMode.Checked+=(s,e)=>ApplyTheme(true);lightMode.Checked+=(s,e)=>ApplyTheme(false);ApplyTheme(preferences.Dark);Update();b.IsEnabled=this.rows.Any(x=>x.Included);
        }
#if HGP_NATIVE_ONLY
        void SetShortcuts(bool enabled){preferences.Shortcuts.SetAll(enabled);RefreshShortcuts();PersistShortcuts();}
        void RefreshShortcuts(){updatingShortcuts=true;try{foreach(var box in shortcutBoxes)box.Value.IsChecked=preferences.Shortcuts.Enabled(box.Key);}finally{updatingShortcuts=false;}}
        void UpdateShortcut(string name,bool enabled){if(updatingShortcuts)return;preferences.Shortcuts.Set(name,enabled);PersistShortcuts();}
        void PersistShortcuts(){try{preferences.SaveShortcuts?.Invoke(preferences.Shortcuts);shortcutStatus.Text="Ưu tiên lệnh có sẵn; hỏi trước khi thay thế.";}catch{preferences.Shortcuts.SetAll(false);RefreshShortcuts();shortcutStatus.Text="Không lưu được. Đã tắt lệnh tắt cho phiên này.";}}
        public void TestShortcut(string command,bool enabled){shortcutBoxes[command].IsChecked=enabled;}
        public void TestAllShortcuts(bool enabled){SetShortcuts(enabled);}
        public void TestShortcutScroll(){settingsScroll.ScrollToEnd();}
        public int TestShortcutCount{get{return shortcutBoxes.Values.Count(x=>x.IsChecked==true);}}
#endif
        void Group(StackPanel body,string title,string[] items){
            var g=Panel(title);body.Children.Add(g.Item1);var row=new WrapPanel();g.Item2.Children.Add(row);
            foreach(string item in items){var pair=item.Split('|');string command=pair[0];var b=Button(command+" · "+pair[1],false);b.Padding=new Thickness(10,2,10,2);b.MinWidth=120;b.Margin=new Thickness(3,2,3,2);b.Tag=command;b.ToolTip="Lệnh gốc: "+command+(command=="CFM"?", APFIELD":command=="BAS"?", HNLATTSEL, HNLSEL":"")+" · Lối tắt an toàn: HGP_"+command;b.Click+=(s,e)=>Choose(command);routes.Add(b);row.Children.Add(b);}
        }
        static bool CanNative(string command){return NativeCommands.All.Contains(command);}
        void Choose(string command){LegacyCommand=command;
#if HGP_NATIVE_ONLY
            if(CanNative(command))Exit(HgpAction.Native);
#else
            if(preferences.NativeTrial&&CanNative(command)){Exit(HgpAction.Native);return;}if(!PayloadReady)return;Exit(HgpAction.Legacy);
#endif
        }
        public bool PayloadReady{get;private set;}public bool LegacyEnabled{get{return legacy.IsEnabled;}}
        string Number(double value){return value.ToString("F"+preferences.Precision,CultureInfo.InvariantCulture).Replace('.',preferences.Decimal);}
        void ApplyTheme(bool dark){
            preferences.Dark=dark;Change(Bg,dark?"#1B1F23":"#F3F6F8");Change(Card,dark?"#252A30":"#FFFFFF");Change(CardBorder,dark?"#3B424A":"#D7E0E7");Change(Fg,dark?"#F1F5F9":"#172033");Change(Muted,dark?"#AEB8C4":"#64748B");Change(Field,dark?"#1E2328":"#FFFFFF");Change(InputBorder,dark?"#4A535D":"#C7D2DC");Change(Accent,dark?"#38BDF8":"#0284C7");Change(ActionText,dark?"#0B1118":"#FFFFFF");
        }
        static void Change(SolidColorBrush b,string hex){b.Color=(Color)ColorConverter.ConvertFromString(hex);}
        void ToggleSettings(){bool show=settingsScroll.Visibility!=Visibility.Visible;settingsScroll.Visibility=show?Visibility.Visible:Visibility.Collapsed;scroll.Visibility=show?Visibility.Collapsed:Visibility.Visible;}
        Button RailButton(string name,string data,bool warning){
            var b=Button("",false);b.Width=b.Height=34;b.Padding=new Thickness(0);b.HorizontalAlignment=HorizontalAlignment.Center;b.Background=warning?B("#B83B45"):Field;b.BorderBrush=warning?B("#D5646F"):InputBorder;b.BorderThickness=new Thickness(1);b.ToolTip=name+(warning?": đóng HGP, AutoCAD vẫn mở":"");AutomationProperties.SetName(b,name);
            b.Content=new Path{Data=MediaGeometry.Parse(data),Width=19,Height=19,Stretch=Stretch.Uniform,Stroke=warning?Brushes.White:Muted,StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};return b;
        }
        public bool TestSettingsOpen{get{return settingsScroll.Visibility==Visibility.Visible;}}
        public void TestToggleSettings(){gear.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
        public void TestClickTkt(){legacy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
        public void TestClickCommand(string name){routes.Single(b=>(string)b.Tag==name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
 #if !HGP_NATIVE_ONLY
        public void TestNativeTrial(bool on){nativeTrial.IsChecked=on;}
        public bool TestNativeMode{get{return preferences.NativeTrial;}}
#endif
        public void TestTheme(bool dark){if(dark)darkMode.IsChecked=true;else lightMode.IsChecked=true;}
        public void TestPrecision(int n){precision.Text=n.ToString(CultureInfo.InvariantCulture);}
        public bool TestRailVisible(){var r=stop.TransformToAncestor(surface).TransformBounds(new Rect(0,0,stop.ActualWidth,stop.ActualHeight));var g=gear.TransformToAncestor(surface).TransformBounds(new Rect(0,0,gear.ActualWidth,gear.ActualHeight));return r.Width>=33&&r.Height>=33&&g.Width>=33&&g.Height>=33&&r.Bottom<=g.Top&&g.Bottom<=surface.ActualHeight&&r.Top>=0;}
        public void TestScale(string s){scale.Text=s;}
        public void TestUnits(bool isMm){mm.IsChecked=isMm;}
        public void TestScrollEnd(){scroll.ScrollToEnd();}
        public string TestAreaLabel{get{return area.Text;}}public bool TestButtonPadding{get{return routes.All(x=>x.Padding.Left>=10&&HgpDialogTheme.ButtonPadding(x));}}public bool TestCompactNotes{get{return settingsStatus.Visibility==Visibility.Collapsed&&status.TextWrapping==TextWrapping.NoWrap&&scale.ToolTip!=null&&status.ToolTip!=null&&FontSize==13&&new[]{area,length,volume}.All(x=>x.FontSize==FontSize&&x.FontWeight==FontWeights.Normal&&x.VerticalAlignment==VerticalAlignment.Center);}}
        void Update(){try{Scale=Geometry.ParseScale(scale.Text);int n;if(!int.TryParse(precision.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)||n<0||n>6)throw new ArgumentException("Số chữ số thập phân từ 0 đến 6.");preferences.Precision=n;preferences.Millimeters=mm.IsChecked==true;
#if !HGP_NATIVE_ONLY
            preferences.NativeTrial=nativeTrial.IsChecked==true;
#endif
            Current=Geometry.Calculate(rows,Scale);string unit=mm.IsChecked==true?(Scale==0.001?"m":Scale==1?"mm":""):"";area.Text=Number(Current.S)+(unit==""?"":" "+unit+"²");length.Text=Number(Current.L)+(unit==""?"":" "+unit);volume.Text=Number(Current.V)+(unit==""?"":" "+unit+"³");count.Text=Current.Count+" đối tượng · "+Current.WithoutNumbers+" không có số đo · "+Current.Skipped+" bỏ qua";status.Text="k = "+Scale.ToString("G",CultureInfo.InvariantCulture)+" · "+(unit==""?"Chưa xác nhận đơn vị":"Không trừ chồng lấn");status.ToolTip="Đơn vị theo hệ số k. Không loại vùng chồng lấn, không tự đoán đơn vị bản vẽ.";status.Foreground=Muted;settingsStatus.Text="";settingsStatus.Visibility=Visibility.Collapsed;settingsStatus.Foreground=Muted;ca.IsEnabled=cl.IsEnabled=cv.IsEnabled=all.IsEnabled=true;
#if HGP_NATIVE_ONLY
            legacy.IsEnabled=true;foreach(var b in routes)b.IsEnabled=CanNative((string)b.Tag);
#else
            legacy.IsEnabled=PayloadReady||preferences.NativeTrial;foreach(var b in routes)b.IsEnabled=PayloadReady||(preferences.NativeTrial&&CanNative((string)b.Tag));
#endif
            }catch(Exception e){Current=null;area.Text=length.Text=volume.Text="--";status.Text=e.Message;status.Foreground=B("#E65D64");settingsStatus.Visibility=Visibility.Visible;settingsStatus.Text=e.Message;status.ToolTip=e.Message;settingsStatus.Foreground=B("#E65D64");ca.IsEnabled=cl.IsEnabled=cv.IsEnabled=all.IsEnabled=legacy.IsEnabled=false;foreach(var b in routes)b.IsEnabled=false;}}
        void Copy(string s){try{Clipboard.SetText(s);status.Text="Đã chép.";status.Foreground=Muted;}catch(Exception ex){status.Text="Không chép được: "+ex.Message;}}
        void Exit(HgpAction a){if(a==HgpAction.Legacy&&!LegacyEnabled)return;Action=a;DialogResult=true;}
        TextBlock Value(){return new TextBlock{Foreground=Fg,FontSize=13,FontWeight=FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right};}
        void Row(StackPanel p,string name,TextBlock value,Button copy){var g=new Grid{Margin=new Thickness(0,3,0,3)};g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(180)});g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(72)});g.Children.Add(new TextBlock{Text=name,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center});var valueSurface=new Border{Background=Field,CornerRadius=new CornerRadius(5),Padding=new Thickness(6,0,6,0),MinHeight=30,Child=value};Grid.SetColumn(valueSurface,1);g.Children.Add(valueSurface);Grid.SetColumn(copy,2);g.Children.Add(copy);p.Children.Add(g);}
        Tuple<Border,StackPanel> Panel(string title){var p=new StackPanel();p.Children.Add(new TextBlock{Text=title,Foreground=Accent,FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});return Tuple.Create(new Border{Background=Card,BorderBrush=CardBorder,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(8),Margin=new Thickness(0,0,0,6),Child=p},p);}
        Button Button(string t,bool primary){var b=new Button{Content=t,Height=30,Padding=new Thickness(8,2,8,2),Margin=new Thickness(3,0,0,0),Background=primary?Accent:Field,Foreground=primary?ActionText:Fg,BorderBrush=primary?Accent:InputBorder,BorderThickness=new Thickness(1)};var temp=new ControlTemplate(typeof(Button));var bd=new FrameworkElementFactory(typeof(Border));bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));bd.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});bd.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});bd.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});bd.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);bd.AppendChild(cp);temp.VisualTree=bd;var tr=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};tr.Setters.Add(new Setter(UIElement.OpacityProperty,0.35));temp.Triggers.Add(tr);b.Template=temp;return b;}
    }
}