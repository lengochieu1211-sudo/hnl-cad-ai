using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HNL.HGP;
using Geometry=HNL.HGP.Geometry;
static class Program {
    static int checks;
    static void Require(bool ok,string text){checks++;if(!ok)throw new Exception(text);}
    static void Reject(Action a,string text){bool fail=false;try{a();}catch(Exception){fail=true;}Require(fail,text);}
    [STAThread] static int Main(string[] args){
        var rows=new[]{new MeasureRow("A","LWPOLYLINE",12000000,14000,null,true),new MeasureRow("B","CIRCLE",Math.PI*1000000,Math.PI*2000,null,true),new MeasureRow("C","3DSOLID",null,null,1000000000,true),new MeasureRow("D","TEXT",null,null,null,true),new MeasureRow("E","INVALID",null,null,null,false),new MeasureRow("A","LWPOLYLINE",12000000,14000,null,true)};
        var z=Geometry.Calculate(rows,0.001);Require(z.Count==4&&z.WithoutNumbers==1&&z.Skipped==1,"selection/filter/dedupe");Require(Math.Abs(z.S-(12+Math.PI))<1e-10&&Math.Abs(z.L-(14+2*Math.PI))<1e-10&&Math.Abs(z.V-1)<1e-10,"TKT geometry unit powers");
        for(int i=1;i<=100;i++){double k=i*0.001;var v=Geometry.Calculate(rows,k);Require(Math.Abs(v.S-(12000000+Math.PI*1000000)*k*k)<1e-5&&Math.Abs(v.L-(14000+Math.PI*2000)*k)<1e-5&&Math.Abs(v.V-1000000000*k*k*k)<1e-5,"no intermediate rounding");}
        Require(Geometry.ParseScale("0,001")==0.001&&Geometry.ParseScale("1e-9")==1e-9,"scale formats");Reject(()=>Geometry.ParseScale("1,234.5"),"ambiguous");Reject(()=>Geometry.ParseScale("0"),"zero");Reject(()=>Geometry.ParseScale("Infinity"),"nonfinite");
        var source=Encoding.UTF8.GetBytes(";; synthetic fixture only\r\n(defun c:TKT ( / ) (princ \"fixture\"))\r\n");
        var expected=Payload.Sha(source);var transformed=Encoding.UTF8.GetString(Payload.Transform(source,expected));
        Require(!transformed.Contains("(defun c:TKT (")&&transformed.Contains(Payload.NewDeclaration)&&transformed.Contains(Payload.Entry)&&transformed.EndsWith(Payload.Scope),"exact fixture namespace transform");
        Reject(()=>Payload.Transform(source,Payload.OriginalSha),"wrong original hash");Reject(()=>Payload.Transform(Encoding.UTF8.GetBytes("wrong"),Payload.Sha(Encoding.UTF8.GetBytes("wrong"))),"missing entry");
        var twice=Encoding.UTF8.GetBytes("(defun c:TKT ( / ) nil)(defun c:TKT ( / ) nil)");Reject(()=>Payload.Transform(twice,Payload.Sha(twice)),"ambiguous entry");
        Require(Payload.Modules.Length==5&&Payload.Modules.SelectMany(m=>m.Commands).Distinct().Count()==18,"all original routes retained");
        foreach(var module in Payload.Modules)foreach(var cmd in module.Commands){Require(Payload.Resolve(cmd)==module&&module.Call(cmd).Length>0,"route and namespace");}
        Reject(()=>Payload.VerifyInstalled(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()),"OFT"),"missing module payload refused");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var dest=args.Length>0?args[0]:"evidence";Directory.CreateDirectory(dest);
        var w=new HgpWindow(rows,0.001,true,"");w.Show();Drain(w);Require(w.Title==BuildInfo.Title&&BuildInfo.Stamp==Environment.GetEnvironmentVariable("HGP_EXPECTED_STAMP"),"build title");Require(w.Current!=null&&w.LegacyEnabled,"native preview valid");Save(w,Path.Combine(dest,"HGP-native-totals.png"));Require(!w.TestAreaLabel.EndsWith("m²"),"do not guess drawing units");w.TestUnits(true);Drain(w);Require(w.TestAreaLabel.EndsWith("m²"),"explicit mm units");SaveNativeWindow(w,Path.Combine(dest,"HGP-native-window.png"));w.TestScrollEnd();Drain(w);Save(w,Path.Combine(dest,"HGP-native-extension-groups.png"));SaveNativeWindow(w,Path.Combine(dest,"HGP-native-extension-window.png"));
        w.TestToggleSettings();Drain(w);Require(w.TestSettingsOpen&&w.TestRailVisible(),"settings and HCF 34 rail reachable");SaveNativeWindow(w,Path.Combine(dest,"HGP-settings-dark.png"));w.TestTheme(false);Drain(w);SaveNativeWindow(w,Path.Combine(dest,"HGP-settings-light.png"));w.TestPrecision(2);Drain(w);Require(w.TestAreaLabel.Contains("15.14 m²"),"precision changes without changing geometry");w.TestPrecision(4);w.TestTheme(true);w.TestToggleSettings();Drain(w);Require(!w.TestSettingsOpen&&w.Current!=null,"settings retained");w.Width=540;w.Height=420;Drain(w);Require(w.TestRailVisible(),"rail visible at minimum");SaveNativeWindow(w,Path.Combine(dest,"HGP-compact-window.png"));w.Width=620;w.Height=710;w.TestScale("0");Drain(w);Require(w.Current==null&&!w.LegacyEnabled,"invalid scale gates");Save(w,Path.Combine(dest,"HGP-invalid-scale.png"));w.Close();
        var missing=new HgpWindow(rows,0.001,false,"Thiếu dữ liệu V101 đã xác minh.");missing.Show();Drain(missing);Require(!missing.LegacyEnabled&&missing.Current!=null,"missing payload gates original but native totals usable");Save(missing,Path.Combine(dest,"HGP-payload-missing.png"));missing.Close();app.Shutdown();
        Console.WriteLine("HGP core + native WPF "+checks+"/"+checks+" PASS");Console.WriteLine(BuildInfo.Title);return 0;
    }
    [StructLayout(LayoutKind.Sequential)] struct WinRect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd,out WinRect r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int count);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,uint flags);
    static void SaveNativeWindow(Window w,string file){
        IntPtr hwnd=new WindowInteropHelper(w).Handle;var title=new StringBuilder(200);GetWindowText(hwnd,title,title.Capacity);
        Require(title.ToString()==BuildInfo.Title,"HWND native title");
        WinRect r;if(!GetWindowRect(hwnd,out r))throw new Exception("Window bounds unavailable");
        using(var bmp=new System.Drawing.Bitmap(r.Right-r.Left,r.Bottom-r.Top))
        using(var g=System.Drawing.Graphics.FromImage(bmp)){var hdc=g.GetHdc();bool ok=false;try{ok=PrintWindow(hwnd,hdc,2);}finally{g.ReleaseHdc(hdc);}if(ok)bmp.Save(file,System.Drawing.Imaging.ImageFormat.Png);}
    }
    static void Drain(Window w){w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));}
    static void Save(Window w,string file){var target=(FrameworkElement)w.Content;var bmp=new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth),(int)Math.Ceiling(target.ActualHeight),96,96,PixelFormats.Pbgra32);bmp.Render(target);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(file))enc.Save(f);}
}