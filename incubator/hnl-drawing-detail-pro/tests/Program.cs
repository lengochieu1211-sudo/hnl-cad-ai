using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
        // Rasterize the real WPF window from the same source as the AutoCAD
        // command. This is UI smoke evidence, not AutoCAD runtime evidence.
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};string dest=args.Length>0?args[0]:"evidence";Directory.CreateDirectory(dest);
        var window=new DetailWindow(rect,new[]{"HDP-00","HDP-K01"},4);window.Show();Drain(window);
        Require(window.FooterVisible(),"footer fully visible at initial size");
        window.Width=900;window.Height=600;Drain(window);Require(window.FooterVisible(),"footer fully visible at 900×600");
        Require(!window.CreateArmed,"preview gate before input");
        Require(window.Build()&&window.CreateArmed,"real preview valid");Drain(window);Save(window,Path.Combine(dest,"HDP-plan-preview.png")); Save(window,Path.Combine(dest,"HDP-plan-125dpi.png"),120);
        window.TestSetMode(true);Require(!window.CreateArmed,"mode invalidates preview");
        Require(window.Build()&&window.CreateArmed,"section preview");Drain(window);Save(window,Path.Combine(dest,"HDP-section-preview.png"));
        window.TestInvalidScale();Require(!window.CreateArmed&&!window.Build(),"invalid scale gate");Drain(window);Save(window,Path.Combine(dest,"HDP-invalid-input.png"));
        window.Width=760;window.Height=480;Drain(window);Require(window.FooterVisible(),"footer fully visible at minimum size");Save(window,Path.Combine(dest,"HDP-min-window.png"));
        window.Close();app.Shutdown();
        Console.WriteLine("HDP core + native WPF: "+checks+"/"+checks+" PASS");
        return 0;
    }
    static void Drain(Window w){w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));}
    static void Save(Window w,string file,double dpi=96){
        var target=(FrameworkElement)w.Content;var bmp=new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth*dpi/96),(int)Math.Ceiling(target.ActualHeight*dpi/96),dpi,dpi,PixelFormats.Pbgra32);
        bmp.Render(target);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(file))enc.Save(f);
    }
}
