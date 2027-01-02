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
        public const string Version="v0.1.66 TEST";
        public static readonly string Stamp=Read();
        static string Read(){foreach(AssemblyDescriptionAttribute a in typeof(BuildInfo).Assembly.GetCustomAttributes(typeof(AssemblyDescriptionAttribute),false)){string s=a.Description??"";DateTime d;if(s.StartsWith("HGP_BUILD:",StringComparison.Ordinal)&&DateTime.TryParseExact(s.Substring(10),"dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))return d.ToString("dd/MM/yyyy HH:mm",CultureInfo.InvariantCulture);}return "--/--/---- --:--";}
        public static string Title{get{return "HNL Geometry Properties Pro • "+Stamp;}}
    }
    public sealed class HgpPreferences { public bool Millimeters,Dark=true,CadDark=true;public string Skin="Cổ điển",ThemeMode="auto";public Action<string,string> SaveAppearance;
#if !HGP_NATIVE_ONLY
        public bool NativeTrial;
#endif
        public ShortcutChoices Shortcuts=new ShortcutChoices();public Action<ShortcutChoices> SaveShortcuts;public Action<bool> SaveLanguage;public int Precision=4;public char Decimal='.';public double Scale=0.001; }
    public enum HgpAction{Close,Add,Remove,Legacy,Native,Reopen}
    public sealed class HgpWindow:Window
    {
        readonly LinearGradientBrush Bg=G("#1B1F23"),Card=G("#252A30"),Field=G("#1E2328");readonly SolidColorBrush Fg=B("#F1F5F9"),Muted=B("#AEB8C4"),Accent=B("#38BDF8"),CardBorder=B("#3B424A"),InputBorder=B("#4A535D"),ActionText=B("#0B1118"),NavSoft=B("#233B4A");
        static LinearGradientBrush G(string hex){var c=(Color)ColorConverter.ConvertFromString(hex);return new LinearGradientBrush(c,c,new Point(0,0),new Point(0,1));}
        static SolidColorBrush B(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
        MeasureRow[] rows;readonly Button removeSelection;readonly TextBox scale;readonly ScrollViewer scroll,settingsScroll,groupsScroll;readonly CheckBox mm;
#if !HGP_NATIVE_ONLY
        readonly CheckBox nativeTrial;
#endif
        readonly Button stop,gear;readonly Grid contentGrid;readonly TextBox precision;readonly ComboBox skinSelector,modeSelector;readonly HgpPreferences preferences;readonly TextBlock area,length,volume,count,status,settingsStatus;
        readonly Button legacy,ca,cl,cv,all;readonly Dictionary<string,Border> groupContents=new Dictionary<string,Border>();readonly Dictionary<string,Path> groupArrows=new Dictionary<string,Path>();readonly StackPanel additionalGroups;readonly Button groupToggle,tktToggle;bool groupView;readonly Dictionary<string,Button> groupHeaders=new Dictionary<string,Button>();readonly Dictionary<bool,Button> languageButtons=new Dictionary<bool,Button>();
#if HGP_NATIVE_ONLY
        readonly Dictionary<string,CheckBox> shortcutBoxes=new Dictionary<string,CheckBox>();readonly TextBlock shortcutStatus;bool updatingShortcuts;
#endif
        readonly List<Button> routes=new List<Button>();public string LegacyCommand{get;private set;}readonly Border surface;
        public HgpAction Action{get;private set;}public double Scale{get;private set;}public Totals Current{get;private set;}
        public HgpWindow(IEnumerable<MeasureRow> rows,double initialScale,bool payloadReady,string payloadMessage,HgpPreferences options=null){
            this.rows=rows.ToArray();preferences=options??new HgpPreferences();Scale=initialScale;Title=BuildInfo.Title;Width=620;Height=710;MinWidth=540;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Bg;Foreground=Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;HgpDialogTheme.Install(this);UseLayoutRounding=true;
            var outer=new Grid();outer.ColumnDefinitions.Add(new ColumnDefinition());outer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(40)});
            surface=new Border{Background=Bg,Child=outer};Content=surface;
            contentGrid=new Grid{Margin=new Thickness(9)};outer.Children.Add(contentGrid);
            var rail=new Grid{Margin=new Thickness(2,5,2,5)};
            var railBorder=new Border{Background=Card,BorderBrush=CardBorder,BorderThickness=new Thickness(1,0,0,0),Child=rail};Grid.SetColumn(railBorder,1);outer.Children.Add(railBorder);
            stop=RailButton(HgpText.T("Tắt HGP","Close HGP"),"M10,2 L10,10 M5,5 A8,8 0 1 0 15,5",true);stop.VerticalAlignment=VerticalAlignment.Top;stop.Margin=new Thickness(0,232,0,0);stop.Click+=(s,e)=>{if(PaletteAction!=null)Exit(HgpAction.Close);else Close();};rail.Children.Add(stop);
            gear=RailButton(HgpText.T("Cài đặt","Settings"),"M10 3 L14 3 L14.7 6.2 L16.2 7.1 L19.3 6.2 L21.3 9.7 L19 12 L19 13 L21.3 15.3 L19.3 18.8 L16.2 17.9 L14.7 18.8 L14 22 L10 22 L9.3 18.8 L7.8 17.9 L4.7 18.8 L2.7 15.3 L5 13 L5 12 L2.7 9.7 L4.7 6.2 L7.8 7.1 L9.3 6.2 Z M9 12.5 A3 3 0 1 0 15 12.5 A3 3 0 1 0 9 12.5",false);
            gear.VerticalAlignment=VerticalAlignment.Bottom;gear.Margin=new Thickness(0,5,0,5);gear.Click+=(s,e)=>ToggleSettings();rail.Children.Add(gear);
            tktToggle=NavButton(HgpText.T("Khối lượng","Quantities"),HgpText.T("Tổng diện tích, chu vi, thể tích (TKT)","Area, perimeter, volume (TKT)"));tktToggle.VerticalAlignment=VerticalAlignment.Top;tktToggle.Margin=new Thickness(0,4,0,0);tktToggle.Click+=(sender,e)=>Navigate(false);rail.Children.Add(tktToggle);
            groupToggle=NavButton(HgpText.T("Mở rộng","Extensions"),HgpText.T("Mở nhóm lệnh","Open command groups"));groupToggle.VerticalAlignment=VerticalAlignment.Top;groupToggle.Margin=new Thickness(0,118,0,0);groupToggle.Click+=(sender,e)=>Navigate(true);rail.Children.Add(groupToggle);
            var body=new StackPanel();scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};contentGrid.Children.Add(scroll);
            var settingsBody=new StackPanel();settingsScroll=new ScrollViewer{Content=settingsBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed};contentGrid.Children.Add(settingsScroll);
            var group=Panel(HgpText.T("Đối tượng","Objects"));body.Children.Add(group.Item1);var a=Button(HgpText.T("+ Thêm","+ Add"),false);var b=removeSelection=Button(HgpText.T("− Bớt","− Remove"),false);a.Width=b.Width=110;b.Margin=new Thickness(6,0,0,0);a.Margin=new Thickness(0);a.Click+=(s,e)=>Exit(HgpAction.Add);b.Click+=(s,e)=>Exit(HgpAction.Remove);var selection=new StackPanel{Orientation=Orientation.Horizontal};selection.Children.Add(a);selection.Children.Add(b);group.Item2.Children.Add(selection);count=new TextBlock{Foreground=Muted,Margin=new Thickness(0,6,0,0)};group.Item2.Children.Add(count);
            var totals=Panel(HgpText.T("Tổng bóc tách","Quantity totals"));body.Children.Add(totals.Item1);area=Value();length=Value();volume=Value();ca=Button(HgpText.T("Chép","Copy"),false);cl=Button(HgpText.T("Chép","Copy"),false);cv=Button(HgpText.T("Chép","Copy"),false);Row(totals.Item2,HgpText.T("S · Diện tích","S · Area"),area,ca);Row(totals.Item2,HgpText.T("L · Chiều dài / chu vi","L · Length / perimeter"),length,cl);Row(totals.Item2,HgpText.T("V · Thể tích","V · Volume"),volume,cv);
            ca.Click+=(s,e)=>Copy(Number(Current.S));cl.Click+=(s,e)=>Copy(Number(Current.L));cv.Click+=(s,e)=>Copy(Number(Current.V));all=Button(HgpText.T("Chép cả 3","Copy all 3"),false);all.Width=120;all.Click+=(s,e)=>Copy(Number(Current.S)+"\t"+Number(Current.L)+"\t"+Number(Current.V));totals.Item2.Children.Add(all);
            var sg=Panel(HgpText.T("Đơn vị và tỷ lệ","Units and scale"));settingsBody.Children.Add(sg.Item1);scale=new TextBox{Text=initialScale.ToString("G17",CultureInfo.InvariantCulture),Height=30,Background=Field,Foreground=Fg,Padding=new Thickness(7,0,7,0),VerticalContentAlignment=VerticalAlignment.Center,BorderBrush=InputBorder};
            var scaleRow=new DockPanel{Margin=new Thickness(0,0,0,6)};var scaleText=new TextBlock{Text=HgpText.T("Hệ số","Scale factor"),Width=180,VerticalAlignment=VerticalAlignment.Center,Foreground=Muted};DockPanel.SetDock(scaleText,Dock.Left);scaleRow.Children.Add(scaleText);scaleRow.Children.Add(scale);sg.Item2.Children.Add(scaleRow);
            mm=new CheckBox{Content=HgpText.T("Xác nhận bản vẽ dùng mm","Confirm drawing units are mm"),Foreground=Fg,Margin=new Thickness(0,8,0,0),IsChecked=preferences.Millimeters};sg.Item2.Children.Add(mm);mm.Checked+=(s,e)=>Update();mm.Unchecked+=(s,e)=>Update();
            scale.ToolTip=HgpText.T("L × k · S × k² · V × k³. Với bản vẽ mm, k=0.001 cho m/m²/m³.","L × k · S × k² · V × k³. For mm drawings, k=0.001 gives m/m²/m³.");mm.ToolTip=scale.ToolTip;
            var fmt=Panel(HgpText.T("Hiển thị số","Number format"));settingsBody.Children.Add(fmt.Item1);
            precision=new TextBox{Text=preferences.Precision.ToString(CultureInfo.InvariantCulture),Height=30,Foreground=Fg,Background=Field,BorderBrush=InputBorder,Padding=new Thickness(6)};
            var fmtRow=new DockPanel{Margin=new Thickness(0,0,0,6)};var fmtLabel=new TextBlock{Text=HgpText.T("Số chữ số thập phân (0–6)","Decimal places (0–6)"),Width=180,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(fmtLabel,Dock.Left);fmtRow.Children.Add(fmtLabel);fmtRow.Children.Add(precision);fmt.Item2.Children.Add(fmtRow);
            var langPanel=Panel(HgpText.T("Ngôn ngữ","Language"));settingsBody.Children.Add(langPanel.Item1);
            var language=new StackPanel{Orientation=Orientation.Horizontal};langPanel.Item2.Children.Add(language);
            foreach(bool english in new[]{false,true}){bool choice=english;var lang=Button(english?"English":"Tiếng Việt",HgpText.English==english);lang.MinWidth=110;lang.Click+=(sender,args)=>{if(HgpText.English==choice)return;try{preferences.SaveLanguage?.Invoke(choice);HgpText.Set(choice);Exit(HgpAction.Reopen);}catch{System.Windows.MessageBox.Show(HgpText.T("Không lưu được ngôn ngữ.","Unable to save language."),"HGP");}};language.Children.Add(lang);languageButtons[choice]=lang;}
            var appearance=Panel(HgpText.T("Giao diện","Appearance"));settingsBody.Children.Add(appearance.Item1);
            var selectorTheme=new HgpDialogTheme(preferences.Dark);
            skinSelector=selectorTheme.Combo(HgpSkins.Names.Select(k=>k=="Cổ điển"?HgpText.T("Cổ điển","Classic"):k).ToArray());
            modeSelector=selectorTheme.Combo(HgpText.T("Theo AutoCAD","Follow AutoCAD"),HgpText.T("Tối","Dark"),HgpText.T("Sáng","Light"));
            skinSelector.SelectedIndex=Math.Max(0,Array.IndexOf(HgpSkins.Names,preferences.Skin));modeSelector.SelectedIndex=preferences.ThemeMode=="dark"?1:preferences.ThemeMode=="light"?2:0;
            appearance.Item2.Children.Add(AppearanceRow(HgpText.T("Kiểu giao diện","Appearance style"),skinSelector));appearance.Item2.Children.Add(AppearanceRow(HgpText.T("Chế độ màu","Color mode"),modeSelector));
            settingsStatus=new TextBlock{Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,4,5,5)};HgpDialogTheme.CompactStatus(settingsStatus);settingsBody.Children.Add(settingsStatus);
 #if !HGP_NATIVE_ONLY
            var trialPanel=Panel(HgpText.T("Chuyển đổi C#","C# migration"));settingsBody.Children.Add(trialPanel.Item1);nativeTrial=new CheckBox{Content=HgpText.T("Thử các lệnh đang chuyển đổi sang C#","Try commands being migrated to C#"),IsChecked=preferences.NativeTrial,Foreground=Fg,Margin=new Thickness(0,5,0,5)};trialPanel.Item2.Children.Add(nativeTrial);nativeTrial.ToolTip=HgpText.T("Chế độ chuyển đổi TEST; tắt để dùng lệnh gốc. Không tự chuyển ngầm.","Migration TEST mode; turn off to use original commands. No silent switching.");nativeTrial.Checked+=(s,e)=>Update();nativeTrial.Unchecked+=(s,e)=>Update();
#endif
#if HGP_NATIVE_ONLY
            var shortcuts=Panel(HgpText.T("Lệnh tắt","Shortcuts"));settingsBody.Children.Add(shortcuts.Item1);
            var switches=new StackPanel{Orientation=Orientation.Horizontal};shortcuts.Item2.Children.Add(switches);var on=Button(HgpText.T("Bật tất cả","Enable all"),false);var off=Button(HgpText.T("Tắt tất cả","Disable all"),false);switches.Children.Add(on);switches.Children.Add(off);on.Click+=(s,e)=>SetShortcuts(true);off.Click+=(s,e)=>SetShortcuts(false);
            var names=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,5,0,0)};shortcuts.Item2.Children.Add(names);
            foreach(var name in NativeCommands.All){var box=new CheckBox{Content=name,IsChecked=preferences.Shortcuts.Enabled(name),Foreground=Fg,MinHeight=30,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=HgpText.T("Nếu CAD không nhận lệnh ","If CAD does not recognize ")+name+HgpText.T(", cho phép đề nghị dùng HGP_",", offer to run HGP_")+name+HgpText.T(". Không ghi đè lệnh có sẵn.",". Existing commands are never replaced.")};shortcutBoxes.Add(name,box);names.Children.Add(box);box.Checked+=(s,e)=>UpdateShortcut(name,true);box.Unchecked+=(s,e)=>UpdateShortcut(name,false);}
            shortcutStatus=new TextBlock{Foreground=Muted,FontSize=13,Margin=new Thickness(0,3,0,2),Text=HgpText.T("Giữ lệnh có sẵn; chỉ hỏi chạy HGP khi CAD không nhận lệnh.","Keep existing commands; offer HGP only when CAD does not recognize a command."),TextWrapping=TextWrapping.Wrap};shortcutStatus.ToolTip=HgpText.T("Chỉ hoạt động sau khi CAD báo không nhận lệnh. Không đăng ký tên trần, không chỉnh PGP hoặc LISP. HGP_ luôn dùng được.","Only offered if CAD reports an unknown command. No bare registration or PGP/LISP edits. HGP_ remains available.");shortcuts.Item2.Children.Add(shortcutStatus);
#endif
            var returnButton=Button(HgpText.T("Quay lại","Back"),false);returnButton.Height=30;returnButton.Width=110;returnButton.Click+=(s,e)=>ToggleSettings();settingsBody.Children.Add(returnButton);
            var full=Panel(HgpText.T("Bảng và cấu hình","Tables and settings"));body.Children.Add(full.Item1);
            #if HGP_NATIVE_ONLY
            legacy=Button(HgpText.T("TKT · Bảng và cấu hình","TKT · Tables and settings"),true);legacy.Width=240;legacy.ToolTip=HgpText.T("TKT C# TEST: bảng, Block Attribute, Field, Excel, cấu hình TXT.","TKT C# TEST: tables, block attributes, fields, Excel and TXT settings.");
#else
            legacy=Button(HgpText.T("TKT · Bảng và cấu hình V101","TKT · Tables and settings V101"),true);legacy.Width=240;legacy.ToolTip=HgpText.T("Mở bản gốc đã xác minh trong DCL: bảng, Block Attribute, Field, Excel, cấu hình TXT.","Open the verified original DCL: tables, block attributes, fields, Excel and TXT settings.");
#endif
            legacy.Click+=(s,e)=>Choose("TKT");full.Item2.Children.Add(legacy);
            #if HGP_NATIVE_ONLY
            legacy.ToolTip=HgpText.T("C# độc lập · TEST; cần kiểm thử AutoCAD thực tế. Bảng, Block, Field, Excel, TXT.","Native C# TEST; requires live AutoCAD testing. Tables, blocks, fields, Excel and TXT.");
#else
            if(!payloadReady)legacy.ToolTip=payloadMessage;
#endif
            additionalGroups=new StackPanel();groupsScroll=new ScrollViewer{Content=additionalGroups,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed};contentGrid.Children.Add(groupsScroll);
            Group(additionalGroups,"audit",HgpText.T("Kiểm tra và quản lý Field","Field audit and management"),new[]{HgpText.T("CFM|Quản lý tổng hợp","CFM|Field manager"),HgpText.T("CFA|Trùng lặp","CFA|Duplicates"),HgpText.T("CFE|Lỗi","CFE|Errors"),HgpText.T("CFL|Liên kết","CFL|Links"),"CFB|Block",HgpText.T("CFS|Lọc Field","CFS|Filter fields"),HgpText.T("FIELDOBJECTS|Khoanh vùng đối tượng","FIELDOBJECTS|Outline linked objects")});
            Group(additionalGroups,"create",HgpText.T("Tạo Field","Create fields"),new[]{HgpText.T("AF|Diện tích mm → m²","AF|Area mm → m²"),HgpText.T("AFM|Diện tích gốc","AFM|Raw area"),HgpText.T("LF|Chiều dài mm → m","LF|Length mm → m"),HgpText.T("LFM|Chiều dài gốc","LFM|Raw length"),HgpText.T("BF|Đếm block","BF|Block count")});
            Group(additionalGroups,"geometry",HgpText.T("Thuộc tính và hình học","Attributes and geometry"),new[]{HgpText.T("BAS|Chọn từ ATT/Text","BAS|Select from ATT/Text"),HgpText.T("BASC|Chọn liên kết ô bảng","BASC|Select cell links"),HgpText.T("BASD|Chẩn đoán ATT","BASD|ATT diagnostics"),HgpText.T("OFT|Offset giữ liên kết","OFT|Offset and retain links")});
#if HGP_NATIVE_ONLY
            Group(additionalGroups,"aliases",HgpText.T("Tên lệnh tương đương","Equivalent commands"),new[]{HgpText.T("APFIELD|Quản lý Field","APFIELD|Field manager"),HgpText.T("HNLATTSEL|Chọn liên kết ATT","HNLATTSEL|Select ATT links"),HgpText.T("HNLSEL|Chọn liên kết ATT","HNLSEL|Select ATT links")});
#endif
            status=new TextBlock{Foreground=Muted,Margin=new Thickness(0,4,0,0)};HgpDialogTheme.CompactStatus(status);totals.Item2.Children.Add(status);
            Navigate(false);PayloadReady=payloadReady;scale.TextChanged+=(s,e)=>Update();precision.TextChanged+=(s,e)=>Update();skinSelector.SelectionChanged+=(s,e)=>{if(skinSelector.SelectedIndex<0)return;preferences.Skin=HgpSkins.Names[skinSelector.SelectedIndex];ApplyTheme(preferences.Dark);PersistAppearance();};modeSelector.SelectionChanged+=(s,e)=>{if(modeSelector.SelectedIndex<0)return;preferences.ThemeMode=modeSelector.SelectedIndex==1?"dark":modeSelector.SelectedIndex==2?"light":"auto";ApplyTheme(preferences.ThemeMode=="auto"?preferences.CadDark:preferences.ThemeMode=="dark");PersistAppearance();};ApplyTheme(preferences.ThemeMode=="auto"?preferences.CadDark:preferences.ThemeMode=="dark");Update();b.IsEnabled=this.rows.Length>0;
        }
#if HGP_NATIVE_ONLY
        void SetShortcuts(bool enabled){preferences.Shortcuts.SetAll(enabled);RefreshShortcuts();PersistShortcuts();}
        void RefreshShortcuts(){updatingShortcuts=true;try{foreach(var box in shortcutBoxes)box.Value.IsChecked=preferences.Shortcuts.Enabled(box.Key);}finally{updatingShortcuts=false;}}
        void UpdateShortcut(string name,bool enabled){if(updatingShortcuts)return;preferences.Shortcuts.Set(name,enabled);PersistShortcuts();}
        void PersistShortcuts(){try{preferences.SaveShortcuts?.Invoke(preferences.Shortcuts);shortcutStatus.Text=HgpText.T("Giữ lệnh có sẵn; chỉ hỏi chạy HGP khi CAD không nhận lệnh.","Keep existing commands; offer HGP only when CAD does not recognize a command.");}catch{preferences.Shortcuts.SetAll(false);RefreshShortcuts();shortcutStatus.Text=HgpText.T("Không lưu được. Đã tắt lệnh tắt cho phiên này.","Could not save. Shortcuts disabled for this session.");}}
        public void TestShortcut(string command,bool enabled){shortcutBoxes[command].IsChecked=enabled;}
        public void TestAllShortcuts(bool enabled){SetShortcuts(enabled);}
        public void TestShortcutScroll(){settingsScroll.ScrollToEnd();}
        public int TestShortcutCount{get{return shortcutBoxes.Values.Count(x=>x.IsChecked==true);}}
#endif
        void Navigate(bool groups){
            groupView=groups;settingsScroll.Visibility=Visibility.Collapsed;scroll.Visibility=groups?Visibility.Collapsed:Visibility.Visible;groupsScroll.Visibility=groups?Visibility.Visible:Visibility.Collapsed;
            SetNav(tktToggle,!groups);SetNav(groupToggle,groups);SetNav(gear,false);
        }
        void SetNav(Button button,bool selected){
            if(button.Content is TextBlock){button.Background=selected?NavSoft:Brushes.Transparent;button.BorderBrush=selected?Accent:Brushes.Transparent;button.BorderThickness=selected?new Thickness(2,1,1,1):new Thickness(1);((TextBlock)button.Content).Foreground=selected?Accent:Muted;}
            else{button.BorderBrush=selected?Accent:InputBorder;button.BorderThickness=selected?new Thickness(2):new Thickness(1);var icon=button.Content as Path;if(icon!=null)icon.Stroke=selected?Accent:Muted;}
        }
        void SetGroup(string key,bool expanded){
            groupContents[key].Visibility=expanded?Visibility.Visible:Visibility.Collapsed;var arrow=groupArrows[key];arrow.Stroke=expanded?Accent:Muted;arrow.Data=MediaGeometry.Parse(expanded?"M 0 0 L 5 5 L 10 0":"M 0 0 L 5 5 L 0 10");arrow.Width=expanded?10:6;arrow.Height=expanded?6:10;
        }
        void Group(StackPanel body,string key,string title,string[] items){
            var section=new StackPanel();var card=new Border{Background=Card,BorderBrush=CardBorder,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(10),Margin=new Thickness(0,0,0,7),Child=section};body.Children.Add(card);
            var heading=Button("",false);heading.Height=24;heading.HorizontalAlignment=HorizontalAlignment.Stretch;heading.Margin=new Thickness(0);heading.Padding=new Thickness(0);heading.Background=Brushes.Transparent;heading.BorderBrush=Brushes.Transparent;heading.BorderThickness=new Thickness(0);heading.HorizontalContentAlignment=HorizontalAlignment.Stretch;heading.ToolTip=HgpText.T("Mở hoặc thu gọn nhóm lệnh","Expand or collapse command group");AutomationProperties.SetName(heading,title);
            var head=new Grid();head.ColumnDefinitions.Add(new ColumnDefinition());head.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(24)});head.Children.Add(new TextBlock{Text=title,Foreground=Fg,FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});var arrow=new Path{Data=MediaGeometry.Parse("M 0 0 L 5 5 L 0 10"),Width=6,Height=10,Stretch=Stretch.Fill,Stroke=Muted,StrokeThickness=1.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};Grid.SetColumn(arrow,1);head.Children.Add(arrow);heading.Content=head;section.Children.Add(heading);groupHeaders[key]=heading;groupArrows[key]=arrow;
            var row=new WrapPanel();var holder=new Border{Child=row,Margin=new Thickness(0,11,0,0),Visibility=Visibility.Collapsed};section.Children.Add(holder);groupContents[key]=holder;
            heading.Click+=(sender,e)=>SetGroup(key,!TestGroupExpanded(key));
            foreach(string item in items){var pair=item.Split('|');string command=pair[0];var b=Button(command+" · "+pair[1],false);b.Padding=new Thickness(10,2,10,2);b.MinWidth=120;b.Margin=new Thickness(3,3,3,3);b.Tag=command;b.ToolTip=HgpText.T("Lệnh gốc: ","Original command: ")+command+(command=="CFM"?", APFIELD":command=="BAS"?", HNLATTSEL, HNLSEL":"")+HgpText.T(" · Lối tắt an toàn: HGP_"," · Safe shortcut: HGP_")+command;b.Click+=(sender,e)=>Choose(command);routes.Add(b);row.Children.Add(b);}
        }
        public bool TestGroupsCollapsed{get{return groupsScroll.Visibility==Visibility.Collapsed&&scroll.Visibility==Visibility.Visible;}}
        public bool TestGroupsPanelOpen{get{return groupsScroll.Visibility==Visibility.Visible&&scroll.Visibility==Visibility.Collapsed;}}
        public bool TestHeadersVisible{get{return TestGroupsPanelOpen&&groupHeaders.Values.All(x=>x.IsVisible&&x.ActualHeight>=24&&x.ActualWidth>=400);}}
        public void TestToggleGroups(){groupToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}public void TestReturnTkt(){tktToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
        public void TestToggleGroup(string key){groupHeaders[key].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
        public bool TestGroupExpanded(string key){return groupContents[key].Visibility==Visibility.Visible;}
        public bool TestGroupRendered(string key){var row=groupContents[key].Child as WrapPanel;return TestGroupExpanded(key)&&groupContents[key].IsVisible&&groupContents[key].ActualHeight>=30&&row!=null&&row.Children.OfType<Button>().All(x=>x.IsVisible&&x.ActualHeight>=30);}
        public void TestOpenGroupFor(string command){var key=command=="CFM"||command=="CFA"||command=="CFE"||command=="CFL"||command=="CFB"||command=="CFS"||command=="FIELDOBJECTS"?"audit":command=="AF"||command=="AFM"||command=="LF"||command=="LFM"||command=="BF"?"create":command=="BAS"||command=="BASC"||command=="BASD"||command=="OFT"?"geometry":"aliases";if(!TestGroupsPanelOpen)TestToggleGroups();if(!TestGroupExpanded(key))TestToggleGroup(key);}
        public bool TestHcfControls{get{return new[]{tktToggle,groupToggle}.All(x=>x.Content is TextBlock&&((TextBlock)x.Content).LayoutTransform is RotateTransform&&((RotateTransform)((TextBlock)x.Content).LayoutTransform).Angle==-90&&((TextBlock)x.Content).FontSize==10.5&&((TextBlock)x.Content).FontWeight==FontWeights.SemiBold)&&groupArrows.All(x=>x.Value.StrokeThickness==1.5&&x.Value.Width==(TestGroupExpanded(x.Key)?10:6)&&x.Value.Height==(TestGroupExpanded(x.Key)?6:10));}}
        public bool TestGroupRailVisible(){var r=groupToggle.TransformToAncestor(surface).TransformBounds(new Rect(0,0,groupToggle.ActualWidth,groupToggle.ActualHeight));var t=tktToggle.TransformToAncestor(surface).TransformBounds(new Rect(0,0,tktToggle.ActualWidth,tktToggle.ActualHeight));var g=gear.TransformToAncestor(surface).TransformBounds(new Rect(0,0,gear.ActualWidth,gear.ActualHeight));var st=stop.TransformToAncestor(surface).TransformBounds(new Rect(0,0,stop.ActualWidth,stop.ActualHeight));return r.Left>surface.ActualWidth-41&&r.Right<=surface.ActualWidth&&t.Top>=0&&r.Top>=t.Bottom+4&&st.Top>=r.Bottom+4&&st.Bottom<=g.Top&&r.Width>=33&&r.Height>=99&&t.Width>=33&&t.Height>=99&&Math.Abs((r.Left+r.Right)/2-(st.Left+st.Right)/2)<1&&Math.Abs((r.Left+r.Right)/2-(g.Left+g.Right)/2)<1&&Math.Abs(r.Left-t.Left)<1;}
        static bool CanNative(string command){return NativeCommands.All.Contains(command);}
        void Choose(string command){LegacyCommand=command;if(command=="FIELDOBJECTS"||command=="BASC"){Exit(HgpAction.Native);return;}
#if HGP_NATIVE_ONLY
            if(CanNative(command))Exit(HgpAction.Native);
#else
            if(preferences.NativeTrial&&CanNative(command)){Exit(HgpAction.Native);return;}if(!PayloadReady)return;Exit(HgpAction.Legacy);
#endif
        }
        public bool PayloadReady{get;private set;}public bool LegacyEnabled{get{return legacy.IsEnabled;}}
        string Number(double value){return value.ToString("F"+preferences.Precision,CultureInfo.InvariantCulture).Replace('.',preferences.Decimal);}
        void ApplyTheme(bool dark){
            preferences.Dark=dark;HgpSkins.Current=preferences.Skin;var colors=HgpSkins.Resolve(preferences.Skin,dark);Change(Bg,colors[0],colors[1]);Change(Card,colors[2],colors[3]);Change(CardBorder,colors[6]);Change(Fg,dark?"#F1F5F9":"#172033");Change(Muted,dark?"#AEB8C4":"#64748B");Change(Field,colors[4],colors[5]);Change(InputBorder,colors[7]);Change(Accent,dark?"#38BDF8":"#0284C7");Change(ActionText,dark?"#0B1118":"#FFFFFF");Change(NavSoft,dark?"#233B4A":"#DCEFF8");
            foreach(var selector in new[]{skinSelector,modeSelector}){var style=new HgpDialogTheme(dark).Combo();selector.Template=style.Template;selector.ItemContainerStyle=style.ItemContainerStyle;selector.Background=style.Background;selector.Foreground=style.Foreground;}
        }
        void PersistAppearance(){try{preferences.SaveAppearance?.Invoke(preferences.Skin,preferences.ThemeMode);}catch{settingsStatus.Text=HgpText.T("Không lưu được giao diện.","Unable to save appearance.");settingsStatus.Visibility=Visibility.Visible;}}
        UIElement AppearanceRow(string label,ComboBox c){var row=new DockPanel{Margin=new Thickness(0,3,0,3)};var text=new TextBlock{Text=label,Width=180,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(text,Dock.Left);row.Children.Add(text);row.Children.Add(c);return row;}
        public void RefreshCadTheme(bool dark){preferences.CadDark=dark;if(preferences.ThemeMode=="auto"&&preferences.Dark!=dark)ApplyTheme(dark);}
        public void TestFollowCad(){modeSelector.SelectedIndex=0;}public void TestThemeSettingsView(){skinSelector.BringIntoView();}
        public void TestSkin(string name){skinSelector.SelectedIndex=Array.IndexOf(HgpSkins.Names,name);}public string TestSkinName{get{return preferences.Skin;}}public Color TestSkinTop{get{return Bg.GradientStops[0].Color;}}
        static void Change(LinearGradientBrush b,string top,string bottom){b.GradientStops[0].Color=(Color)ColorConverter.ConvertFromString(top);b.GradientStops[1].Color=(Color)ColorConverter.ConvertFromString(bottom);}
        static void Change(SolidColorBrush b,string hex){b.Color=(Color)ColorConverter.ConvertFromString(hex);}
        void ToggleSettings(){if(TestSettingsOpen){Navigate(groupView);return;}settingsScroll.Visibility=Visibility.Visible;scroll.Visibility=Visibility.Collapsed;groupsScroll.Visibility=Visibility.Collapsed;SetNav(tktToggle,false);SetNav(groupToggle,false);SetNav(gear,true);}
        Button NavButton(string label,string hint){
            var b=Button("",false);b.Width=34;b.Height=108;b.Padding=new Thickness(2,4,2,4);b.Margin=new Thickness(0);b.HorizontalAlignment=HorizontalAlignment.Center;b.ToolTip=hint;AutomationProperties.SetName(b,label);b.Cursor=System.Windows.Input.Cursors.Hand;
            b.Content=new TextBlock{Text=label,Foreground=Muted,FontSize=10.5,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,LayoutTransform=new RotateTransform(-90)};return b;
        }
        Button RailButton(string name,string data,bool warning){
            var b=Button("",false);b.Width=b.Height=34;b.Padding=new Thickness(0);b.HorizontalAlignment=HorizontalAlignment.Center;b.Background=warning?B("#B83B45"):Field;b.BorderBrush=warning?B("#D5646F"):InputBorder;b.BorderThickness=new Thickness(1);b.ToolTip=name+(warning?HgpText.T(": đóng HGP, AutoCAD vẫn mở",": close HGP, keep AutoCAD open"):"");AutomationProperties.SetName(b,name);
            b.Content=new Path{Data=MediaGeometry.Parse(data),Width=19,Height=19,Stretch=Stretch.Uniform,Stroke=warning?Brushes.White:Muted,StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};return b;
        }
        public void TestClickLanguage(bool english){languageButtons[english].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
        public bool TestSettingsOpen{get{return settingsScroll.Visibility==Visibility.Visible;}}
        public void TestToggleSettings(){gear.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
        public void TestClickTkt(){legacy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
        public void TestClickCommand(string name){routes.Single(b=>(string)b.Tag==name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
 #if !HGP_NATIVE_ONLY
        public void TestNativeTrial(bool on){nativeTrial.IsChecked=on;}
        public bool TestNativeMode{get{return preferences.NativeTrial;}}
#endif
        public void TestTheme(bool dark){modeSelector.SelectedIndex=dark?1:2;}
        public void TestPrecision(int n){precision.Text=n.ToString(CultureInfo.InvariantCulture);}
        public bool TestRailVisible(){var r=stop.TransformToAncestor(surface).TransformBounds(new Rect(0,0,stop.ActualWidth,stop.ActualHeight));var g=gear.TransformToAncestor(surface).TransformBounds(new Rect(0,0,gear.ActualWidth,gear.ActualHeight));return r.Width>=33&&r.Height>=33&&g.Width>=33&&g.Height>=33&&r.Bottom<=g.Top&&g.Bottom<=surface.ActualHeight&&r.Top>=0;}
        public void TestScale(string s){scale.Text=s;}
        public void TestUnits(bool isMm){mm.IsChecked=isMm;}
        public void TestScrollEnd(){scroll.ScrollToEnd();}
        public string TestAreaLabel{get{return area.Text;}}public bool TestButtonPadding{get{return routes.All(x=>x.Padding.Left>=10&&HgpDialogTheme.ButtonPadding(x));}}public bool TestCompactNotes{get{return settingsStatus.Visibility==Visibility.Collapsed&&status.TextWrapping==TextWrapping.NoWrap&&scale.ToolTip!=null&&status.ToolTip!=null&&FontSize==13&&new[]{area,length,volume}.All(x=>x.FontSize==FontSize&&x.FontWeight==FontWeights.Normal&&x.VerticalAlignment==VerticalAlignment.Center);}}
        public void RefreshRows(IEnumerable<MeasureRow> updated){rows=updated.ToArray();removeSelection.IsEnabled=rows.Length>0;Update();}
        public void MarkRowsStale(){Current=null;area.Text=length.Text=volume.Text="--";status.Text=HgpText.T("Chờ cập nhật số đo","Waiting for updated measurements");ca.IsEnabled=cl.IsEnabled=cv.IsEnabled=all.IsEnabled=legacy.IsEnabled=false;}
        void Update(){try{Scale=Geometry.ParseScale(scale.Text);int n;if(!int.TryParse(precision.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)||n<0||n>6)throw new ArgumentException(HgpText.T("Số chữ số thập phân từ 0 đến 6.","Decimal places must be from 0 to 6."));preferences.Precision=n;preferences.Millimeters=mm.IsChecked==true;
#if !HGP_NATIVE_ONLY
            preferences.NativeTrial=nativeTrial.IsChecked==true;
#endif
            Current=Geometry.Calculate(rows,Scale);preferences.Scale=Scale;string unit=mm.IsChecked==true?(Scale==0.001?"m":Scale==1?"mm":""):"";area.Text=Number(Current.S)+(unit==""?"":" "+unit+"²");length.Text=Number(Current.L)+(unit==""?"":" "+unit);volume.Text=Number(Current.V)+(unit==""?"":" "+unit+"³");count.Text=Current.Count+HgpText.T(" đối tượng · "," objects · ")+Current.WithoutNumbers+HgpText.T(" không có số đo · "," without measurements · ")+Current.Skipped+HgpText.T(" bỏ qua"," skipped");status.Text="k = "+Scale.ToString("G",CultureInfo.InvariantCulture)+" · "+(unit==""?HgpText.T("Chưa xác nhận đơn vị","Units not confirmed"):HgpText.T("Không trừ chồng lấn","Overlaps not deducted"));status.ToolTip=HgpText.T("Đơn vị theo hệ số k. Không loại vùng chồng lấn, không tự đoán đơn vị bản vẽ.","Units use the scale factor k. Overlaps are not deducted; drawing units are not assumed.");status.Foreground=Muted;settingsStatus.Text="";settingsStatus.Visibility=Visibility.Collapsed;settingsStatus.Foreground=Muted;ca.IsEnabled=cl.IsEnabled=cv.IsEnabled=all.IsEnabled=true;
#if HGP_NATIVE_ONLY
            legacy.IsEnabled=true;foreach(var b in routes)b.IsEnabled=CanNative((string)b.Tag);
#else
            legacy.IsEnabled=PayloadReady||preferences.NativeTrial;foreach(var b in routes)b.IsEnabled=((string)b.Tag=="FIELDOBJECTS"||(string)b.Tag=="BASC")||PayloadReady||(preferences.NativeTrial&&CanNative((string)b.Tag));
#endif
            }catch(Exception e){Current=null;area.Text=length.Text=volume.Text="--";status.Text=e.Message;status.Foreground=B("#E65D64");settingsStatus.Visibility=Visibility.Visible;settingsStatus.Text=e.Message;status.ToolTip=e.Message;settingsStatus.Foreground=B("#E65D64");ca.IsEnabled=cl.IsEnabled=cv.IsEnabled=all.IsEnabled=legacy.IsEnabled=false;foreach(var b in routes)b.IsEnabled=false;}}
        void Copy(string s){try{Clipboard.SetText(s);status.Text=HgpText.T("Đã chép.","Copied.");status.Foreground=Muted;}catch(Exception ex){status.Text=HgpText.T("Không chép được: ","Unable to copy: ")+ex.Message;}}
        public Action<HgpAction> PaletteAction;public FrameworkElement TakePaletteContent(){Content=null;foreach(var key in Resources.Keys)surface.Resources[key]=Resources[key];surface.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,FontFamily);surface.SetValue(System.Windows.Documents.TextElement.FontSizeProperty,FontSize);surface.UseLayoutRounding=true;return surface;}
        void Exit(HgpAction a){if(a==HgpAction.Legacy&&!LegacyEnabled)return;Action=a;if(PaletteAction!=null)PaletteAction(a);else DialogResult=true;}
        TextBlock Value(){return new TextBlock{Foreground=Fg,FontSize=13,FontWeight=FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right,TextTrimming=TextTrimming.CharacterEllipsis};}
        void Row(StackPanel p,string name,TextBlock value,Button copy){var g=new Grid{Margin=new Thickness(0,3,0,3)};g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(180)});g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(72)});g.Children.Add(new TextBlock{Text=name,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center});var valueSurface=new Border{Background=Field,CornerRadius=new CornerRadius(5),Padding=new Thickness(6,0,6,0),MinHeight=30,Child=value};value.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("Text"){Source=value});Grid.SetColumn(valueSurface,1);g.Children.Add(valueSurface);Grid.SetColumn(copy,2);g.Children.Add(copy);p.Children.Add(g);}
        Tuple<Border,StackPanel> Panel(string title){var p=new StackPanel();p.Children.Add(new TextBlock{Text=title,Foreground=Accent,FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});return Tuple.Create(new Border{Background=Card,BorderBrush=CardBorder,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(8),Margin=new Thickness(0,0,0,6),Child=p},p);}
        Button Button(string t,bool primary){var b=new Button{Content=t,HorizontalContentAlignment=HorizontalAlignment.Center,Height=30,Padding=new Thickness(8,2,8,2),Margin=new Thickness(3,0,0,0),Background=primary?Accent:Field,Foreground=primary?ActionText:Fg,BorderBrush=primary?Accent:InputBorder,BorderThickness=new Thickness(1)};var temp=new ControlTemplate(typeof(Button));var bd=new FrameworkElementFactory(typeof(Border));bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));bd.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});bd.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});bd.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});bd.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetBinding(FrameworkElement.HorizontalAlignmentProperty,new System.Windows.Data.Binding("HorizontalContentAlignment"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);bd.AppendChild(cp);temp.VisualTree=bd;var tr=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};tr.Setters.Add(new Setter(UIElement.OpacityProperty,0.35));temp.Triggers.Add(tr);b.Template=temp;b.FontSize=13;HgpDialogTheme.ButtonTextFit(b);return b;}
    }
}