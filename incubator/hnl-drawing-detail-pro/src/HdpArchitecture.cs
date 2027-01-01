using System;
using System.Collections.Generic;
using System.Linq;
namespace HNL.HDP
{
    public enum MaterialKind { WallCore,WallPlaster,FloorFinish,FloorScreed,Concrete,CeilingPlaster,CeilingBoard,AirCavity }
    public sealed class MaterialBand
    {
        public readonly Rect Bounds;public readonly MaterialKind Kind;public readonly string Label;
        public MaterialBand(Rect r,MaterialKind kind,string label){Bounds=r;Kind=kind;Label=label;}
    }
    public sealed class ExplicitOpening
    {
        public readonly double CenterMm,BottomMm,TopMm;
        public ExplicitOpening(double center,double bottom,double top){CenterMm=center;BottomMm=bottom;TopMm=top;}
    }
    public sealed class ArchOptions
    {
        public bool Confirmed,AllowUncertain,ThicknessAlongTrace,Wall=true,Floor=true,Ceiling=true,Suspended=true,WallToStructure=true;
        // Sample defaults only; Confirmed must be explicit after user checks.
        public double WallCore=100,PlasterA=15,PlasterB=15,FloorFinish=10,FloorScreed=30,FloorConcrete=150,CeilingPlaster=15,CeilingBoard=12.5,CeilingCavity=250,CeilingConcrete=150;
        public List<ExplicitOpening> Openings=new List<ExplicitOpening>();
    }
    public sealed class ArchResult
    {
        public readonly List<MaterialBand> Bands;
        public readonly List<Rect> OpeningGaps;
        public readonly string[] Legend;
        public readonly double WallTopMm,CavityTopMm,TraceLengthMm,FloorMm,CeilingMm;
        public ArchResult(List<MaterialBand> bands,List<Rect> gaps,string[] legend,double wallTop,double cavityTop,double trace,double floor,double ceil){
            Bands=bands;OpeningGaps=gaps;Legend=legend;WallTopMm=wallTop;CavityTopMm=cavityTop;TraceLengthMm=trace;FloorMm=floor;CeilingMm=ceil;
        }
    }
    public static class ArchPlanner
    {
        static double Check(double v,string name,bool optional=false){
            if(!Rect.Finite(v)||v<0||v>5000||(!optional&&v<0.1))throw new ArgumentException("Kiểm tra chiều dày "+name+" (mm).");
            return v;
        }
        static void Band(List<MaterialBand> result,double l,double b,double r,double t,MaterialKind kind,string label){
            if(r-l<=1e-6||t-b<=1e-6)return;
            result.Add(new MaterialBand(new Rect(l,b,r,t),kind,label));
        }
        static string V(double v){return v.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);}
        public static SectionResult Build(SectionResult section,ArchOptions o,IEnumerable<string> existing){
            if(section==null||o==null||!o.Confirmed)throw new ArgumentException("Xác nhận thông số cấu tạo (giá trị mẫu chưa phải hiện trạng).");
            if(!o.Wall&&!o.Floor&&!o.Ceiling)throw new ArgumentException("Bật ít nhất một nhóm cấu tạo.");
            if(o.Wall&&!o.AllowUncertain&&(section.Marks.Any(x=>x.Touch)||section.Ambiguous>0||section.Unsupported>0))throw new ArgumentException("Có giao điểm chạm/đối tượng chưa hỗ trợ. Kiểm tra hoặc xác nhận riêng trước khi coi giao điểm là tâm tường.");
            if(!o.Wall&&o.Openings.Count>0)throw new ArgumentException("Lỗ mở cần có tường.");
            double wc=o.Wall?Check(o.WallCore,"lõi tường"):0,pa=o.Wall?Check(o.PlasterA,"tô trái",true):0,pb=o.Wall?Check(o.PlasterB,"tô phải",true):0;
            double ff=o.Floor?Check(o.FloorFinish,"hoàn thiện nền",true):0,fs=o.Floor?Check(o.FloorScreed,"láng nền",true):0,fc=o.Floor?Check(o.FloorConcrete,"bê tông sàn"):0;
            double cp=o.Ceiling&&!o.Suspended?Check(o.CeilingPlaster,"tô trần",true):0;
            double cb=o.Ceiling&&o.Suspended?Check(o.CeilingBoard,"tấm trần"):0,cv=o.Ceiling&&o.Suspended?Check(o.CeilingCavity,"khoang trần",true):0;
            double cc=o.Ceiling?Check(o.CeilingConcrete,"bê tông trần"):0;
            double floor=section.FloorMm,ceil=section.CeilingMm,trace=section.LengthMm;
            double soffit=ceil+cp+cb+cv,wallTop=o.WallToStructure&&o.Ceiling?soffit:ceil;
            var walls=new List<Rect>();var projection=new List<double>();var bands=new List<MaterialBand>();var gaps=new List<Rect>();var legend=new List<string>();
            double left=0,right=trace;
            if(o.Wall){
                foreach(var mark in section.Marks.OrderBy(x=>x.Xmm)){
                    if(!o.ThicknessAlongTrace&&(!Rect.Finite(mark.CrossFactor)||mark.CrossFactor<0.1))throw new ArgumentException("Góc cắt tâm tường chưa xác định/gần song song. Kiểm tra nét tâm hoặc chọn chiều dày nhập theo mặt cắt.");
                    double factor=o.ThicknessAlongTrace?1:1/mark.CrossFactor;
                    var wall=new Rect(mark.Xmm-(wc/2+pa)*factor,floor,mark.Xmm+(wc/2+pb)*factor,wallTop);
                    if(walls.Count>0&&walls[walls.Count-1].R>wall.L+1e-6)throw new ArgumentException("Hai tường chồng lấn; kiểm tra tâm tường, chiều dày hoặc nét biên bị chọn nhầm.");
                    walls.Add(wall);projection.Add(factor);left=Math.Min(left,wall.L);right=Math.Max(right,wall.R);
                }
                if(walls.Count==0)throw new ArgumentException("Không có tâm tường đã xác nhận.");
                if(o.Openings.Count>100)throw new ArgumentException("Tối đa 100 lỗ mở khai báo.");
                for(int i=0;i<o.Openings.Count;i++){
                    var op=o.Openings[i];
                    if(!Rect.Finite(op.CenterMm)||!Rect.Finite(op.BottomMm)||!Rect.Finite(op.TopMm)||op.BottomMm<floor||op.TopMm>Math.Min(wallTop,ceil)||op.TopMm<=op.BottomMm)throw new ArgumentException("Lỗ mở phải nằm từ sàn tới trần hoàn thiện, không suy diễn qua khoang trần.");
                    if(section.Marks.Count(x=>Math.Abs(x.Xmm-op.CenterMm)<=0.1)!=1)throw new ArgumentException("Tâm lỗ mở không trùng duy nhất với giao điểm tường (sai quá 0,1 mm).");
                }
                for(int i=0;i<walls.Count;i++){
                    var w=walls[i];double scale=projection[i],pLeft=pa*scale,pRight=pb*scale;double center=w.L+pLeft+wc*scale/2;var openings=o.Openings.Where(x=>Math.Abs(x.CenterMm-center)<=0.1).OrderBy(x=>x.BottomMm).ToArray();
                    double cursor=floor;
                    Action<double,double> draw=(b,t)=>{
                        Band(bands,w.L,b,w.L+pLeft,t,MaterialKind.WallPlaster,"Tô trái "+V(pa));
                        Band(bands,w.L+pLeft,b,w.R-pRight,t,MaterialKind.WallCore,"Lõi tường "+V(wc));
                        Band(bands,w.R-pRight,b,w.R,t,MaterialKind.WallPlaster,"Tô phải "+V(pb));
                    };
                    foreach(var op in openings){
                        if(op.BottomMm<cursor-1e-6)throw new ArgumentException("Các lỗ mở trên cùng tường chồng lấn.");
                        draw(cursor,op.BottomMm);gaps.Add(new Rect(w.L,op.BottomMm,w.R,op.TopMm));cursor=op.TopMm;
                    }draw(cursor,wallTop);
                }
                legend.Add("Tường: lõi "+V(wc)+"; tô trái "+V(pa)+"; tô phải "+V(pb)+" mm ("+(o.ThicknessAlongTrace?"theo mặt cắt":"pháp tuyến, chiếu góc")+")");
            }
            if(o.Floor){
                // Explicit floor assembly between outer bounds of trace and confirmed walls.
                Band(bands,left,floor-ff,right,floor,MaterialKind.FloorFinish,"Hoàn thiện "+V(ff));
                Band(bands,left,floor-ff-fs,right,floor-ff,MaterialKind.FloorScreed,"Láng "+V(fs));
                Band(bands,left,floor-ff-fs-fc,right,floor-ff-fs,MaterialKind.Concrete,"BT sàn "+V(fc));
                legend.Add("Sàn: hoàn thiện "+V(ff)+"; láng "+V(fs)+"; bê tông "+V(fc)+" mm");
            }
            if(o.Ceiling){
                // No overlaps through walls up to the soffit. For a ceiling below structural wall top,
                // split the suspended/finish horizontal bands around each measured wall footprint.
                var runs=new List<double[]>();double cursor=left;
                foreach(var w in walls.Where(x=>x.T>ceil+1e-6)){
                    if(w.L>cursor+1e-6)runs.Add(new[]{cursor,w.L});cursor=Math.Max(cursor,w.R);
                }
                if(cursor<right-1e-6)runs.Add(new[]{cursor,right});
                foreach(var run in runs){
                    if(o.Suspended){
                        Band(bands,run[0],ceil,run[1],ceil+cb,MaterialKind.CeilingBoard,"Tấm trần "+V(cb));
                        Band(bands,run[0],ceil+cb,run[1],soffit,MaterialKind.AirCavity,"Khoang treo "+V(cv));
                    }else Band(bands,run[0],ceil,run[1],soffit,MaterialKind.CeilingPlaster,"Tô trần "+V(cp));
                }
                Band(bands,left,soffit,right,soffit+cc,MaterialKind.Concrete,"BT trần "+V(cc));
                legend.Add(o.Suspended?"Trần treo: tấm "+V(cb)+"; khoang "+V(cv)+"; bê tông "+V(cc)+" mm":"Trần: tô "+V(cp)+"; bê tông "+V(cc)+" mm");
            }
            if(bands.Count==0||bands.Count>3000)throw new ArgumentException("Số lớp cấu tạo không hợp lệ hoặc quá lớn.");
            double bottom=Math.Min(floor,bands.Min(x=>x.Bounds.B)),top=Math.Max(ceil,bands.Max(x=>x.Bounds.T));
            var old=section.PaperPlan.Settings;
            var bounds=new Rect(left,bottom,right,top);
            var p=Planner.Build(bounds,new Options{Code=old.Code,Title=old.Title,Note=old.Note,Section=true,Index=false,Dimensions=true,Slash=old.Slash,Paper=old.Paper,Denominator=old.Denominator,Columns=1,Rows=1,MillimetersPerUnit=1,TopReserveMm=34},existing);
            var model=new ArchResult(bands,gaps,legend.ToArray(),wallTop,soffit,trace,floor,ceil);
            return new SectionResult(section.LengthMm,floor,ceil,section.Reverse,section.Ambiguous,section.Unsupported,section.Marks,p,model);
        }
    }
}