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
        readonly HgpDialogTheme theme;readonly TktSource[] source;readonly TktNativeWindow globals;FormulaAttribute[] sample;string sampleName;readonly TextBlock heading;readonly TextBlock sttWarning;Button remap;public bool UseSample{get{return sample!=null;}}TktConfig config;readonly StackPanel items=new StackPanel();readonly DataGrid grid;readonly TextBlock status;readonly Button create;readonly TextBox prefix,suffix,start;
        sealed class Edit{public string Id;public CheckBox Enabled;public TextBox Header,Tag,Value;public StackPanel Panel;}
        readonly List<Edit> edits=new List<Edit>();readonly ComboBox[] sorts=new ComboBox[3];readonly CheckBox[] desc=new CheckBox[3];public TktColumn[] AnnotationColumns{get;private set;}public TktTablePlan Plan{get;private set;}public TktTablePlan FieldPlan{get;private set;}public bool Confirmed{get;private set;}public bool SavedOnly{get;private set;}public int SelectionAction{get;private set;}public bool SampleRequested{get;private set;}public TktConfig SavedConfig{get;private set;}
        public BlockAnnotationWindow(IEnumerable<TktSource> rows,TktNativeWindow settings,FormulaAttribute[] sampleAttrs=null,string sampleName="",bool dark=true,TktConfig workingConfig=null){
            source=rows.ToArray();globals=settings;sample=sampleAttrs;this.sampleName=sampleName??"";config=workingConfig==null?settings.WorkingConfig:workingConfig.Clone();theme=new HgpDialogTheme(dark);Title=BuildInfo.Title;Width=Math.Min(1000,SystemParameters.WorkArea.Width-20);Height=Math.Min(660,SystemParameters.WorkArea.Height-20);MinWidth=720;MinHeight=460;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=theme.Bg;Foreground=theme.Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;HgpDialogTheme.Install(this);
            var root=new Grid{Margin=new Thickness(12)};root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Content=root;
            var body=new Grid();body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(372)});body.ColumnDefinitions.Add(new ColumnDefinition());root.Children.Add(body);
            var left=new StackPanel{Margin=new Thickness(0,0,8,0)};body.Children.Add(new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});heading=new TextBlock{Text=sample==null?HgpText.T("Ký hiệu Block mới","New annotation block"):HgpText.T("Ký hiệu Block mẫu · ","Sample annotation block · ")+sampleName,Foreground=theme.Accent,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};left.Children.Add(heading);
            sttWarning=new TextBlock{Foreground=theme.Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,5),Visibility=Visibility.Collapsed};left.Children.Add(sttWarning);
            var actions=new Grid{Margin=new Thickness(0,0,0,5)};for(int c=0;c<3;c++)actions.ColumnDefinitions.Add(new ColumnDefinition());
            int actionIndex=0;foreach(var action in new[]{2,1,-1}){int selectedAction=action;var button=theme.Button(action==2?HgpText.T("Quét lại","Reselect"):action==1?HgpText.T("Thêm","Add"):HgpText.T("Bỏ","Remove"),false);button.Margin=new Thickness(actionIndex==0?0:4,0,0,0);Grid.SetColumn(button,actionIndex++);actions.Children.Add(button);button.Click+=(sender,args)=>ChangeSelection(selectedAction);}
            left.Children.Add(actions);
            var choose=theme.Button(HgpText.T("Chọn Block mẫu khác","Select another sample block"),false);choose.Margin=new Thickness(0,0,0,5);choose.Click+=(sender,args)=>ChangeSample();left.Children.Add(choose);
            // V101 C93 exposes these shared naming inputs directly in both block modes.
            prefix=Input(config.String("*PREFIXSTR*"));suffix=Input(config.String("*SUFFIXSTR*"));start=Input(config.Number("*STARTNUM*",1).ToString("0",CultureInfo.InvariantCulture));
            prefix.ToolTip=HgpText.T("Nội dung đứng trước số ký hiệu.","Text before the annotation number.");suffix.ToolTip=HgpText.T("Nội dung đứng sau số ký hiệu.","Text after the annotation number.");start.ToolTip=HgpText.T("Số nguyên dương bắt đầu đánh STT và tên ký hiệu.","Positive starting number for STT and annotation names.");
            left.Children.Add(NamingRow(HgpText.T("Tiền tố","Prefix"),prefix));left.Children.Add(NamingRow(HgpText.T("Hậu tố","Suffix"),suffix));left.Children.Add(NamingRow(HgpText.T("STT bắt đầu","Starting number"),start));
                        // V101 uses the same SortK/O settings for TBL and BLK; only BTBL is independent.
            // Labels follow this mode's own columns, and cancel does not persist edits.
            string[] sortNames={HgpText.T("Gần nhất / bỏ qua","Nearest / skip"),HgpText.T("Tên","Name"),HgpText.T("Diện tích","Area"),HgpText.T("Chiều dài","Length"),HgpText.T("Thể tích","Volume"),"CUST1","CUST2","CUST3","CUST4","CUST5"};
            for(int i=0;i<3;i++){
                sorts[i]=theme.Combo(sortNames);int k;sorts[i].SelectedIndex=int.TryParse(config.String("*SORTK"+(i+1)+"*","0"),out k)&&k>=0&&k<sortNames.Length?k:0;
                desc[i]=Check(HgpText.T("Giảm","Desc."),config.String("*SORTO"+(i+1)+"*","0")=="1");
                var sortRow=new Grid();sortRow.ColumnDefinitions.Add(new ColumnDefinition());sortRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(66)});sortRow.Children.Add(sorts[i]);Grid.SetColumn(desc[i],1);sortRow.Children.Add(desc[i]);
                var labeled=new DockPanel{Margin=new Thickness(0,2,0,3)};var sortLabel=new TextBlock{Text=HgpText.T("Sắp xếp ","Sort ")+(i+1),Foreground=theme.Muted,Width=82,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(sortLabel,Dock.Left);labeled.Children.Add(sortLabel);labeled.Children.Add(sortRow);left.Children.Add(labeled);sorts[i].SelectionChanged+=(sender,args)=>Invalidate();
            }
            left.Children.Add(new TextBlock{Text=HgpText.T("Cột ký hiệu và thứ tự xuất bảng","Annotation columns and table output order"),Foreground=theme.Muted,Margin=new Thickness(0,0,0,4)});left.Children.Add(items);
            grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,EnableRowVirtualization=true,EnableColumnVirtualization=true,CanUserAddRows=false,HeadersVisibility=DataGridHeadersVisibility.Column,Background=theme.Card,Foreground=theme.Fg,RowBackground=theme.Bg,AlternatingRowBackground=theme.Card};theme.Table(grid);ScrollViewer.SetHorizontalScrollBarVisibility(grid,ScrollBarVisibility.Auto);Grid.SetColumn(grid,1);body.Children.Add(grid);
            var footer=new Grid{MinHeight=46,Margin=new Thickness(0,6,0,0)};footer.ColumnDefinitions.Add(new ColumnDefinition());foreach(double w in new[]{78,116,108,134})footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w)});Grid.SetRow(footer,1);root.Children.Add(footer);status=new TextBlock{Foreground=theme.Muted,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};HgpDialogTheme.CompactStatus(status);footer.Children.Add(status);
            var cancel=theme.Button(HgpText.T("Hủy","Cancel"),false);cancel.Click+=(s,e)=>Close();Grid.SetColumn(cancel,1);footer.Children.Add(cancel);var preview=theme.Button(HgpText.T("Xem trước","Preview"),false);preview.Margin=new Thickness(4,0,0,0);preview.Click+=(s,e)=>Build();Grid.SetColumn(preview,3);footer.Children.Add(preview);var save=theme.Button(HgpText.T("Lưu & quay lại","Save & return"),false);save.ToolTip=HgpText.T("Lưu cấu hình ký hiệu và quay lại TKT để chỉnh hệ số, chiều cao, kiểu chữ…","Save annotation settings and return to TKT to change scale, heights, text style, etc.");save.Margin=new Thickness(4,0,0,0);save.Click+=(s,e)=>{try{SaveSettings();SavedOnly=true;DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}};Grid.SetColumn(save,2);footer.Children.Add(save);create=theme.Button(HgpText.T("Tạo ký hiệu + bảng","Create annotations + table"),true);create.Margin=new Thickness(4,0,0,0);create.Click+=(s,e)=>{if(Plan==null)return;try{SaveSettings();}catch(Exception ex){status.Text=ex.Message;return;}Confirmed=true;DialogResult=true;};Grid.SetColumn(create,4);footer.Children.Add(create);
            bool sameSample=sample!=null&&string.Equals(config.String("*BLKTEMPLATENAME*"),this.sampleName,StringComparison.OrdinalIgnoreCase);
            if(sample!=null&&!sameSample)LoadSample();else LoadSpecs(config.ReadMode("BLK"));
            if(sample!=null){remap=theme.Button(HgpText.T("Tự nhận TAG từ Block mẫu","Detect TAGs from sample block"),false);remap.Margin=new Thickness(0,5,0,0);remap.Click+=(s,e)=>{LoadSample();Build();};left.Children.Insert(1,remap);}
            var reset=theme.Button(HgpText.T("Mặc định ký hiệu","Reset annotations"),false);reset.Margin=new Thickness(0,0,0,5);reset.Click+=(s,e)=>{if(MessageBox.Show(HgpText.T("Khôi phục riêng ký hiệu Block, dùng Block mới?","Reset block annotations and use a new block?"),"HGP",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)ResetMode();};left.Children.Insert(1,reset);Build();
        }
        void ResetMode(){bool layer=edits.Single(e=>e.Id=="LAYER").Enabled.IsChecked==true;config=config.ResetMode("BLK");sample=null;sampleName="";heading.Text=HgpText.T("Ký hiệu Block mới","New annotation block");if(remap!=null)remap.Visibility=Visibility.Collapsed;LoadSpecs(config.ReadMode("BLK"));edits.Single(e=>e.Id=="LAYER").Enabled.IsChecked=layer;Build();}public void TestResetMode(){ResetMode();}
        void LoadSample(){var mapped=BlockAnnotation.Sample(sample);var byId=mapped.ToDictionary(c=>c.Id);var defaults=TktConfig.Defaults().ReadMode("BLK").ToDictionary(x=>x.Id);var order=TktTable.DefaultSampleOrder(mapped);LoadSpecs(order.Select(id=>{TktColumn c;if(byId.TryGetValue(id,out c))return new TktModeColumn(id,true,c.Header,c.Tag,c.Custom);var d=defaults[id];return new TktModeColumn(id,id=="STT"||id=="LAYER"&&globals.LayerColumnValue,d.Header,id=="STT"?"":d.Tag,d.Value);}).ToArray());}
        void LoadSpecs(IEnumerable<TktModeColumn> specs){edits.Clear();
            foreach(var spec in specs){string id=spec.Id;var e=new Edit{Id=id,Enabled=Check(id,spec.Enabled),Header=Input(spec.Header),Tag=Input(spec.Tag),Value=Input(spec.Value),Panel=new StackPanel{Margin=new Thickness(0,0,0,5)}};edits.Add(e);
                var row=new DockPanel();e.Enabled.Width=72;DockPanel.SetDock(e.Enabled,Dock.Left);row.Children.Add(e.Enabled);foreach(int d in new[]{1,-1}){int delta=d;var move=theme.Button(d==1?"↓":"↑",false);move.Width=30;move.Padding=new Thickness(3,0,3,0);move.Margin=new Thickness(3,0,0,0);move.Height=30;move.Click+=(s,v)=>Move(e,delta);DockPanel.SetDock(move,Dock.Right);row.Children.Add(move);}row.Children.Add(e.Header);e.Panel.Children.Add(row);e.Header.TextChanged+=(sender,args)=>RefreshSortLabels();
                if(id!="LAYER"){e.Tag.IsReadOnly=sample==null&&!id.StartsWith("CUST",StringComparison.Ordinal);if(id=="STT"&&sample!=null)e.Tag.ToolTip=HgpText.T("STT bảng tự đánh số. TAG là tùy chọn nếu muốn ghi STT vào một Attribute có sẵn; không sửa định nghĩa Block.","Table STT is sequential. An existing TAG is optional for writing STT into an attribute; the block definition is not edited.");e.Panel.Children.Add(Row("TAG",e.Tag));if(id.StartsWith("CUST",StringComparison.Ordinal))e.Panel.Children.Add(Row(HgpText.T("Giá trị","Value"),e.Value));}}
            Draw();
        }
        void ChangeSelection(int action){try{SaveSettings(false);SelectionAction=action;DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}}
        void ChangeSample(){try{SaveSettings(false);SampleRequested=true;DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}}
        public void TestChangeSelection(int action){ChangeSelection(action);}public void TestChangeSample(){ChangeSample();}
        void SaveSettings(bool validate=true){int first=ReadStart();if(validate)BlockAnnotation.Validate(edits.Where(e=>e.Enabled.IsChecked==true).Select(e=>new TktColumn(e.Id,e.Header.Text,e.Value.Text,false,e.Tag.Text)),sample);var next=config.WriteMode("BLK",edits.Select(e=>new TktModeColumn(e.Id,e.Enabled.IsChecked==true,e.Header.Text,e.Tag.Text,e.Value.Text)));next.Set("*PREFIXSTR*",prefix.Text);next.Set("*SUFFIXSTR*",suffix.Text);next.Set("*STARTNUM*",first);next.Set("*USEBLOCKATT*","1");next.Set("*USEEXACTBLOCK*",sample==null?"0":"1");next.Set("*BLKTEMPLATENAME*",sample==null?"":sampleName);for(int i=0;i<3;i++){next.Set("*SORTK"+(i+1)+"*",sorts[i].SelectedIndex.ToString(CultureInfo.InvariantCulture));next.Set("*SORTO"+(i+1)+"*",desc[i].IsChecked==true?"1":"0");}SavedConfig=next;config=next;}
        int ReadStart(){int n;if(!int.TryParse(start.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)||n<1)throw new ArgumentException(HgpText.T("STT bắt đầu không hợp lệ.","Invalid starting number."));return n;}
        FrameworkElement NamingRow(string labelText,FrameworkElement value){var p=new DockPanel{Margin=new Thickness(0,2,0,3)};var label=new TextBlock{Text=labelText,Foreground=theme.Muted,Width=116,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(label,Dock.Left);p.Children.Add(label);p.Children.Add(value);return p;}
        public void TestNaming(string pre,string suf,string number){prefix.Text=pre;suffix.Text=suf;start.Text=number;}
        public string[] TestNamingValues(){return new[]{prefix.Text,suffix.Text,start.Text};}
        public bool TestNamingControls{get{return prefix.IsVisible&&suffix.IsVisible&&start.IsVisible&&prefix.ActualHeight>0&&suffix.ActualHeight>0&&start.ActualHeight>0;}}
        FrameworkElement Row(string s,FrameworkElement v){var p=new DockPanel{Margin=new Thickness(72,2,0,0)};var label=new TextBlock{Text=s,Foreground=theme.Muted,Width=52,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(label,Dock.Left);p.Children.Add(label);p.Children.Add(v);return p;}
        TextBox Input(string s){var t=new TextBox{Text=s,Height=30,Padding=new Thickness(5,3,5,3),Background=theme.Field,Foreground=theme.Fg,BorderBrush=theme.BorderLine};t.TextChanged+=(s1,e)=>Invalidate();return t;}
        CheckBox Check(string s,bool on){var c=new CheckBox{Content=s,IsChecked=on,Foreground=theme.Fg,Margin=new Thickness(0,4,0,4)};c.Checked+=(s1,e)=>Invalidate();c.Unchecked+=(s1,e)=>Invalidate();return c;}
        void RefreshSttWarning(){
            if(sttWarning==null)return;
            var stt=edits.FirstOrDefault(e=>e.Id=="STT");
            if(sample==null||stt==null){sttWarning.Visibility=Visibility.Collapsed;return;}
            bool present=sample.Any(a=>string.Equals(a.Tag,stt.Tag.Text,StringComparison.OrdinalIgnoreCase));
            if(stt.Enabled.IsChecked==true&&present){sttWarning.Visibility=Visibility.Collapsed;return;}
            sttWarning.Text=stt.Enabled.IsChecked!=true?HgpText.T("Cột STT đang tắt. Bật cột để đánh số bảng, không cần TAG.","STT column is off. Enable it to number table rows; no TAG required."):HgpText.T("STT bảng vẫn tự đánh số. Không gán STT vào Block nếu chưa chọn TAG có sẵn.","Table STT is still automatic. Block STT is not written unless an existing TAG is mapped.");
            sttWarning.Visibility=Visibility.Visible;
        }
        public bool TestSttWarning{get{return sttWarning.Visibility==Visibility.Visible;}}
        public void TestMapStt(string tag,bool enabled){var e=edits.Single(x=>x.Id=="STT");e.Tag.Text=tag;e.Enabled.IsChecked=enabled;}
        public void TestRemapSample(){if(sample!=null){LoadSample();Build();}}public void TestMoveColumn(string id,int delta){Move(edits.Single(e=>e.Id==id),delta);}public void TestEnable(string id,bool enabled){edits.Single(e=>e.Id==id).Enabled.IsChecked=enabled;}
        void Invalidate(){Plan=null;FieldPlan=null;if(create!=null)create.IsEnabled=false;if(status!=null)status.Text=HgpText.T("Cần xem trước lại","Preview required again");RefreshSttWarning();}
        TktSortKey[] ReadSort(){var keys=new List<TktSortKey>();if(sorts[0].SelectedIndex>0)for(int i=0;i<3;i++)if(sorts[i].SelectedIndex>0)keys.Add(new TktSortKey(sorts[i].SelectedIndex-1,desc[i].IsChecked==true));return keys.ToArray();}
        void RefreshSortLabels(){HgpDialogTheme.SortLabels(sorts,id=>edits.FirstOrDefault(c=>c.Id==id)?.Header.Text);}
        public void TestSetSort(int slot,int key,bool descending){sorts[slot].SelectedIndex=key;desc[slot].IsChecked=descending;}
        public string TestSortLabel(int n){return Convert.ToString(sorts[0].Items[n]);}
        void Draw(){RefreshSortLabels();RefreshSttWarning();items.Children.Clear();foreach(var e in edits)items.Children.Add(e.Panel);Invalidate();}
        void Move(Edit e,int delta){int i=edits.IndexOf(e),j=i+delta;if(j<0||j>=edits.Count)return;edits.RemoveAt(i);edits.Insert(j,e);Draw();}
        public bool Build(){try{
            int first=ReadStart();
            AnnotationColumns=BlockAnnotation.Validate(edits.Where(e=>e.Enabled.IsChecked==true).Select(e=>new TktColumn(e.Id,e.Header.Text,e.Value.Text,false,e.Tag.Text)),sample);
            var cols=BlockAnnotation.TableColumns(AnnotationColumns);var allSort=edits.Select(e=>new TktColumn(e.Id,e.Header.Text,e.Value.Text)).ToArray();Plan=TktTable.Build(source,cols,globals.ScaleValue,first,prefix.Text,suffix.Text,globals.GroupValue,ReadSort(),globals.LinkValue,allSort,globals.LayerPrefixValue);
            FieldPlan=TktTable.Build(source,cols,globals.ScaleValue,first,prefix.Text,suffix.Text,globals.GroupValue,ReadSort(),true,allSort,globals.LayerPrefixValue);
            if(!Plan.RowKeys.SequenceEqual(FieldPlan.RowKeys))throw new InvalidOperationException(HgpText.T("Thứ tự nguồn không khớp.","Source order mismatch."));
            grid.Columns.Clear();for(int i=0;i<Plan.Columns.Length;i++)grid.Columns.Add(new DataGridTextColumn{Header=Plan.Columns[i].Header,Binding=new Binding("["+i+"]"),Width=new DataGridLength(1,DataGridLengthUnitType.Star),MinWidth=Math.Max(84,Math.Min(320,Plan.Columns[i].Header.Length*9+26))});
            var display=Plan.Rows.Select(r=>r.Select(c=>c.Text).ToArray());if(Plan.HasTotal)display=display.Concat(new[]{Plan.Total.Select(c=>c.Text).ToArray()});grid.ItemsSource=display.ToArray();
            status.Text=source.Count(r=>!r.IsText)+HgpText.T(" Block ký hiệu mới · "," new annotation blocks · ")+Plan.Rows.Length+HgpText.T(" dòng bảng."," table rows.");create.IsEnabled=true;return true;
            }catch(Exception ex){Plan=null;FieldPlan=null;grid.Columns.Clear();grid.ItemsSource=null;status.Text=ex.Message;create.IsEnabled=false;return false;}
        }
        public bool TestTableSpacing{get{return grid.MinRowHeight>=24&&HgpDialogTheme.ArrowSpacing(this);}}public bool CanCreate{get{return create.IsEnabled;}}public TktConfig TestSave(){SaveSettings();return SavedConfig;}
    }
}
