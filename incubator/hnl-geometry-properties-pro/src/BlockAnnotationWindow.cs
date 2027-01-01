using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
namespace HNL.HGP {
    public sealed class BlockAnnotationWindow:Window {
        readonly HgpDialogTheme theme;readonly TktSource[] source;readonly TktNativeWindow globals;FormulaAttribute[] sample;string sampleName;readonly TextBlock heading;Button remap;public bool UseSample{get{return sample!=null;}}TktConfig config;readonly StackPanel items=new StackPanel();readonly DataGrid grid;readonly TextBlock status;readonly Button create;
        sealed class Edit{public string Id;public CheckBox Enabled;public TextBox Header,Tag,Value;public StackPanel Panel;}
        readonly List<Edit> edits=new List<Edit>();public TktColumn[] AnnotationColumns{get;private set;}public TktTablePlan Plan{get;private set;}public TktTablePlan FieldPlan{get;private set;}public bool Confirmed{get;private set;}public bool SavedOnly{get;private set;}public TktConfig SavedConfig{get;private set;}
        public BlockAnnotationWindow(IEnumerable<TktSource> rows,TktNativeWindow settings,FormulaAttribute[] sampleAttrs=null,string sampleName="",bool dark=true){
            source=rows.ToArray();globals=settings;sample=sampleAttrs;this.sampleName=sampleName??"";config=settings.WorkingConfig;theme=new HgpDialogTheme(dark);Title=BuildInfo.Title;Width=Math.Min(1000,SystemParameters.WorkArea.Width-20);Height=Math.Min(660,SystemParameters.WorkArea.Height-20);MinWidth=720;MinHeight=460;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=theme.Bg;Foreground=theme.Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;HgpDialogTheme.Install(this);
            var root=new Grid{Margin=new Thickness(12)};root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Content=root;
            var body=new Grid();body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(372)});body.ColumnDefinitions.Add(new ColumnDefinition());root.Children.Add(body);
            var left=new StackPanel{Margin=new Thickness(0,0,8,0)};body.Children.Add(new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});heading=new TextBlock{Text=sample==null?"Ký hiệu Block mới":"Ký hiệu Block mẫu · "+sampleName,Foreground=theme.Accent,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};left.Children.Add(heading);
            left.Children.Add(new TextBlock{Text="Cột ký hiệu và thứ tự xuất bảng",Foreground=theme.Muted,Margin=new Thickness(0,0,0,4)});left.Children.Add(items);
            grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,EnableRowVirtualization=true,EnableColumnVirtualization=true,CanUserAddRows=false,HeadersVisibility=DataGridHeadersVisibility.Column,Background=theme.Card,Foreground=theme.Fg,RowBackground=theme.Bg,AlternatingRowBackground=theme.Card};theme.Table(grid);ScrollViewer.SetHorizontalScrollBarVisibility(grid,ScrollBarVisibility.Auto);Grid.SetColumn(grid,1);body.Children.Add(grid);
            var footer=new Grid{MinHeight=46,Margin=new Thickness(0,6,0,0)};footer.ColumnDefinitions.Add(new ColumnDefinition());foreach(double w in new[]{78,116,108,134})footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w)});Grid.SetRow(footer,1);root.Children.Add(footer);status=new TextBlock{Foreground=theme.Muted,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};HgpDialogTheme.CompactStatus(status);footer.Children.Add(status);
            var cancel=theme.Button("Hủy",false);cancel.Click+=(s,e)=>Close();Grid.SetColumn(cancel,1);footer.Children.Add(cancel);var preview=theme.Button("Xem trước",false);preview.Margin=new Thickness(4,0,0,0);preview.Click+=(s,e)=>Build();Grid.SetColumn(preview,3);footer.Children.Add(preview);var save=theme.Button("Lưu cấu hình",false);save.Margin=new Thickness(4,0,0,0);save.Click+=(s,e)=>{try{SaveSettings();SavedOnly=true;DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}};Grid.SetColumn(save,2);footer.Children.Add(save);create=theme.Button("Tạo ký hiệu + bảng",true);create.Margin=new Thickness(4,0,0,0);create.Click+=(s,e)=>{if(Plan==null)return;try{SaveSettings();}catch(Exception ex){status.Text=ex.Message;return;}Confirmed=true;DialogResult=true;};Grid.SetColumn(create,4);footer.Children.Add(create);
            bool sameSample=sample!=null&&string.Equals(config.String("*BLKTEMPLATENAME*"),this.sampleName,StringComparison.OrdinalIgnoreCase);
            if(sample!=null&&!sameSample)LoadSample();else LoadSpecs(config.ReadMode("BLK"));
            if(sample!=null){remap=theme.Button("Tự nhận TAG từ Block mẫu",false);remap.Margin=new Thickness(0,5,0,0);remap.Click+=(s,e)=>{LoadSample();Build();};left.Children.Insert(1,remap);}
            var reset=theme.Button("Mặc định ký hiệu",false);reset.Margin=new Thickness(0,0,0,5);reset.Click+=(s,e)=>{if(MessageBox.Show("Khôi phục riêng ký hiệu Block, dùng Block mới?","HGP",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)ResetMode();};left.Children.Insert(1,reset);Build();
        }
        void ResetMode(){bool layer=edits.Single(e=>e.Id=="LAYER").Enabled.IsChecked==true;config=config.ResetMode("BLK");sample=null;sampleName="";heading.Text="Ký hiệu Block mới";if(remap!=null)remap.Visibility=Visibility.Collapsed;LoadSpecs(config.ReadMode("BLK"));edits.Single(e=>e.Id=="LAYER").Enabled.IsChecked=layer;Build();}public void TestResetMode(){ResetMode();}
        void LoadSample(){var mapped=BlockAnnotation.Sample(sample);var byId=mapped.ToDictionary(c=>c.Id);var defaults=TktConfig.Defaults().ReadMode("BLK").ToDictionary(x=>x.Id);var order=mapped.Select(c=>c.Id).Concat(TktTable.ColumnIds.Where(id=>!byId.ContainsKey(id)));LoadSpecs(order.Select(id=>{TktColumn c;if(byId.TryGetValue(id,out c))return new TktModeColumn(id,true,c.Header,c.Tag,c.Custom);var d=defaults[id];return new TktModeColumn(id,id=="LAYER"&&globals.LayerColumnValue,d.Header,d.Tag,d.Value);}).ToArray());}
        void LoadSpecs(IEnumerable<TktModeColumn> specs){edits.Clear();
            foreach(var spec in specs){string id=spec.Id;var e=new Edit{Id=id,Enabled=Check(id,spec.Enabled),Header=Input(spec.Header),Tag=Input(spec.Tag),Value=Input(spec.Value),Panel=new StackPanel{Margin=new Thickness(0,0,0,5)}};edits.Add(e);
                var row=new DockPanel();e.Enabled.Width=72;DockPanel.SetDock(e.Enabled,Dock.Left);row.Children.Add(e.Enabled);foreach(int d in new[]{1,-1}){int delta=d;var move=theme.Button(d==1?"↓":"↑",false);move.Width=30;move.Padding=new Thickness(3,0,3,0);move.Margin=new Thickness(3,0,0,0);move.Height=30;move.Click+=(s,v)=>Move(e,delta);DockPanel.SetDock(move,Dock.Right);row.Children.Add(move);}row.Children.Add(e.Header);e.Panel.Children.Add(row);
                if(id!="LAYER"){e.Tag.IsReadOnly=sample==null&&!id.StartsWith("CUST",StringComparison.Ordinal);e.Panel.Children.Add(Row("TAG",e.Tag));if(id.StartsWith("CUST",StringComparison.Ordinal))e.Panel.Children.Add(Row("Giá trị",e.Value));}}
            Draw();
        }
        void SaveSettings(){var next=config.WriteMode("BLK",edits.Select(e=>new TktModeColumn(e.Id,e.Enabled.IsChecked==true,e.Header.Text,e.Tag.Text,e.Value.Text)));next.Set("*USEBLOCKATT*","1");next.Set("*USEEXACTBLOCK*",sample==null?"0":"1");next.Set("*BLKTEMPLATENAME*",sample==null?"":sampleName);SavedConfig=next;config=next;}
        FrameworkElement Row(string s,FrameworkElement v){var p=new DockPanel{Margin=new Thickness(72,2,0,0)};var label=new TextBlock{Text=s,Foreground=theme.Muted,Width=52,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(label,Dock.Left);p.Children.Add(label);p.Children.Add(v);return p;}
        TextBox Input(string s){var t=new TextBox{Text=s,Height=30,Padding=new Thickness(5,3,5,3),Background=theme.Field,Foreground=theme.Fg,BorderBrush=theme.BorderLine};t.TextChanged+=(s1,e)=>Invalidate();return t;}
        CheckBox Check(string s,bool on){var c=new CheckBox{Content=s,IsChecked=on,Foreground=theme.Fg,Margin=new Thickness(0,4,0,4)};c.Checked+=(s1,e)=>Invalidate();c.Unchecked+=(s1,e)=>Invalidate();return c;}
        void Invalidate(){Plan=null;FieldPlan=null;if(create!=null)create.IsEnabled=false;if(status!=null)status.Text="Cần xem trước lại";}
        void Draw(){items.Children.Clear();foreach(var e in edits)items.Children.Add(e.Panel);Invalidate();}
        void Move(Edit e,int delta){int i=edits.IndexOf(e),j=i+delta;if(j<0||j>=edits.Count)return;edits.RemoveAt(i);edits.Insert(j,e);Draw();}
        public bool Build(){try{
            AnnotationColumns=BlockAnnotation.Validate(edits.Where(e=>e.Enabled.IsChecked==true).Select(e=>new TktColumn(e.Id,e.Header.Text,e.Value.Text,false,e.Tag.Text)),sample);
            var cols=BlockAnnotation.TableColumns(AnnotationColumns);var allSort=edits.Select(e=>new TktColumn(e.Id,e.Header.Text,e.Value.Text)).ToArray();Plan=TktTable.Build(source,cols,globals.ScaleValue,globals.StartValue,globals.PrefixValue,globals.SuffixValue,globals.GroupValue,globals.SortValues,globals.LinkValue,allSort,globals.LayerPrefixValue);
            FieldPlan=TktTable.Build(source,cols,globals.ScaleValue,globals.StartValue,globals.PrefixValue,globals.SuffixValue,globals.GroupValue,globals.SortValues,true,allSort,globals.LayerPrefixValue);
            if(!Plan.RowKeys.SequenceEqual(FieldPlan.RowKeys))throw new InvalidOperationException("Thứ tự nguồn không khớp.");
            grid.Columns.Clear();for(int i=0;i<Plan.Columns.Length;i++)grid.Columns.Add(new DataGridTextColumn{Header=Plan.Columns[i].Header,Binding=new Binding("["+i+"]"),Width=new DataGridLength(1,DataGridLengthUnitType.Star),MinWidth=Math.Max(84,Math.Min(320,Plan.Columns[i].Header.Length*9+26))});
            var display=Plan.Rows.Select(r=>r.Select(c=>c.Text).ToArray());if(Plan.HasTotal)display=display.Concat(new[]{Plan.Total.Select(c=>c.Text).ToArray()});grid.ItemsSource=display.ToArray();
            status.Text=source.Count(r=>!r.IsText)+" Block ký hiệu mới · "+Plan.Rows.Length+" dòng bảng.";create.IsEnabled=true;return true;
            }catch(Exception ex){Plan=null;FieldPlan=null;grid.Columns.Clear();grid.ItemsSource=null;status.Text=ex.Message;create.IsEnabled=false;return false;}
        }
        public bool TestTableSpacing{get{return grid.MinRowHeight>=24&&HgpDialogTheme.ArrowSpacing(this);}}public bool CanCreate{get{return create.IsEnabled;}}public TktConfig TestSave(){SaveSettings();return SavedConfig;}
    }
}
