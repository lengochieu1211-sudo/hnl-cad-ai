using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
namespace HNL.HGP {
    public sealed class BlockTableWindow:Window {
        readonly TktSource[] source,samples;readonly HgpDialogTheme theme;readonly ComboBox sample;readonly TextBox start;readonly CheckBox exact,linked;readonly ComboBox[] sort=new ComboBox[3];readonly CheckBox[] desc=new CheckBox[3];readonly StackPanel items=new StackPanel();readonly DataGrid table;readonly TextBlock status;readonly Button create;
        sealed class Edit{public string Id;public CheckBox Enabled,Formula;public TextBox Header,Tag;public StackPanel Panel;}
        readonly List<Edit> edits=new List<Edit>();public TktTablePlan Plan{get;private set;}public bool Confirmed{get;private set;}
        public BlockTableWindow(IEnumerable<TktSource> rows,bool dark=true){
            source=rows.ToArray();samples=source.Where(r=>!string.IsNullOrWhiteSpace(r.BlockName)&&r.Attributes.Length>0).ToArray();if(samples.Length==0)throw new ArgumentException("Chưa chọn Block có Attribute.");
            theme=new HgpDialogTheme(dark);Title=BuildInfo.Title;Width=Math.Min(1000,SystemParameters.WorkArea.Width-20);Height=Math.Min(690,SystemParameters.WorkArea.Height-20);MinWidth=720;MinHeight=460;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=theme.Bg;Foreground=theme.Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;
            var root=new Grid{Margin=new Thickness(12)};root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Content=root;
            var main=new Grid();main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(368)});main.ColumnDefinitions.Add(new ColumnDefinition());root.Children.Add(main);
            var left=new StackPanel{Margin=new Thickness(0,0,8,0)};main.Children.Add(new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});left.Children.Add(Label("Bảng tổng hợp từ Block",true));
            sample=theme.Combo(samples.Select(r=>r.BlockName+" · "+r.Key).ToArray());left.Children.Add(Row("Block mẫu",sample));
            exact=Check("Chỉ lấy đúng Block mẫu",true);linked=Check("Liên kết Field",true);left.Children.Add(exact);left.Children.Add(linked);start=Input("1");left.Children.Add(Row("STT bắt đầu",start));
            var options=new[]{"Gần nhất / bỏ qua","STT","Tên","Diện tích","Chiều dài","Thể tích","CUST1","CUST2","CUST3","CUST4","CUST5"};
            for(int i=0;i<3;i++){sort[i]=theme.Combo(options);desc[i]=Check("Giảm",false);var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(66)});g.Children.Add(sort[i]);Grid.SetColumn(desc[i],1);g.Children.Add(desc[i]);left.Children.Add(Row("Sắp xếp "+(i+1),g));sort[i].SelectionChanged+=(s,e)=>Invalidate();}
            left.Children.Add(Label("Cột xuất · TAG hoặc công thức",true));left.Children.Add(items);
            table=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,EnableRowVirtualization=true,EnableColumnVirtualization=true,CanUserAddRows=false,HeadersVisibility=DataGridHeadersVisibility.Column,Background=theme.Card,Foreground=theme.Fg,RowBackground=theme.Bg,AlternatingRowBackground=theme.Card};theme.Table(table);ScrollViewer.SetHorizontalScrollBarVisibility(table,ScrollBarVisibility.Auto);Grid.SetColumn(table,1);main.Children.Add(table);
            var footer=new Grid{MinHeight=46,Margin=new Thickness(0,6,0,0)};footer.ColumnDefinitions.Add(new ColumnDefinition());foreach(double w in new[]{78,108,116})footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w)});Grid.SetRow(footer,1);root.Children.Add(footer);status=Label("",false);status.TextWrapping=TextWrapping.Wrap;footer.Children.Add(status);
            var cancel=theme.Button("Hủy",false);cancel.Click+=(s,e)=>Close();Grid.SetColumn(cancel,1);footer.Children.Add(cancel);var preview=theme.Button("Xem trước",false);preview.Margin=new Thickness(4,0,0,0);preview.Click+=(s,e)=>Build();Grid.SetColumn(preview,2);footer.Children.Add(preview);create=theme.Button("Tạo bảng",true);create.Margin=new Thickness(4,0,0,0);create.Click+=(s,e)=>{if(Plan==null)return;Confirmed=true;DialogResult=true;};Grid.SetColumn(create,3);footer.Children.Add(create);
            sample.SelectionChanged+=(s,e)=>ApplySample();ApplySample();Build();
        }
        TextBlock Label(string s,bool head){return new TextBlock{Text=s,Foreground=head?theme.Accent:theme.Muted,FontWeight=head?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,5,0,5)};}
        FrameworkElement Row(string caption,FrameworkElement input){var p=new DockPanel{Margin=new Thickness(0,0,0,6)};var t=Label(caption,false);t.Width=102;DockPanel.SetDock(t,Dock.Left);p.Children.Add(t);p.Children.Add(input);return p;}
        TextBox Input(string s){var t=new TextBox{Text=s,Height=28,Padding=new Thickness(5,3,5,3),Background=theme.Field,Foreground=theme.Fg,BorderBrush=theme.BorderLine};t.TextChanged+=(s1,e)=>Invalidate();return t;}
        CheckBox Check(string s,bool on){var c=new CheckBox{Content=s,IsChecked=on,Foreground=theme.Fg,Margin=new Thickness(0,4,0,4)};c.Checked+=(s1,e)=>Invalidate();c.Unchecked+=(s1,e)=>Invalidate();return c;}
        void Invalidate(){Plan=null;if(create!=null)create.IsEnabled=false;if(status!=null)status.Text="Cấu hình đã đổi · xem trước lại.";}
        void Draw(){items.Children.Clear();foreach(var e in edits)items.Children.Add(e.Panel);Invalidate();}
        void Move(Edit e,int delta){int i=edits.IndexOf(e),j=i+delta;if(j<0||j>=edits.Count)return;edits.RemoveAt(i);edits.Insert(j,e);Draw();}
        void ApplySample(){if(sample.SelectedIndex<0)return;var current=samples[sample.SelectedIndex];var mapped=TktBlockTable.Sample(current);var byId=mapped.ToDictionary(c=>c.Id);var all=mapped.Select(c=>c.Id).Concat(TktTable.ColumnIds.Where(id=>!byId.ContainsKey(id))).ToArray();edits.Clear();
            foreach(string id in all){TktColumn c;bool on=byId.TryGetValue(id,out c);var e=new Edit{Id=id,Enabled=Check(id,on),Header=Input(on?c.Header:id),Tag=Input(on?c.Tag:""),Formula=Check("Công thức",false),Panel=new StackPanel{Margin=new Thickness(0,0,0,5)}};edits.Add(e);var row=new DockPanel();e.Enabled.Width=72;DockPanel.SetDock(e.Enabled,Dock.Left);row.Children.Add(e.Enabled);foreach(int d in new[]{1,-1}){int delta=d;var move=theme.Button(d==1?"↓":"↑",false);move.Width=25;move.Height=28;move.Click+=(s,v)=>Move(e,delta);DockPanel.SetDock(move,Dock.Right);row.Children.Add(move);}row.Children.Add(e.Header);e.Panel.Children.Add(row);if(id!="LAYER"){var lower=new DockPanel{Margin=new Thickness(72,2,0,0)};var label=Label("TAG",false);label.Width=48;DockPanel.SetDock(label,Dock.Left);lower.Children.Add(label);if(id.StartsWith("CUST",StringComparison.Ordinal)){e.Formula.Width=86;DockPanel.SetDock(e.Formula,Dock.Right);lower.Children.Add(e.Formula);e.Formula.Checked+=(s,v)=>label.Text="Biểu thức";e.Formula.Unchecked+=(s,v)=>label.Text="TAG";}lower.Children.Add(e.Tag);e.Panel.Children.Add(lower);}}
            Draw();
        }
        public bool Build(){try{int n;if(!int.TryParse(start.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)||n<1)throw new ArgumentException("STT bắt đầu không hợp lệ.");
            var columns=edits.Where(e=>e.Enabled.IsChecked==true).Select(e=>new TktColumn(e.Id,e.Header.Text,e.Formula.IsChecked==true?e.Tag.Text:"",e.Formula.IsChecked==true,e.Formula.IsChecked==true?"":e.Tag.Text)).ToArray();var keys=new List<TktSortKey>();if(sort[0].SelectedIndex>0)for(int i=0;i<3;i++)if(sort[i].SelectedIndex>0)keys.Add(new TktSortKey(sort[i].SelectedIndex-1,desc[i].IsChecked==true));
            Plan=TktBlockTable.Build(source,samples[sample.SelectedIndex],exact.IsChecked==true,columns,n,keys,linked.IsChecked==true);
            table.Columns.Clear();for(int i=0;i<Plan.Columns.Length;i++)table.Columns.Add(new DataGridTextColumn{Header=Plan.Columns[i].Header,Binding=new Binding("["+i+"]"),Width=new DataGridLength(1,DataGridLengthUnitType.Star),MinWidth=Math.Max(84,Math.Min(320,Plan.Columns[i].Header.Length*9+26))});
            var display=Plan.Rows.Select(r=>r.Select(c=>c.Text).ToArray());if(Plan.HasTotal)display=display.Concat(new[]{Plan.Total.Select(c=>c.Text).ToArray()});table.ItemsSource=display.ToArray();
            int errors=Plan.Rows.SelectMany(r=>r).Count(c=>c.Text=="#ERR");status.Text=Plan.Rows.Length+" Block · "+Plan.Columns.Length+" cột"+(errors>0?" · "+errors+" ô #ERR":"")+".";create.IsEnabled=true;return true;
            }catch(Exception ex){Plan=null;table.ItemsSource=null;table.Columns.Clear();status.Text=ex.Message;create.IsEnabled=false;return false;}
        }
        public void TestExact(bool x){exact.IsChecked=x;}public void TestStart(string text){start.Text=text;}public bool CanCreate{get{return create.IsEnabled;}}
    }
}
