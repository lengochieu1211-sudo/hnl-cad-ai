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
                Require(Math.Abs(detail.PaperX(detail.Source.X)-detail.PaperViewport.X)<1e-7&&Math.Abs(detail.PaperY(detail.Source.Y)-detail.PaperViewport.Y)<1e-7,"property center exact");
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
        var obs=new ObservedModel(new[]{new ObservedExtent(0,0,0,100)},true,0);
        Require(obs.Classify(new Rect(-1,-1,1,1))==ObservedStatus.IntersectsExtent,"zero-width extent intersects");
        Require(obs.Classify(new Rect(10,10,20,20))==ObservedStatus.VerifiedNoExtent,"verified no extents");
        var incomplete=new ObservedModel(obs.Extents,false,1);
        Require(incomplete.Classify(new Rect(10,10,20,20))==ObservedStatus.Unknown,"unknown extent never empty");
        var filtered=SelectionPlanner.Filter(p,new[]{p.Sheets[1].ID});
        Require(filtered.Sheets.Count==p.Sheets.Count-1&&filtered.Sheets[0].Name==p.Sheets[0].Name&&filtered.Sheets[1].ID==p.Sheets[2].ID,"explicit tile filter stable names/index");
        Require(SelectionPlanner.Filter(p,null).Sheets.Count==p.Sheets.Count,"no automatic omission");
        Reject(()=>SelectionPlanner.Filter(p,p.Sheets.Where(x=>!x.Index).Select(x=>x.ID)),"cannot omit all tiles");
        Reject(()=>SelectionPlanner.Filter(p,new[]{"not-existing"}),"stale tile ID");
        var segs=new[]{
            new TraceSegment(new P2(1000,-100),new P2(1000,100),"L1"),
            new TraceSegment(new P2(1000,-100),new P2(1000,100),"duplicate"),
            new TraceSegment(new P2(3000,0),new P2(3000,100),"endpoint"),
            new TraceSegment(new P2(5000,-100),new P2(5000,100),"L2"),
            new TraceSegment(new P2(4000,0),new P2(4500,0),"collinear"),
            new TraceSegment(new P2(9000,-100),new P2(9000,100),"outside"),
            new TraceSegment(new P2(0,900),new P2(8000,900),"parallel")};
        var sa=new P2(0,0);var sb=new P2(8000,0);var look=new P2(1000,1000);
        var section=SectionPlanner.Build(sa,sb,look,segs,2,1,0,3000,50,3,"HDP_AA","A–A","",true,null);
        Require(section.Marks.Count==3&&section.Ambiguous==1&&section.Unsupported==2,"section valid intersections/unknown counts");
        Require(Math.Abs(section.Marks[0].Xmm-1000)<1e-6&&section.Marks[0].Sources.Length==2&&section.Marks[1].Touch,"dedupe and endpoint marker");
        Require(Math.Abs(section.Marks[2].Xmm-5000)<1e-6&&section.LengthMm==8000&&section.CeilingMm==3000,"exact distance and explicit level");
        Require(!section.Reverse&&section.PaperPlan.Sheets.Count==1&&Math.Abs(section.PaperPlan.Sheets[0].PaperViewport.Width-160)<1e-6,"single scaled paper section");
        var rev=SectionPlanner.Build(sa,sb,new P2(1000,-1000),segs,0,1,0,3000,50,3,"HDP_AA","A–A","",false,null);
        Require(rev.Reverse&&Math.Abs(rev.Marks[0].Xmm-3000)<1e-6&&Math.Abs(rev.Marks[2].Xmm-7000)<1e-6&&!rev.PaperPlan.Settings.Slash,"reverse look direction");
        Reject(()=>SectionPlanner.Build(sa,sb,new P2(1000,0),segs,0,1,0,3000,50,3,"A","A","",true,null),"look on trace");
        Reject(()=>SectionPlanner.Build(sa,sb,look,segs,0,1,3000,0,50,3,"A","A","",true,null),"invalid levels");
        Reject(()=>SectionPlanner.Build(sa,sb,look,new TraceSegment[0],0,1,0,3000,50,3,"A","A","",true,null),"no crossings");
        Reject(()=>SectionPlanner.Build(sa,sb,look,segs,0,1,0,3000,1,3,"A","A","",true,null),"section not fit");
        for(int i=0;i<100;i++){
            double angle=i*0.173,ux=Math.Cos(angle),uy=Math.Sin(angle),nx=-uy,ny=ux,unit=units[i%5],len=8000/unit;
            double ox=123.45,oy=-987.65;var ra=new P2(ox,oy);var rb=new P2(ox+ux*len,oy+uy*len);var rl=new P2(ox+nx*20/unit,oy+ny*20/unit);
            var generated=new List<TraceSegment>();
            foreach(double pos in new[]{1250.5,3600.1,7750.9}){
                double cx=ox+ux*pos/unit,cy=oy+uy*pos/unit;
                generated.Add(new TraceSegment(new P2(cx-nx*100/unit,cy-ny*100/unit),new P2(cx+nx*100/unit,cy+ny*100/unit),pos.ToString()));
            }
            var rr=SectionPlanner.Build(ra,rb,rl,generated,0,unit,-100,2800,50,3,"A","A","",true,null);
            Require(rr.Marks.Count==3&&Math.Abs(rr.Marks[0].Xmm-1250.5)<1e-5&&Math.Abs(rr.Marks[1].Xmm-3600.1)<1e-5&&Math.Abs(rr.Marks[2].Xmm-7750.9)<1e-5,"rotated trace and unit intersections");
            Require(Math.Abs(rr.LengthMm-8000)<1e-5&&rr.FloorMm==-100&&rr.CeilingMm==2800,"rotated trace explicit levels");
        }
        Reject(()=>ArchPlanner.Build(section,new ArchOptions(),null),"unconfirmed sample assembly");
        Reject(()=>ArchPlanner.Build(section,new ArchOptions{Confirmed=true},null),"uncertain crossings not confirmed");
        var ao=new ArchOptions{Confirmed=true,AllowUncertain=true};
        ao.Openings.Add(new ExplicitOpening(3000,0,2100));
        var arch=ArchPlanner.Build(section,ao,null);
        Require(arch.Architecture!=null&&arch.Architecture.Legend.Length==3,"full architectural groups");
        var ab=arch.Architecture.Bands;
        Require(ab.Any(x=>x.Kind==MaterialKind.WallCore)&&ab.Any(x=>x.Kind==MaterialKind.WallPlaster)&&ab.Any(x=>x.Kind==MaterialKind.FloorFinish)&&ab.Any(x=>x.Kind==MaterialKind.FloorScreed)&&ab.Any(x=>x.Kind==MaterialKind.Concrete)&&ab.Any(x=>x.Kind==MaterialKind.CeilingBoard)&&ab.Any(x=>x.Kind==MaterialKind.AirCavity),"all explicit material strata");
        Require(arch.Architecture.OpeningGaps.Count==1&&arch.Architecture.OpeningGaps[0].B==0&&arch.Architecture.OpeningGaps[0].T==2100,"explicit opening exact heights");
        Require(arch.PaperPlan.Bounds.B==-190&&arch.PaperPlan.Bounds.T==3412.5,"actual floor and ceiling envelope");
        Require(arch.PaperPlan.Settings.TopReserveMm==34&&arch.PaperPlan.Sheets[0].PaperViewport.T<=arch.PaperPlan.PaperHeight-34+1e-6,"architecture legend reserve and copied options");
        Require(p.Settings.TopReserveMm==20,"ordinary plan unchanged reserve");
        Reject(()=>Planner.Build(rect,new Options{MillimetersPerUnit=1,TopReserveMm=80},null),"invalid top reserve");
        foreach(var band in ab){
            Require(band.Bounds.L>=arch.PaperPlan.Bounds.L&&band.Bounds.R<=arch.PaperPlan.Bounds.R&&band.Bounds.B>=arch.PaperPlan.Bounds.B&&band.Bounds.T<=arch.PaperPlan.Bounds.T,"material inside paper source");
            foreach(var gap in arch.Architecture.OpeningGaps)Require(Math.Min(band.Bounds.R,gap.R)<=Math.Max(band.Bounds.L,gap.L)+1e-6||Math.Min(band.Bounds.T,gap.T)<=Math.Max(band.Bounds.B,gap.B)+1e-6,"opening void not filled");
        }
        for(int i=0;i<ab.Count;i++)for(int j=i+1;j<ab.Count;j++)Require(Math.Min(ab[i].Bounds.R,ab[j].Bounds.R)<=Math.Max(ab[i].Bounds.L,ab[j].Bounds.L)+1e-6||Math.Min(ab[i].Bounds.T,ab[j].Bounds.T)<=Math.Max(ab[i].Bounds.B,ab[j].Bounds.B)+1e-6,"no overlapping material interiors");
        var solid=ArchPlanner.Build(section,new ArchOptions{Confirmed=true,AllowUncertain=true,Suspended=false},null);
        Require(solid.Architecture.Bands.Any(x=>x.Kind==MaterialKind.CeilingPlaster)&&!solid.Architecture.Bands.Any(x=>x.Kind==MaterialKind.AirCavity),"solid ceiling plaster no suspended void");
        var badOpen=new ArchOptions{Confirmed=true,AllowUncertain=true};badOpen.Openings.Add(new ExplicitOpening(3100,0,2100));
        Reject(()=>ArchPlanner.Build(section,badOpen,null),"opening wrong center");
        var above=new ArchOptions{Confirmed=true,AllowUncertain=true};above.Openings.Add(new ExplicitOpening(3000,0,3200));Reject(()=>ArchPlanner.Build(section,above,null),"opening in cavity rejected");
        var wallOverlap=new ArchOptions{Confirmed=true,AllowUncertain=true,WallCore=3000};Reject(()=>ArchPlanner.Build(section,wallOverlap,null),"overlapping confirmed walls rejected");
        Reject(()=>ArchPlanner.Build(section,new ArchOptions{Confirmed=true,AllowUncertain=true,WallCore=double.NaN},null),"invalid thickness");
        var oblique=SectionPlanner.Build(new P2(0,0),new P2(8000,0),new P2(0,1000),new[]{new TraceSegment(new P2(3000,-1000),new P2(5000,1000),"oblique")},0,1,0,3000,50,3,"OBS","A–A","",true,null);
        Require(Math.Abs(oblique.Marks[0].CrossFactor-Math.Sqrt(0.5))<1e-9,"known oblique angle");
        var obArch=ArchPlanner.Build(oblique,new ArchOptions{Confirmed=true},null);
        Require(Math.Abs(obArch.Architecture.Bands.First(x=>x.Kind==MaterialKind.WallCore).Bounds.Width-100*Math.Sqrt(2))<1e-6,"correct oblique projected core");
        Require(Math.Abs(obArch.Architecture.Bands.First(x=>x.Kind==MaterialKind.WallPlaster).Bounds.Width-15*Math.Sqrt(2))<1e-6,"correct oblique projected plaster");
        var measured=ArchPlanner.Build(oblique,new ArchOptions{Confirmed=true,ThicknessAlongTrace=true},null);
        Require(Math.Abs(measured.Architecture.Bands.First(x=>x.Kind==MaterialKind.WallCore).Bounds.Width-100)<1e-6,"explicit measured cut width");
        var ambiguousAngle=SectionPlanner.Build(new P2(0,0),new P2(8000,0),new P2(0,1000),new[]{new TraceSegment(new P2(3000,-1000),new P2(5000,1000),"a"),new TraceSegment(new P2(4000,-1000),new P2(4000,1000),"b")},0,1,0,3000,50,3,"ANG","A–A","",true,null);
        Require(double.IsNaN(ambiguousAngle.Marks[0].CrossFactor),"merged angle ambiguity");
        Reject(()=>ArchPlanner.Build(ambiguousAngle,new ArchOptions{Confirmed=true},null),"ambiguous projection rejects");
        Require(ArchPlanner.Build(ambiguousAngle,new ArchOptions{Confirmed=true,ThicknessAlongTrace=true},null).Architecture!=null,"explicit measured fallback");
        var parallel=SectionPlanner.Build(new P2(0,0),new P2(8000,0),new P2(0,1000),new[]{new TraceSegment(new P2(1000,-10),new P2(7000,10),"almost parallel")},0,1,0,3000,50,3,"PAR","A–A","",true,null);
        Reject(()=>ArchPlanner.Build(parallel,new ArchOptions{Confirmed=true},null),"near parallel projection bounded");
        // Rasterize the real WPF window from the same source as the AutoCAD
        // command. This is UI smoke evidence, not AutoCAD runtime evidence.
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};string dest=args.Length>0?args[0]:"evidence";Directory.CreateDirectory(dest);
        Require(HdpFixtureSvg.Save(dest)==4,"fixture generated from real planner: 4 tiles, trace gap");
        var window=new DetailWindow(rect,new[]{"HDP-00","HDP-K01"},4);window.Show();Drain(window);
        Require(window.FooterVisible(),"footer fully visible at initial size");
        Require(window.Title==HdpBuildInfo.WindowTitle&&window.Title.StartsWith("HNL Drawing Detail Pro • "),"HCF identity title");
        Require(!window.HeaderHasLogo,"no logo/header duplicate");
        Require(HdpBuildInfo.BuildText==Environment.GetEnvironmentVariable("HDP_EXPECTED_STAMP"),"embedded build stamp matches CI exact timestamp");
        Require(window.SlashChecked,"slash default");
        window.Width=900;window.Height=600;Drain(window);Require(window.FooterVisible(),"footer fully visible at 900×600");
        Require(!window.CreateArmed,"preview gate before input");
        Require(window.Build()&&window.CreateArmed,"real preview valid");Drain(window);Require(window.PreviewGeometryValid&&window.PreviewTileCount==window.IncludedCount,"preview canvas valid");Save(window,Path.Combine(dest,"HDP-plan-preview.png")); Save(window,Path.Combine(dest,"HDP-plan-125dpi.png"),120);SaveNativeWindow(window,Path.Combine(dest,"HDP-native-title.png"));
        Require(window.BuildUsesSlash,"slash persisted in plan");int initialCount=window.IncludedCount;window.TestToggleFirst(false);Drain(window);Require(window.CreateArmed&&window.IncludedCount==initialCount-1&&window.PreviewGeometryValid&&window.PreviewTileCount==initialCount,"explicit one tile uncheck retains canvas");Require(window.ApprovedPlan().Sheets.Count==initialCount&&window.ApprovedPlan().Sheets.All(x=>x.ID!="K01"),"Create plan omits exactly unchecked cell and keeps index");Save(window,Path.Combine(dest,"HDP-explicit-tile-uncheck.png"));window.TestToggleAll(false);Drain(window);Require(!window.CreateArmed&&window.IncludedCount==0&&window.PreviewGeometryValid&&window.PreviewTileCount==initialCount,"all tiles uncheck gates Create with muted canvas");Save(window,Path.Combine(dest,"HDP-all-tiles-unchecked.png"));window.TestToggleAll(true);Drain(window);Require(window.CreateArmed&&window.IncludedCount==initialCount&&window.PreviewGeometryValid,"restore all");window.TestSlash(false);Require(!window.CreateArmed&&window.Build()&&!window.BuildUsesSlash,"arrow option invalidates and persists");window.TestSlash(true);
        window.TestSetMode(true);Require(!window.CreateArmed,"mode invalidates preview");
        Require(window.Build()&&window.CreateArmed,"section preview");Drain(window);Save(window,Path.Combine(dest,"HDP-section-preview.png"));
        window.TestInvalidScale();Require(!window.CreateArmed&&!window.Build(),"invalid scale gate");Drain(window);Require(window.PreviewGeometryValid&&window.PreviewTileCount==0,"invalid plan clears canvas and gates create");Save(window,Path.Combine(dest,"HDP-invalid-input.png"));
        window.Width=760;window.Height=480;Drain(window);Require(window.FooterVisible(),"footer fully visible at minimum size");Save(window,Path.Combine(dest,"HDP-min-window.png"));
        window.Close();
        var sw=new SectionWindow(sa,sb,look,segs,2,4,new string[0]);sw.Show();Drain(sw);Require(!sw.CreateArmed&&!sw.Build(),"section requires explicit levels");sw.TestLevels("0","3000");Require(sw.Build()&&sw.CreateArmed,"section native preview");Require(sw.ApprovedSection().Marks.Count==3&&sw.ApprovedSection().PaperPlan.Sheets.Count==1,"Create section uses approved exact result");Drain(sw);Save(sw,Path.Combine(dest,"HDP-section-from-plan.png"));SaveNativeWindow(sw,Path.Combine(dest,"HDP-section-native-title.png"));sw.TestArchitecture(false);Require(!sw.Build()&&!sw.CreateArmed,"architecture requires confirmation");sw.TestOpening("3000;0;2100");sw.TestArchitecture(true);Require(sw.Build()&&sw.IsArchitecturePreview&&sw.CreateArmed,"architectural preview accepted");Drain(sw);Save(sw,Path.Combine(dest,"HDP-architectural-preview.png"));SaveNativeWindow(sw,Path.Combine(dest,"HDP-architectural-native.png"));sw.TestScrollAdvanced();Drain(sw);Save(sw,Path.Combine(dest,"HDP-architectural-options.png"));sw.TestLevels("0","");Require(!sw.CreateArmed,"section stale input gate");sw.Close();app.Shutdown();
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
