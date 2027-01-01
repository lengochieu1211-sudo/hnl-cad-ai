using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Text;
using HNL.HDP;
using Rect=HNL.HDP.Rect;
static class Program
{
    static int checks;
    static void Require(bool b,string text){checks++;if(!b)throw new Exception(text);}
    static void Reject(Action a,string text){bool failed=false;try{a();}catch(ArgumentException){failed=true;}Require(failed,text);}
    [STAThread] static int Main(string[] args)
    {
        var o=new Options{MillimetersPerUnit=1,Code="MB",OverlapMm=800,Denominator=50};
        var rect=new Rect(-5000,-1000,42700,24300);var p=Planner.Build(rect,o,new[]{"MB-00","mb-k01"});
        Require(p.Columns==3&&p.Rows==3&&p.Sheets.Count==10,"sheet capacity and overlap");
        Require(p.Sheets[0].Name=="MB-00-02"&&p.Sheets[1].Name=="MB-K01-02","case-insensitive names");
        Require(p.Sheets.Skip(1).Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==9,"unique");
        foreach(var s in p.Sheets.Skip(1)){
          Require(s.Source.L>=rect.L-1e-7&&s.Source.R<=rect.R+1e-7&&s.Source.B>=rect.B-1e-7&&s.Source.T<=rect.T+1e-7,"inside source");
          Require(Math.Abs(s.PaperViewport.Width*s.Denominator-s.Source.Width)<1e-6,"exact width mm");
          Require(Math.Abs(s.PaperViewport.Height*s.Denominator-s.Source.Height)<1e-6,"exact height mm");
          Require(Math.Abs(s.PaperX(s.Source.L)-s.PaperViewport.L)<1e-6&&Math.Abs(s.PaperY(s.Source.T)-s.PaperViewport.T)<1e-6,"identity transform");
          Require(s.PaperViewport.L>=25-1e-7&&s.PaperViewport.R<=p.PaperWidth-25+1e-7&&s.PaperViewport.B>=62-1e-7&&s.PaperViewport.T<=p.PaperHeight-20+1e-7,"content footprint");
        }
        for(int row=1;row<=p.Rows;row++){
          var r=p.Sheets.Where(s=>s.Row==row).OrderBy(s=>s.Column).ToArray();
          Require(Math.Abs(r.First().Source.L-rect.L)<1e-7&&Math.Abs(r.Last().Source.R-rect.R)<1e-7,"X coverage");
          for(int i=1;i<r.Length;i++)Require(Math.Abs(r[i-1].Source.R-r[i].Source.L-800)<1e-7,"X overlap");
        }
        for(int col=1;col<=p.Columns;col++){
          var r=p.Sheets.Where(s=>s.Column==col).OrderBy(s=>s.Row).ToArray();
          Require(Math.Abs(r.First().Source.T-rect.T)<1e-7&&Math.Abs(r.Last().Source.B-rect.B)<1e-7,"Y coverage");
          for(int i=1;i<r.Length;i++)Require(Math.Abs(r[i].Source.T-r[i-1].Source.B-800)<1e-7,"Y overlap");
        }
        var metric=Planner.Build(new Rect(-5,-1,42.7,24.3),new Options{MillimetersPerUnit=1000,OverlapMm=800,Denominator=50},null);
        Require(metric.Columns==p.Columns&&metric.Rows==p.Rows,"mm/m parity");
        Require(Math.Abs(metric.Sheets[1].PaperViewport.Width-p.Sheets[1].PaperViewport.Width)<1e-6,"m paper geometry");
        var inch=Planner.Build(new Rect(0,0,100,50),new Options{MillimetersPerUnit=25.4,Denominator=20,Section=true},new[]{"HDP-CT01"});
        Require(inch.Sheets[1].ID=="CT01"&&inch.Sheets[1].Name=="HDP-CT01-02","existing section label");
        Require(Math.Abs(inch.Sheets[1].PaperViewport.Width*20-2540)<1e-6,"inch->mm measurement");
        Require(Planner.Build(new Rect(0,0,18500,10750),new Options{MillimetersPerUnit=1,Denominator=50},null).Sheets.Count==2,"exact cap no phantom tiles");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=0},null),"unknown units");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=1,Columns=1},null),"manual undersized grid");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=1,OverlapMm=10750},null),"invalid overlap");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=1,Code="bad/name"},null),"layout name");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=1,Rows=40,Columns=40},null),"max sheets");
        Reject(()=>new Rect(1,2,1,3),"zero area");
        Reject(()=>new Rect(double.NaN,1,3,4),"NaN");
        Require(p.Sheets[0].Index&&p.Sheets[0].Denominator>=o.Denominator,"index scale");
        var random=new Random(731);
        double[] units={1,10,1000,25.4,304.8};
        int[] papers={0,1,2,3}, denoms={20,25,50,100,200};
        for(int test=0;test<250;test++){
            int paper=papers[test%4],denom=denoms[test%5];double unit=units[test%5];
            double w=paper==0?1189:paper==1?841:paper==2?594:420;
            double h=paper==0?841:paper==1?594:paper==2?420:297;
            double maxW=(w-50)*denom/unit,maxH=(h-82)*denom/unit;
            double sourceW=(0.45+random.NextDouble()*3.8)*maxW,sourceH=(0.45+random.NextDouble()*3.8)*maxH;
            double overlap=Math.Min(maxW,maxH)*0.09*random.NextDouble();
            double l=-12000+random.NextDouble()*22000,b=-12000+random.NextDouble()*22000;
            var region=new Rect(l,b,l+sourceW,b+sourceH);
            var plan=Planner.Build(region,new Options{MillimetersPerUnit=unit,Paper=paper,Denominator=denom,OverlapMm=overlap*unit,Slash=test%2==0},null);
            double eps=Math.Max(0.0000001,Math.Max(sourceW,sourceH)*1e-9);
            Require(plan.Sheets.Count==1+plan.Rows*plan.Columns&&plan.Sheets.Count<=101,"property grid/cap");
            Require(plan.Settings.Slash==(test%2==0),"slash flag copied");
            var indexSheet=plan.Sheets[0];
            foreach(var detail in plan.Sheets.Skip(1)){
                Require(detail.Source.L>=region.L-eps&&detail.Source.R<=region.R+eps&&detail.Source.B>=region.B-eps&&detail.Source.T<=region.T+eps,"property source containment");
                Require(Math.Abs(detail.PaperViewport.Width-detail.Source.Width*unit/denom)<1e-6&&Math.Abs(detail.PaperViewport.Height-detail.Source.Height*unit/denom)<1e-6,"property exact physical ratio");
                Require(detail.PaperViewport.L>=25-1e-6&&detail.PaperViewport.R<=w-25+1e-6&&detail.PaperViewport.B>=62-1e-6&&detail.PaperViewport.T<=h-20+1e-6,"property frame and DIM margin");
                Require(indexSheet.PaperX(detail.Source.L)>=indexSheet.PaperViewport.L-1e-6&&indexSheet.PaperX(detail.Source.R)<=indexSheet.PaperViewport.R+1e-6&&indexSheet.PaperY(detail.Source.B)>=indexSheet.PaperViewport.B-1e-6&&indexSheet.PaperY(detail.Source.T)<=indexSheet.PaperViewport.T+1e-6,"property index projection inside");
            }
            for(int row=1;row<=plan.Rows;row++){
                var a=plan.Sheets.Where(x=>x.Row==row).OrderBy(x=>x.Column).ToArray();
                Require(Math.Abs(a[0].Source.L-region.L)<eps&&Math.Abs(a[a.Length-1].Source.R-region.R)<eps,"property full X coverage");
                for(int i=1;i<a.Length;i++)Require(Math.Abs(a[i-1].Source.R-a[i].Source.L-overlap)<eps,"property X seam");
            }
            for(int col=1;col<=plan.Columns;col++){
                var a=plan.Sheets.Where(x=>x.Column==col).OrderBy(x=>x.Row).ToArray();
                Require(Math.Abs(a[0].Source.T-region.T)<eps&&Math.Abs(a[a.Length-1].Source.B-region.B)<eps,"property full Y coverage");
                for(int i=1;i<a.Length;i++)Require(Math.Abs(a[i-1].Source.B-a[i].Source.T+overlap)<eps,"property Y seam");
            }
        }
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=double.PositiveInfinity},null),"nonfinite unit");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=1,OverlapMm=double.NaN},null),"nonfinite overlap");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=1,Denominator=5001},null),"scale limit");
        Reject(()=>Planner.Build(new Rect(0,0,100000000,100000000),new Options{MillimetersPerUnit=1,Denominator=1},null),"tile explosion");
        Reject(()=>Planner.Build(new Rect(0,0,10,10),new Options{MillimetersPerUnit=1,Denominator=5000},null),"too small to print");
        // Rasterize the real WPF window from the same source as the AutoCAD
        // command. This is UI smoke evidence, not AutoCAD runtime evidence.
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};string dest=args.Length>0?args[0]:"evidence";Directory.CreateDirectory(dest);
        var window=new DetailWindow(rect,new[]{"HDP-00","HDP-K01"},4);window.Show();Drain(window);
        Require(window.FooterVisible(),"footer fully visible at initial size");
        Require(window.Title==HdpBuildInfo.WindowTitle&&window.Title.StartsWith("HNL Drawing Detail Pro • "),"HCF identity title");
        Require(!window.HeaderHasLogo,"no logo/header duplicate");
        Require(HdpBuildInfo.BuildText==Environment.GetEnvironmentVariable("HDP_EXPECTED_STAMP"),"embedded build stamp matches CI exact timestamp");
        Require(window.SlashChecked,"slash default");
        window.Width=900;window.Height=600;Drain(window);Require(window.FooterVisible(),"footer fully visible at 900×600");
        Require(!window.CreateArmed,"preview gate before input");
        Require(window.Build()&&window.CreateArmed,"real preview valid");Drain(window);Save(window,Path.Combine(dest,"HDP-plan-preview.png")); Save(window,Path.Combine(dest,"HDP-plan-125dpi.png"),120);SaveNativeWindow(window,Path.Combine(dest,"HDP-native-title.png"));
        Require(window.BuildUsesSlash,"slash persisted in plan");window.TestSlash(false);Require(!window.CreateArmed&&window.Build()&&!window.BuildUsesSlash,"arrow option invalidates and persists");window.TestSlash(true);
        window.TestSetMode(true);Require(!window.CreateArmed,"mode invalidates preview");
        Require(window.Build()&&window.CreateArmed,"section preview");Drain(window);Save(window,Path.Combine(dest,"HDP-section-preview.png"));
        window.TestInvalidScale();Require(!window.CreateArmed&&!window.Build(),"invalid scale gate");Drain(window);Save(window,Path.Combine(dest,"HDP-invalid-input.png"));
        window.Width=760;window.Height=480;Drain(window);Require(window.FooterVisible(),"footer fully visible at minimum size");Save(window,Path.Combine(dest,"HDP-min-window.png"));
        window.Close();app.Shutdown();
        Console.WriteLine("HDP title: "+window.Title);
        Console.WriteLine("HDP build: "+HdpBuildInfo.VersionLabel);
        Console.WriteLine("HDP core + native WPF: "+checks+"/"+checks+" PASS");
        return 0;
    }
    [StructLayout(LayoutKind.Sequential)] struct WinRect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd,out WinRect r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int count);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,uint flags);
    static void SaveNativeWindow(Window w,string file){
        IntPtr hwnd=new WindowInteropHelper(w).Handle;
        var title=new StringBuilder(200);GetWindowText(hwnd,title,title.Capacity);
        Require(title.ToString()==HdpBuildInfo.WindowTitle,"actual HWND title matches embedded build stamp");
        WinRect r;if(!GetWindowRect(hwnd,out r))throw new Exception("Window bounds unavailable");
        using(var bmp=new System.Drawing.Bitmap(r.Right-r.Left,r.Bottom-r.Top))
        using(var g=System.Drawing.Graphics.FromImage(bmp)){
            var hdc=g.GetHdc();bool ok=false;try{ok=PrintWindow(hwnd,hdc,2);}finally{g.ReleaseHdc(hdc);}
            if(!ok){Console.WriteLine("Native title PNG unavailable in runner; HWND title verified.");return;}
            bmp.Save(file,System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void Drain(Window w){w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));}
    static void Save(Window w,string file,double dpi=96){
        var target=(FrameworkElement)w.Content;var bmp=new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth*dpi/96),(int)Math.Ceiling(target.ActualHeight*dpi/96),dpi,dpi,PixelFormats.Pbgra32);
        bmp.Render(target);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(file))enc.Save(f);
    }
}
