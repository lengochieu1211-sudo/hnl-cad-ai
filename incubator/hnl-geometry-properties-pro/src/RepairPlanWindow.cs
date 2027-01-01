using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace HNL.HGP {
    public sealed class RepairPlanWindow:Window {
        readonly RepairBatchItem[] rows;readonly ListBox list;readonly TextBox before,after;readonly Button apply;readonly List<CheckBox> checks=new List<CheckBox>();public bool Confirmed{get;private set;}public RepairBatchItem[] Selected{get;private set;}
        public RepairPlanWindow(IEnumerable<RepairBatchItem> items,int skipped,bool mayApply,bool dark=true){
            rows=items.ToArray();var theme=new HgpDialogTheme(dark);Title=BuildInfo.Title;Width=Math.Min(830,SystemParameters.WorkArea.Width-20);Height=Math.Min(560,SystemParameters.WorkArea.Height-20);MinWidth=620;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=theme.Bg;Foreground=theme.Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;HgpDialogTheme.Install(this);
            var root=new Grid{Margin=new Thickness(12)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Content=root;
            root.Children.Add(new TextBlock{Text="CFE · "+rows.Length+" phương án đã chứng minh · "+skipped+" đối tượng chưa có phương án",Foreground=theme.Accent,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
            var body=new Grid();body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(230)});body.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetRow(body,1);root.Children.Add(body);
            list=new ListBox{Background=theme.Field,Foreground=theme.Fg,BorderBrush=theme.BorderLine,Margin=new Thickness(0,0,8,0)};body.Children.Add(list);for(int i=0;i<rows.Length;i++){int index=i;var r=rows[i];var box=new CheckBox{Content="#"+r.Owner+(r.IsTable?" · ô "+(r.Row+1)+":"+(r.Column+1)+"/"+(r.Content+1):"")+" · bỏ "+r.Plan.Removed,IsChecked=true,Foreground=theme.Fg,IsEnabled=mayApply};checks.Add(box);box.GotKeyboardFocus+=(s,e)=>list.SelectedIndex=index;box.Click+=(s,e)=>{list.SelectedIndex=index;RefreshApply(mayApply);};list.Items.Add(box);}
            var codes=new Grid();codes.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});codes.RowDefinitions.Add(new RowDefinition());codes.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});codes.RowDefinitions.Add(new RowDefinition());Grid.SetColumn(codes,1);body.Children.Add(codes);codes.Children.Add(new TextBlock{Text="Field trước sửa",Foreground=theme.Muted,Margin=new Thickness(0,0,0,4)});
            before=new TextBox{Background=theme.Field,Foreground=theme.Fg,BorderBrush=theme.BorderLine,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6)};Grid.SetRow(before,1);codes.Children.Add(before);var lbl=new TextBlock{Text="Field sau sửa",Foreground=theme.Muted,Margin=new Thickness(0,6,0,4)};Grid.SetRow(lbl,2);codes.Children.Add(lbl);
            after=new TextBox{Background=theme.Field,Foreground=theme.Fg,BorderBrush=theme.BorderLine,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6)};Grid.SetRow(after,3);codes.Children.Add(after);
            list.SelectionChanged+=(s,e)=>{int i=list.SelectedIndex;if(i>=0){before.Text=rows[i].Plan.Original;after.Text=rows[i].Plan.Replacement;}};if(rows.Length>0)list.SelectedIndex=0;
            var foot=new DockPanel{Margin=new Thickness(0,8,0,0)};Grid.SetRow(foot,2);root.Children.Add(foot);
            apply=theme.Button("Sửa "+rows.Length+" Field",true);apply.Width=128;apply.IsEnabled=mayApply&&rows.Length>0;apply.Visibility=mayApply?Visibility.Visible:Visibility.Collapsed;apply.Click+=(s,e)=>{if(!apply.IsEnabled)return;Selected=rows.Where((r,i)=>checks[i].IsChecked==true).ToArray();if(Selected.Length==0)return;Confirmed=true;DialogResult=true;};DockPanel.SetDock(apply,Dock.Right);foot.Children.Add(apply);var close=theme.Button("Đóng",false);close.Width=84;close.Margin=new Thickness(4,0,4,0);close.Click+=(s,e)=>Close();DockPanel.SetDock(close,Dock.Right);foot.Children.Add(close);var warning=new TextBlock{Text=mayApply?"Có thể giảm khối lượng":"Chỉ xem trước",Foreground=theme.Muted,VerticalAlignment=VerticalAlignment.Center};HgpDialogTheme.CompactStatus(warning);warning.ToolTip="Bỏ tham chiếu mất có thể giảm khối lượng; hủy toàn bộ nếu xung đột.";apply.ToolTip=warning.ToolTip;foot.Children.Add(warning);
        }
        void RefreshApply(bool mayApply){if(apply==null)return;int n=checks.Count(c=>c.IsChecked==true);apply.Content="Sửa "+n+" Field";apply.IsEnabled=mayApply&&n>0;}
        public void TestSelect(int i,bool on){checks[i].IsChecked=on;RefreshApply(apply.Visibility==Visibility.Visible);}
        public bool TestCanApply{get{return apply.IsEnabled;}}public string TestBefore{get{return before.Text;}}public string TestAfter{get{return after.Text;}}
    }
}
