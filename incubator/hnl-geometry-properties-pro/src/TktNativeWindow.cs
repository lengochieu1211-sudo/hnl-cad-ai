using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
namespace HNL.HGP {
    public sealed class TktNativeWindow:Window {
        readonly TktSource[] source;readonly TextBox scale,start,prefix,suffix;readonly CheckBox linked,group;readonly DataGrid table;readonly TextBlock status;readonly Button create;
        readonly ComboBox[] sorts=new ComboBox[3];readonly CheckBox[] desc=new CheckBox[3];
        sealed class Edit {public string Id;public CheckBox On;public TextBox Header,Custom;public ComboBox Mode;}
        readonly List<Edit> cols=new List<Edit>();public TktTablePlan Plan{get;private set;}public bool Confirmed{get;private set;}
        static readonly Brush Bg=B("#1B1F23"),Card=B("#252A30"),Fg=B("#F1F5F9"),Muted=B("#AEB8C4"),Accent=B("#38BDF8"),Field=B("#1E2328");
        static Brush B(string s){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));}
        public TktNativeWindow(IEnumerable<TktSource> rows){
            source=rows.ToArray();Title=BuildInfo.Title+" · TKT C# TEST";Width=900;Height=680;MinWidth=680;MinHeight=480;WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=Bg;Foreground=Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;
            var root=new DockPanel{Margin=new Thickness(10)};Content=root;
            var footer=new DockPanel{Margin=new Thickness(0,5,0,0)};DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            create=Btn("Tạo bảng",true);create.Width=115;create.IsEnabled=false;create.Click+=(s,e)=>{if(Plan==null)return;Confirmed=true;DialogResult=true;};DockPanel.SetDock(create,Dock.Right);footer.Children.Add(create);
            var preview=Btn("Xem trước",false);preview.Width=100;preview.Click+=(s,e)=>Build();DockPanel.SetDock(preview,Dock.Right);footer.Children.Add(preview);
            var close=Btn("Hủy",false);close.Width=70;close.Click+=(s,e)=>Close();DockPanel.SetDock(close,Dock.Right);footer.Children.Add(close);
            status=new TextBlock{Foreground=Muted,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};footer.Children.Add(status);
            var grid=new Grid();root.Children.Add(grid);grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(335)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var controls=new StackPanel{Margin=new Thickness(0,0,8,0)};var scroll=new ScrollViewer{Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};grid.Children.Add(scroll);
            controls.Children.Add(Label("Cấu hình bảng",true));scale=Input("0.001");start=Input("1");prefix=Input("");suffix=Input("");controls.Children.Add(Row("Hệ số",scale));controls.Children.Add(Row("STT bắt đầu",start));controls.Children.Add(Row("Tiền tố",prefix));controls.Children.Add(Row("Hậu tố",suffix));
            linked=Check("Liên kết Field",true);group=Check("Gom theo Layer",false);controls.Children.Add(linked);controls.Children.Add(group);
            string[] sortNames={"Gần nhất / bỏ qua","Tên","Diện tích","Chiều dài","Thể tích","X","Y","Layer"};
            for(int i=0;i<3;i++){sorts[i]=new ComboBox{ItemsSource=sortNames,SelectedIndex=0,Height=28};desc[i]=Check("Giảm",false);var sp=new StackPanel{Orientation=Orientation.Horizontal};sorts[i].Width=168;sp.Children.Add(sorts[i]);sp.Children.Add(desc[i]);controls.Children.Add(Row("Sắp xếp "+(i+1),sp));sorts[i].SelectionChanged+=(s,e)=>Invalidate();}
            controls.Children.Add(Label("Cột xuất",true));
            string[] ids=TktTable.ColumnIds;string[] names={"STT","TÊN","DIỆN TÍCH","CHIỀU DÀI","THỂ TÍCH","LAYER","GHI CHÚ","VẬT LIỆU","CUST3","CUST4","CUST5"};
            for(int i=0;i<ids.Length;i++){
                var ed=new Edit{Id=ids[i],On=Check(ids[i],i<5),Header=Input(names[i]),Custom=Input(""),Mode=new ComboBox{ItemsSource=new[]{"Giá trị cố định","TAG","Công thức"},SelectedIndex=0,Height=27}};cols.Add(ed);
                var line=new DockPanel();ed.On.Width=75;DockPanel.SetDock(ed.On,Dock.Left);line.Children.Add(ed.On);line.Children.Add(ed.Header);controls.Children.Add(line);
                if(i>=6){var ext=new DockPanel{Margin=new Thickness(75,0,0,4)};ed.Mode.Width=115;DockPanel.SetDock(ed.Mode,Dock.Left);ext.Children.Add(ed.Mode);ext.Children.Add(ed.Custom);controls.Children.Add(ext);ed.Mode.SelectionChanged+=(s,e)=>Invalidate();}
            }
            controls.Children.Add(new TextBlock{Text="C# TEST: bảng và công thức cơ bản. Cấu hình Text/Block mẫu, Excel, định dạng nâng cao và tất cả tùy chọn V101 chưa hoàn tất; lệnh gốc còn nguyên.",Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,5)});
            table=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,EnableRowVirtualization=true,EnableColumnVirtualization=true,Background=Card,Foreground=Fg,RowBackground=Bg,AlternatingRowBackground=Card,CanUserAddRows=false,HeadersVisibility=DataGridHeadersVisibility.Column};Grid.SetColumn(table,1);grid.Children.Add(table);Build();
        }
        static TextBlock Label(string text,bool heading=false){return new TextBlock{Text=text,Foreground=heading?Accent:Muted,FontWeight=heading?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(0,5,0,5),VerticalAlignment=VerticalAlignment.Center};}
        static FrameworkElement Row(string label,FrameworkElement editor){var r=new DockPanel{Margin=new Thickness(0,0,0,4)};var t=Label(label);t.Width=105;DockPanel.SetDock(t,Dock.Left);r.Children.Add(t);r.Children.Add(editor);return r;}
        TextBox Input(string value){var t=new TextBox{Text=value,Height=28,Padding=new Thickness(5,3,5,3),Background=Field,Foreground=Fg,BorderBrush=Muted};t.TextChanged+=(s,e)=>Invalidate();return t;}
        CheckBox Check(string value,bool on){var c=new CheckBox{Content=value,IsChecked=on,Foreground=Fg,Margin=new Thickness(0,4,0,4)};c.Checked+=(s,e)=>Invalidate();c.Unchecked+=(s,e)=>Invalidate();return c;}
        static Button Btn(string caption,bool primary){return new Button{Content=caption,Height=32,Background=primary?Accent:Card,Foreground=primary?Bg:Fg,Margin=new Thickness(4,0,0,0)};}
        void Invalidate(){Plan=null;if(create!=null)create.IsEnabled=false;if(status!=null)status.Text="Cấu hình đã đổi · xem trước lại.";}
        public bool Build(){try{
            double k=Geometry.ParseScale(scale.Text);int n;if(!int.TryParse(start.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)||n<1)throw new ArgumentException("STT bắt đầu không hợp lệ.");
            var selected=cols.Where(c=>c.On.IsChecked==true).Select(c=>new TktColumn(c.Id,c.Header.Text,c.Mode.SelectedIndex==1?"":c.Custom.Text,c.Mode.SelectedIndex==2,c.Mode.SelectedIndex==1?c.Custom.Text:"")).ToArray();
            var keys=new List<TktSortKey>();if(sorts[0].SelectedIndex>0)for(int i=0;i<3;i++)if(sorts[i].SelectedIndex>0)keys.Add(new TktSortKey(sorts[i].SelectedIndex-1,desc[i].IsChecked==true));
            Plan=TktTable.Build(source,selected,k,n,prefix.Text,suffix.Text,group.IsChecked==true,keys,linked.IsChecked==true);
            table.Columns.Clear();for(int i=0;i<Plan.Columns.Length;i++)table.Columns.Add(new DataGridTextColumn{Header=Plan.Columns[i].Header,Binding=new Binding("["+i+"]"),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
            table.ItemsSource=Plan.Rows.Select(r=>r.Select(v=>v.Text).ToArray()).Concat(new[]{Plan.Total.Select(v=>v.Text).ToArray()}).ToArray();
            status.Text=Plan.Rows.Length+" đối tượng · "+Plan.Columns.Length+" cột · kiểm tra trước khi tạo.";create.IsEnabled=true;return true;
        }catch(Exception ex){Plan=null;create.IsEnabled=false;table.ItemsSource=null;table.Columns.Clear();status.Text=ex.Message;return false;}}
        public void TestScale(string s){scale.Text=s;}public bool CanCreate{get{return create.IsEnabled;}}
    }
}
