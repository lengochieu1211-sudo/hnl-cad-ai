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
        readonly CheckBox slash,architectural,confirm,allowUncertain,alongTrace,wall,floorOn,ceilingOn,suspended,structure;readonly TextBox wc,pa,pb,ff,fs,fc,cp,cb,cv,cc,openings;readonly Button create;readonly TextBlock status;
        readonly ScrollViewer leftScroll;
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
            architectural=DetailWindow.Check("Mặt cắt cấu tạo đầy đủ",false);left.Children.Add(architectural);
            var advanced=new StackPanel{Margin=new Thickness(0,5,0,0),Visibility=Visibility.Collapsed};left.Children.Add(advanced);
            advanced.Children.Add(new TextBlock{Text="Thông số mẫu (mm) · sửa theo hồ sơ. Sàn/trần theo bao ngoài tường đã xác nhận.",TextWrapping=TextWrapping.Wrap,Foreground=DetailWindow.Muted,FontSize=12});
            wall=DetailWindow.Check("Tường/vách từ tâm đã chọn",true);advanced.Children.Add(wall);
            wc=DetailWindow.Box("100");DetailWindow.Row(advanced,"Lõi tường",wc);pa=DetailWindow.Box("15");DetailWindow.Row(advanced,"Tô trái",pa);pb=DetailWindow.Box("15");DetailWindow.Row(advanced,"Tô phải",pb);
            floorOn=DetailWindow.Check("Cấu tạo sàn",true);advanced.Children.Add(floorOn);ff=DetailWindow.Box("10");DetailWindow.Row(advanced,"Hoàn thiện nền",ff);fs=DetailWindow.Box("30");DetailWindow.Row(advanced,"Láng nền",fs);fc=DetailWindow.Box("150");DetailWindow.Row(advanced,"Bê tông sàn",fc);
            ceilingOn=DetailWindow.Check("Cấu tạo trần",true);advanced.Children.Add(ceilingOn);suspended=DetailWindow.Check("Trần treo",true);advanced.Children.Add(suspended);
            cp=DetailWindow.Box("15");DetailWindow.Row(advanced,"Tô trần",cp);cb=DetailWindow.Box("12.5");DetailWindow.Row(advanced,"Tấm trần",cb);cv=DetailWindow.Box("250");DetailWindow.Row(advanced,"Khoang treo",cv);cc=DetailWindow.Box("150");DetailWindow.Row(advanced,"Bê tông trần",cc);
            structure=DetailWindow.Check("Tường tới trần kết cấu",true);advanced.Children.Add(structure);
            openings=DetailWindow.Box("");DetailWindow.Row(advanced,"Lỗ mở (mm)",openings);openings.ToolTip="mm theo sơ đồ, nhiều lỗ ngăn bằng |. Ví dụ 9000;0;2100";
            alongTrace=DetailWindow.Check("Dày nhập theo mặt cắt (không chiếu góc)",false);advanced.Children.Add(alongTrace);
            allowUncertain=DetailWindow.Check("Đã kiểm tra điểm chạm/bỏ qua",false);advanced.Children.Add(allowUncertain);
            confirm=DetailWindow.Check("Xác nhận tâm tường và cấu tạo",false);advanced.Children.Add(confirm);
            architectural.Checked+=(sender,args)=>{advanced.Visibility=Visibility.Visible;confirm.IsChecked=false;Invalidate();};architectural.Unchecked+=(sender,args)=>{advanced.Visibility=Visibility.Collapsed;Invalidate();};
            Action enable=()=>{foreach(var t in new[]{wc,pa,pb,openings})t.IsEnabled=wall.IsChecked==true;foreach(var t in new[]{ff,fs,fc})t.IsEnabled=floorOn.IsChecked==true;cp.IsEnabled=ceilingOn.IsChecked==true&&suspended.IsChecked!=true;cb.IsEnabled=cv.IsEnabled=ceilingOn.IsChecked==true&&suspended.IsChecked==true;cc.IsEnabled=ceilingOn.IsChecked==true;suspended.IsEnabled=ceilingOn.IsChecked==true;structure.IsEnabled=wall.IsChecked==true&&ceilingOn.IsChecked==true;};
            foreach(var t in new[]{wc,pa,pb,ff,fs,fc,cp,cb,cv,cc,openings})t.TextChanged+=(sender,args)=>{confirm.IsChecked=false;Invalidate();};
            foreach(var chk in new[]{wall,floorOn,ceilingOn,suspended,structure,allowUncertain,alongTrace}){chk.Checked+=(sender,args)=>{enable();confirm.IsChecked=false;Invalidate();};chk.Unchecked+=(sender,args)=>{enable();confirm.IsChecked=false;Invalidate();};}
            confirm.Checked+=(sender,args)=>Invalidate();confirm.Unchecked+=(sender,args)=>Invalidate();enable();
            left.Children.Add(new TextBlock{Text="Không suy diễn tường, cửa, dầm hoặc chi tiết bị che. Cần kiểm tra trước khi sử dụng.",TextWrapping=TextWrapping.Wrap,Foreground=DetailWindow.Muted,Margin=new Thickness(0,8,0,0)});
            leftScroll=new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};var leftCard=DetailWindow.Wrap(leftScroll);area.Children.Add(leftCard);
            var right=new StackPanel{Margin=new Thickness(10)};right.Children.Add(DetailWindow.Heading("Sơ đồ cắt A–A"));right.Children.Add(new TextBlock{Text="Giao tuyến thực + cao độ nhập tay · không phải mặt cắt kết cấu.",Foreground=DetailWindow.Muted,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,0,0,7)});right.Children.Add(diagram);
            status=new TextBlock{Foreground=DetailWindow.Muted,TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,8,0,0)};right.Children.Add(status);
            var rightCard=DetailWindow.Wrap(new ScrollViewer{Content=right,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});Grid.SetColumn(rightCard,2);area.Children.Add(rightCard);
            foreach(var t in new[]{floor,ceiling,den,code,title,note})t.TextChanged+=(s,e)=>{if(architectural.IsChecked==true)confirm.IsChecked=false;Invalidate();};
            units.SelectionChanged+=(s,e)=>{confirm.IsChecked=false;Invalidate();};paper.SelectionChanged+=(s,e)=>Invalidate();slash.Checked+=(s,e)=>Invalidate();slash.Unchecked+=(s,e)=>Invalidate();diagram.SizeChanged+=(s,e)=>Draw();Invalidate();
        }
        void Invalidate(){preview=null;create.IsEnabled=false;diagram.Children.Clear();status.Text="Nhập cao độ và nhấn Xem trước.";status.Foreground=DetailWindow.Muted;}
        public bool Build(){
            Invalidate();try{
                double[] factors={0,1,10,1000,25.4,304.8};
                preview=SectionPlanner.Build(a,b,look,segments,unsupported,factors[units.SelectedIndex],DetailWindow.Number(floor),DetailWindow.Number(ceiling),DetailWindow.Integer(den),3-paper.SelectedIndex,code.Text.Trim(),title.Text.Trim(),note.Text.Trim(),slash.IsChecked==true,existing);
                if(architectural.IsChecked==true){var options=new ArchOptions{Confirmed=confirm.IsChecked==true,AllowUncertain=allowUncertain.IsChecked==true,ThicknessAlongTrace=alongTrace.IsChecked==true,Wall=wall.IsChecked==true,Floor=floorOn.IsChecked==true,Ceiling=ceilingOn.IsChecked==true,Suspended=suspended.IsChecked==true,WallToStructure=structure.IsChecked==true,WallCore=ReadEnabled(wc),PlasterA=ReadEnabled(pa),PlasterB=ReadEnabled(pb),FloorFinish=ReadEnabled(ff),FloorScreed=ReadEnabled(fs),FloorConcrete=ReadEnabled(fc),CeilingPlaster=ReadEnabled(cp),CeilingBoard=ReadEnabled(cb),CeilingCavity=ReadEnabled(cv),CeilingConcrete=ReadEnabled(cc),Openings=wall.IsChecked==true?ReadOpenings(openings.Text):new List<ExplicitOpening>()};preview=ArchPlanner.Build(preview,options,existing);}
                status.Text=string.Format("{0} giao tuyến · {1} đoạn mơ hồ/trùng tuyến · {2} đối tượng không hỗ trợ. {3} · Dài {4:0.##} mm, cao {5:0.##} mm. Chỉ tạo sơ đồ.",preview.Marks.Count,preview.Ambiguous,preview.Unsupported,preview.Reverse?"Nhìn phía phải tuyến, đảo chiều":"Nhìn phía trái tuyến",preview.LengthMm,preview.CeilingMm-preview.FloorMm);
                if(preview.Architecture!=null)status.Text=string.Join(" • ",preview.Architecture.Legend)+" | "+preview.Architecture.OpeningGaps.Count+" lỗ mở khai báo. "+preview.Unsupported+" đối tượng không hỗ trợ.";create.IsEnabled=true;Draw();return true;
            }catch(Exception ex){preview=null;create.IsEnabled=false;diagram.Children.Clear();status.Text=ex.Message;status.Foreground=DetailWindow.Brush("#FCA5A5");return false;}
        }
        static double ReadEnabled(TextBox t){return t.IsEnabled?DetailWindow.Number(t):0;}
        static List<ExplicitOpening> ReadOpenings(string text){var list=new List<ExplicitOpening>();if(string.IsNullOrWhiteSpace(text))return list;foreach(var item in text.Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries)){var a=item.Split(';');double x,y,z;if(a.Length!=3||!double.TryParse(a[0].Trim().Replace(',','.'),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x)||!double.TryParse(a[1].Trim().Replace(',','.'),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out y)||!double.TryParse(a[2].Trim().Replace(',','.'),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out z))throw new ArgumentException("Lỗ mở: tâm;đáy;đỉnh (mm), nhiều lỗ ngăn bằng |.");list.Add(new ExplicitOpening(x,y,z));}return list;}
        void Draw(){
            diagram.Children.Clear();if(preview==null)return;if(preview.Architecture!=null){DrawArchitecture();return;}
            double aw=Math.Max(40,diagram.ActualWidth-64),ah=diagram.Height-70,h=preview.CeilingMm-preview.FloorMm;
            double f=Math.Min(aw/preview.LengthMm,ah/h),w=preview.LengthMm*f,hh=h*f,left=(diagram.ActualWidth-w)/2,top=(diagram.Height-hh)/2;
            AddLine(left,top,left+w,top,DetailWindow.Accent,2);AddLine(left,top+hh,left+w,top+hh,DetailWindow.Accent,2);
            Label(left,top-22,"TRẦN "+preview.CeilingMm.ToString("0.##"));Label(left,top+hh+5,"SÀN "+preview.FloorMm.ToString("0.##"));
            foreach(var mark in preview.Marks){double x=left+mark.Xmm*f;AddLine(x,top,x,top+hh,mark.Touch?DetailWindow.Muted:DetailWindow.Fg,1.4);if(mark.Touch)Label(x,top+4,"•");}
            Label(left,top+hh+25,(preview.Reverse?"B → A":"A → B")+" · "+preview.LengthMm.ToString("0.##")+" mm");
        }
        void DrawArchitecture(){var model=preview.Architecture;var bounds=preview.PaperPlan.Bounds;double f=Math.Min(Math.Max(40,diagram.ActualWidth-50)/bounds.Width,(diagram.Height-45)/bounds.Height),ox=(diagram.ActualWidth-bounds.Width*f)/2,oy=(diagram.Height-bounds.Height*f)/2;Func<double,double> X=x=>ox+(x-bounds.L)*f,Y=y=>oy+(bounds.T-y)*f;
            foreach(var band in model.Bands){var r=band.Bounds;var brush=band.Kind==MaterialKind.Concrete?DetailWindow.Brush("#697c8b"):band.Kind==MaterialKind.WallCore?DetailWindow.Brush("#ad775f"):band.Kind==MaterialKind.AirCavity?Brushes.Transparent:DetailWindow.Brush("#dce5ed");var shape=new Rectangle{Width=Math.Max(0.3,r.Width*f),Height=Math.Max(0.3,r.Height*f),Fill=brush,Stroke=DetailWindow.Muted,StrokeThickness=0.6};Canvas.SetLeft(shape,X(r.L));Canvas.SetTop(shape,Y(r.T));diagram.Children.Add(shape);}
            foreach(var gap in model.OpeningGaps){var t=new Rectangle{Width=gap.Width*f,Height=gap.Height*f,Stroke=DetailWindow.Accent,StrokeDashArray=new DoubleCollection{3,2},StrokeThickness=1.4};Canvas.SetLeft(t,X(gap.L));Canvas.SetTop(t,Y(gap.T));diagram.Children.Add(t);}
            Label(X(0),Y(model.CeilingMm)-14,"TRẦN "+model.CeilingMm.ToString("0.##"));Label(X(0),Y(model.FloorMm)+5,"SÀN "+model.FloorMm.ToString("0.##"));}
        void AddLine(double x,double y,double xx,double yy,Brush brush,double width){diagram.Children.Add(new Line{X1=x,Y1=y,X2=xx,Y2=yy,Stroke=brush,StrokeThickness=width});}
        void Label(double x,double y,string text){var t=new TextBlock{Text=text,Foreground=DetailWindow.Muted,FontSize=11};Canvas.SetLeft(t,x);Canvas.SetTop(t,y);diagram.Children.Add(t);}
        public void TestLevels(string lo,string hi){floor.Text=lo;ceiling.Text=hi;}
        public void TestArchitecture(bool accept){architectural.IsChecked=true;allowUncertain.IsChecked=true;confirm.IsChecked=accept;}
        public void TestOpening(string text){openings.Text=text;}
        public void TestScrollAdvanced(){leftScroll.ScrollToBottom();}
        public bool IsArchitecturePreview{get{return preview!=null&&preview.Architecture!=null;}}
    }
}