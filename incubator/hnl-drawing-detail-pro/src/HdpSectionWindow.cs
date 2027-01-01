using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace HNL.HDP
{
    public sealed class SectionWindow : Window
    {
        readonly P2 a,b,look;readonly TraceSegment[] segments;readonly int unsupported;readonly string[] existing;
        readonly TextBox floor,ceiling,den,code,title,note;readonly ComboBox units,paper;
        readonly CheckBox slash;readonly Button create;readonly TextBlock status;
        readonly Canvas diagram=new Canvas{Height=310,Background=DetailWindow.Bg,ClipToBounds=true};
        SectionResult preview;
        public SectionResult Result{get;private set;}
        public bool CreateArmed{get{return create.IsEnabled;}}
        public SectionResult ApprovedSection(){if(!create.IsEnabled||preview==null)throw new InvalidOperationException("Chưa có mặt cắt được duyệt.");return preview;}
        public SectionWindow(P2 a,P2 b,P2 look,IEnumerable<TraceSegment> segments,int unsupported,int knownUnits,IEnumerable<string> existing)
        {
            this.a=a;this.b=b;this.look=look;this.segments=segments.ToArray();this.unsupported=unsupported;this.existing=existing.ToArray();
            Title=HdpBuildInfo.WindowTitle;Width=940;Height=650;MinWidth=760;MinHeight=480;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Background=DetailWindow.Bg;Foreground=DetailWindow.Fg;FontFamily=new FontFamily("Segoe UI");FontSize=13;UseLayoutRounding=true;
            var root=new DockPanel{LastChildFill=true};Content=new Border{Background=DetailWindow.Bg,Padding=new Thickness(12),Child=root};
            var footer=new DockPanel{LastChildFill=true,Margin=new Thickness(0,12,0,0)};var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            var cancel=DetailWindow.Button("Hủy",false);cancel.Width=95;cancel.Click+=(s,e)=>Close();buttons.Children.Add(cancel);
            var show=DetailWindow.Button("Xem trước",false);show.Width=126;show.Click+=(s,e)=>Build();buttons.Children.Add(show);
            create=DetailWindow.Button("Tạo mặt cắt",true);create.Width=132;create.IsEnabled=false;create.Click+=(s,e)=>{if(preview!=null&&create.IsEnabled){Result=ApprovedSection();DialogResult=true;}};buttons.Children.Add(create);DockPanel.SetDock(buttons,Dock.Right);footer.Children.Add(buttons);
            footer.Children.Add(new TextBlock{Text=HdpBuildInfo.VersionLabel,Foreground=DetailWindow.Muted,FontSize=10,VerticalAlignment=VerticalAlignment.Center});
            DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            var area=new Grid();area.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(310)});area.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});area.ColumnDefinitions.Add(new ColumnDefinition());root.Children.Add(area);
            var left=new StackPanel{Margin=new Thickness(10)};left.Children.Add(DetailWindow.Heading("Quét mặt bằng · mặt cắt A–A"));
            left.Children.Add(new TextBlock{Text="Giao tuyến 2D từ đoạn thẳng được chọn. Cao độ sàn và trần phải nhập.",TextWrapping=TextWrapping.Wrap,Foreground=DetailWindow.Muted,Margin=new Thickness(0,0,0,8)});
            units=DetailWindow.Combo("Chọn đơn vị","mm","cm","m","inch","feet");units.SelectedIndex=knownUnits==4?1:knownUnits==5?2:knownUnits==6?3:knownUnits==1?4:knownUnits==2?5:0;DetailWindow.Row(left,"Đơn vị model",units);
            floor=DetailWindow.Box("");DetailWindow.Row(left,"Cao độ sàn (mm)",floor);
            ceiling=DetailWindow.Box("");DetailWindow.Row(left,"Cao độ trần (mm)",ceiling);
            paper=DetailWindow.Combo("A3 ngang","A2 ngang","A1 ngang","A0 ngang");paper.SelectedIndex=0;DetailWindow.Row(left,"Khổ in",paper);
            den=DetailWindow.Box("50");DetailWindow.Row(left,"Tỷ lệ 1:",den);
            code=DetailWindow.Box("HDP_AA");DetailWindow.Row(left,"Mã layout",code);title=DetailWindow.Box("Mặt cắt sơ đồ A–A");DetailWindow.Row(left,"Tên bản vẽ",title);note=DetailWindow.Box("");DetailWindow.Row(left,"Ghi chú",note);
            slash=DetailWindow.Check("DIM dấu gạch chéo (/)",true);left.Children.Add(slash);
            left.Children.Add(new TextBlock{Text="Không suy diễn tường, cửa, dầm hoặc chi tiết bị che. Cần kiểm tra trước khi sử dụng.",TextWrapping=TextWrapping.Wrap,Foreground=DetailWindow.Muted,Margin=new Thickness(0,8,0,0)});
            var leftCard=DetailWindow.Wrap(new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});area.Children.Add(leftCard);
            var right=new StackPanel{Margin=new Thickness(10)};right.Children.Add(DetailWindow.Heading("Sơ đồ cắt A–A"));right.Children.Add(new TextBlock{Text="Giao tuyến thực + cao độ nhập tay · không phải mặt cắt kết cấu.",Foreground=DetailWindow.Muted,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,7)});right.Children.Add(diagram);
            status=new TextBlock{Foreground=DetailWindow.Muted,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,8,0,0)};right.Children.Add(status);
            var rightCard=DetailWindow.Wrap(new ScrollViewer{Content=right,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});Grid.SetColumn(rightCard,2);area.Children.Add(rightCard);
            foreach(var t in new[]{floor,ceiling,den,code,title,note})t.TextChanged+=(s,e)=>Invalidate();
            units.SelectionChanged+=(s,e)=>Invalidate();paper.SelectionChanged+=(s,e)=>Invalidate();slash.Checked+=(s,e)=>Invalidate();slash.Unchecked+=(s,e)=>Invalidate();diagram.SizeChanged+=(s,e)=>Draw();Invalidate();
        }
        void Invalidate(){preview=null;create.IsEnabled=false;diagram.Children.Clear();status.Text="Nhập cao độ và nhấn Xem trước.";status.Foreground=DetailWindow.Muted;}
        public bool Build(){
            Invalidate();try{
                double[] factors={0,1,10,1000,25.4,304.8};
                preview=SectionPlanner.Build(a,b,look,segments,unsupported,factors[units.SelectedIndex],DetailWindow.Number(floor),DetailWindow.Number(ceiling),DetailWindow.Integer(den),3-paper.SelectedIndex,code.Text.Trim(),title.Text.Trim(),note.Text.Trim(),slash.IsChecked==true,existing);
                status.Text=string.Format("{0} giao tuyến · {1} đoạn mơ hồ/trùng tuyến · {2} đối tượng không hỗ trợ. {3} · Dài {4:0.##} mm, cao {5:0.##} mm. Chỉ tạo sơ đồ.",preview.Marks.Count,preview.Ambiguous,preview.Unsupported,preview.Reverse?"Nhìn phía phải tuyến, đảo chiều":"Nhìn phía trái tuyến",preview.LengthMm,preview.CeilingMm-preview.FloorMm);
                create.IsEnabled=true;Draw();return true;
            }catch(Exception ex){status.Text=ex.Message;status.Foreground=DetailWindow.Brush("#FCA5A5");return false;}
        }
        void Draw(){
            diagram.Children.Clear();if(preview==null)return;
            double aw=Math.Max(40,diagram.ActualWidth-64),ah=diagram.Height-70,h=preview.CeilingMm-preview.FloorMm;
            double f=Math.Min(aw/preview.LengthMm,ah/h),w=preview.LengthMm*f,hh=h*f,left=(diagram.ActualWidth-w)/2,top=(diagram.Height-hh)/2;
            AddLine(left,top,left+w,top,DetailWindow.Accent,2);AddLine(left,top+hh,left+w,top+hh,DetailWindow.Accent,2);
            Label(left,top-22,"TRẦN "+preview.CeilingMm.ToString("0.##"));Label(left,top+hh+5,"SÀN "+preview.FloorMm.ToString("0.##"));
            foreach(var mark in preview.Marks){double x=left+mark.Xmm*f;AddLine(x,top,x,top+hh,mark.Touch?DetailWindow.Muted:DetailWindow.Fg,1.4);if(mark.Touch)Label(x,top+4,"•");}
            Label(left,top+hh+25,(preview.Reverse?"B → A":"A → B")+" · "+preview.LengthMm.ToString("0.##")+" mm");
        }
        void AddLine(double x,double y,double xx,double yy,Brush brush,double width){diagram.Children.Add(new Line{X1=x,Y1=y,X2=xx,Y2=yy,Stroke=brush,StrokeThickness=width});}
        void Label(double x,double y,string text){var t=new TextBlock{Text=text,Foreground=DetailWindow.Muted,FontSize=11};Canvas.SetLeft(t,x);Canvas.SetTop(t,y);diagram.Children.Add(t);}
        public void TestLevels(string lo,string hi){floor.Text=lo;ceiling.Text=hi;}
    }
}