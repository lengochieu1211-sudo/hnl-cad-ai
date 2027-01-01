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
        readonly HgpDialogTheme theme;readonly Grid root;readonly Button cancel,preview;readonly TktSource[] source;readonly TextBox scale,start,prefix,suffix;readonly CheckBox linked,group;readonly DataGrid table;readonly TextBlock status;readonly Button create;
        readonly ComboBox[] sorts=new ComboBox[3];readonly CheckBox[] desc=new CheckBox[3];
        sealed class Edit {public string Id;public CheckBox On;public TextBox Header,Custom;public ComboBox Mode;}
        readonly List<Edit> cols=new List<Edit>();public TktTablePlan Plan{get;private set;}public bool Confirmed{get;private set;}
        Brush Bg{get{return theme.Bg;}}Brush Card{get{return theme.Card;}}Brush Fg{get{return theme.Fg;}}Brush Muted{get{return theme.Muted;}}Brush Accent{get{return theme.Accent;}}Brush Field{get{return theme.Field;}}
        public TktNativeWindow(IEnumerable<TktSource> rows,bool dark=true){
            theme=new HgpDialogTheme(dark);source=rows.ToArray();Title=BuildInfo.Title;Width=Math.Min(950,SystemParameters.WorkArea.Width-20);Height=Math.Min(670,SystemParameters.WorkArea.Height-20);MinWidth=720;MinHeight=460;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Bg;Foreground=Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;
            root=new Grid{Margin=new Thickness(12)};root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Content=root;
            var footer=new Grid{MinHeight=46,Margin=new Thickness(0,6,0,0)};footer.ColumnDefinitions.Add(new ColumnDefinition());footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(78)});footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(108)});footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(116)});Grid.SetRow(footer,1);root.Children.Add(footer);
            create=Btn("Tạo bảng",true);create.Margin=new Thickness(4,2,0,2);create.IsEnabled=false;create.Click+=(s,e)=>{if(Plan==null)return;Confirmed=true;DialogResult=true;};Grid.SetColumn(create,3);footer.Children.Add(create);
            preview=Btn("Xem trước",false);preview.Margin=new Thickness(4,2,0,2);preview.Click+=(s,e)=>Build();Grid.SetColumn(preview,2);footer.Children.Add(preview);
            cancel=Btn("Hủy",false);cancel.Margin=new Thickness(4,2,0,2);cancel.Click+=(s,e)=>Close();Grid.SetColumn(cancel,1);footer.Children.Add(cancel);
            status=new TextBlock{Foreground=Muted,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};footer.Children.Add(status);
            var grid=new Grid();root.Children.Add(grid);grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(355)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var controls=new StackPanel{Margin=new Thickness(0,0,8,0)};var scroll=new ScrollViewer{Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};grid.Children.Add(scroll);
            controls.Children.Add(Label("Cấu hình bảng",true));scale=Input("0.001");start=Input("1");prefix=Input("");suffix=Input("");controls.Children.Add(Row("Hệ số",scale));controls.Children.Add(Row("STT bắt đầu",start));controls.Children.Add(Row("Tiền tố",prefix));controls.Children.Add(Row("Hậu tố",suffix));
            linked=Check("Liên kết Field",true);group=Check("Gom theo Layer",false);controls.Children.Add(linked);controls.Children.Add(group);
            string[] sortNames={"Gần nhất / bỏ qua","Tên","Diện tích","Chiều dài","Thể tích","X","Y","Layer"};
            for(int i=0;i<3;i++){sorts[i]=theme.Combo(sortNames);desc[i]=Check("Giảm",false);var sp=new Grid();sp.ColumnDefinitions.Add(new ColumnDefinition());sp.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(66)});sp.Children.Add(sorts[i]);Grid.SetColumn(desc[i],1);desc[i].Margin=new Thickness(7,4,0,4);sp.Children.Add(desc[i]);controls.Children.Add(Row("Sắp xếp "+(i+1),sp));sorts[i].SelectionChanged+=(s,e)=>Invalidate();}
            controls.Children.Add(Label("Cột xuất",true));
            string[] ids=TktTable.ColumnIds;string[] names={"STT","TÊN","DIỆN TÍCH","CHIỀU DÀI","THỂ TÍCH","LAYER","GHI CHÚ","VẬT LIỆU","CUST3","CUST4","CUST5"};
            for(int i=0;i<ids.Length;i++){
                var ed=new Edit{Id=ids[i],On=Check(ids[i],i<5),Header=Input(names[i]),Custom=Input(""),Mode=theme.Combo("Giá trị cố định","TAG","Công thức")};cols.Add(ed);
                var line=new DockPanel{Margin=new Thickness(0,0,0,4)};ed.On.Width=75;DockPanel.SetDock(ed.On,Dock.Left);line.Children.Add(ed.On);line.Children.Add(ed.Header);controls.Children.Add(line);
                if(i>=6){var ext=new DockPanel{Margin=new Thickness(75,0,0,4)};ed.Mode.Width=135;DockPanel.SetDock(ed.Mode,Dock.Left);ext.Children.Add(ed.Mode);ext.Children.Add(ed.Custom);controls.Children.Add(ext);ed.Mode.SelectionChanged+=(s,e)=>Invalidate();}
            }
            controls.Children.Add(new TextBlock{Text="C# TEST: bảng và công thức cơ bản. Cấu hình Text/Block mẫu, Excel, định dạng nâng cao và tất cả tùy chọn V101 chưa hoàn tất; lệnh gốc còn nguyên.",Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,5)});
            table=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,EnableRowVirtualization=true,EnableColumnVirtualization=true,Background=Card,Foreground=Fg,RowBackground=Bg,AlternatingRowBackground=Card,CanUserAddRows=false,HeadersVisibility=DataGridHeadersVisibility.Column};Grid.SetColumn(table,1);theme.Table(table);grid.Children.Add(table);Build();
        }
        TextBlock Label(string text,bool heading=false){return new TextBlock{Text=text,Foreground=heading?Accent:Muted,FontWeight=heading?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(0,5,0,5),VerticalAlignment=VerticalAlignment.Center};}
        FrameworkElement Row(string label,FrameworkElement editor){var r=new DockPanel{Margin=new Thickness(0,0,0,6)};var t=Label(label);t.Width=96;DockPanel.SetDock(t,Dock.Left);r.Children.Add(t);r.Children.Add(editor);return r;}
        TextBox Input(string value){var t=new TextBox{Text=value,Height=28,Padding=new Thickness(5,3,5,3),Background=Field,Foreground=Fg,BorderBrush=theme.BorderLine};t.TextChanged+=(s,e)=>Invalidate();return t;}
        CheckBox Check(string value,bool on){var c=new CheckBox{Content=value,IsChecked=on,Foreground=Fg,Margin=new Thickness(0,4,0,4)};c.Checked+=(s,e)=>Invalidate();c.Unchecked+=(s,e)=>Invalidate();return c;}
        Button Btn(string caption,bool primary){return theme.Button(caption,primary);}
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
        public bool TestFooterVisible(){return new[]{create,preview,cancel}.All(b=>{Rect r=b.TransformToAncestor(root).TransformBounds(new Rect(0,0,b.ActualWidth,b.ActualHeight));return r.Width>=65&&r.Height>=29&&r.Bottom<=root.ActualHeight+0.1&&r.Right<=root.ActualWidth+0.1;});}
        public bool TestSortDirectionVisible(){return desc.All(b=>b.ActualWidth>=55&&b.DesiredSize.Width<=b.ActualWidth+b.Margin.Left+b.Margin.Right+1);}
        public bool TestThemed(){return sorts.All(c=>c.Template!=null&&c.Background==theme.Field&&c.Foreground==theme.Fg)&&table.ColumnHeaderStyle!=null;}
    }
}
