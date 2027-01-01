using System;
using System.Collections.Generic;
using System.Linq;
namespace HNL.HDP
{
    public struct P2
    {
        public readonly double X,Y;
        public P2(double x,double y){if(!Rect.Finite(x)||!Rect.Finite(y)||Math.Abs(x)>1e12||Math.Abs(y)>1e12)throw new ArgumentException("Điểm ngoài phạm vi.");X=x;Y=y;}
        public static P2 operator -(P2 a,P2 b){return new P2(a.X-b.X,a.Y-b.Y);}
        public double Len{get{return Math.Sqrt(X*X+Y*Y);}}
        public static double Cross(P2 a,P2 b){return a.X*b.Y-a.Y*b.X;}
    }
    public sealed class TraceSegment
    {
        public readonly P2 A,B;public readonly string Source;
        public TraceSegment(P2 a,P2 b,string source){A=a;B=b;Source=source??"";}
    }
    public sealed class SectionMark
    {
        public readonly double Xmm,CrossFactor;public readonly bool Touch;public readonly string[] Sources;
        public SectionMark(double x,bool touch,IEnumerable<string> sources,double crossFactor=double.NaN){Xmm=x;Touch=touch;CrossFactor=crossFactor;Sources=sources.Distinct().OrderBy(x=>x).ToArray();}
    }
    public sealed class SectionResult
    {
        public readonly double LengthMm,FloorMm,CeilingMm;
        public readonly bool Reverse;
        public readonly int Ambiguous,Unsupported;
        public readonly List<SectionMark> Marks;
        public readonly Plan PaperPlan;public readonly ArchResult Architecture;
        public SectionResult(double length,double floor,double ceiling,bool reverse,int ambiguous,int unsupported,List<SectionMark> marks,Plan paper,ArchResult architecture=null){LengthMm=length;FloorMm=floor;CeilingMm=ceiling;Reverse=reverse;Ambiguous=ambiguous;Unsupported=unsupported;Marks=marks;PaperPlan=paper;Architecture=architecture;}
    }
    public static class SectionPlanner
    {
        public static SectionResult Build(P2 a,P2 b,P2 look,IEnumerable<TraceSegment> segments,int unsupported,double unit,double floor,double ceiling,int den,int paper,string code,string title,string note,bool slash,IEnumerable<string> existing){
            if(!Rect.Finite(unit)||unit<0.001||unit>10000||!Rect.Finite(floor)||!Rect.Finite(ceiling)||ceiling<=floor||Math.Abs(floor)>1e8||Math.Abs(ceiling)>1e8)throw new ArgumentException("Nhập đơn vị và cao độ sàn/trần hợp lệ (mm).");
            var d=b-a;var length=d.Len;double tol=0.1/unit;
            if(length<=tol||length*unit>1e9)throw new ArgumentException("Tuyến cắt không hợp lệ.");
            double side=P2.Cross(d,look-a)/length;
            if(Math.Abs(side)<=tol)throw new ArgumentException("Chọn phía nhìn không nằm trên tuyến cắt.");
            bool reverse=side<0;var hits=new List<SectionMark>();int ambiguous=0;
            var all=(segments??new TraceSegment[0]).ToArray();if(all.Length>50000)throw new ArgumentException("Quá 50.000 đoạn. Chọn phạm vi nhỏ hơn.");
            foreach(var seg in all){
                var v=seg.B-seg.A;double len=v.Len;if(len<=tol){ambiguous++;continue;}
                var q=seg.A-a;double z=P2.Cross(d,v);
                double parallelTolerance=1e-12*length*len;
                if(Math.Abs(z)<=parallelTolerance){
                    if(Math.Abs(P2.Cross(d,q)/length)<=tol){
                        double t0=(q.X*d.X+q.Y*d.Y)/(length*length);var qb=seg.B-a;
                        double t1=(qb.X*d.X+qb.Y*d.Y)/(length*length);
                        if(Math.Max(t0,t1)>=-tol/length&&Math.Min(t0,t1)<=1+tol/length)ambiguous++;
                    }
                    continue;
                }
                double t=P2.Cross(q,v)/z,u=P2.Cross(q,d)/z;
                if(t<-tol/length||t>1+tol/length||u<-tol/len||u>1+tol/len)continue;
                t=Math.Max(0,Math.Min(1,t));double x=(reverse?1-t:t)*length*unit;
                bool touch=u<=tol/len||u>=1-tol/len||t<=tol/length||t>=1-tol/length;
                hits.Add(new SectionMark(x,touch,new[]{seg.Source},Math.Min(1,Math.Abs(z)/(length*len))));
            }
            var merged=new List<SectionMark>();
            foreach(var h in hits.OrderBy(x=>x.Xmm)){
                if(merged.Count>0&&Math.Abs(h.Xmm-merged[merged.Count-1].Xmm)<=0.1){
                    var prev=merged[merged.Count-1];merged[merged.Count-1]=new SectionMark(prev.Xmm,prev.Touch&&h.Touch,prev.Sources.Concat(h.Sources),Rect.Finite(prev.CrossFactor)&&Rect.Finite(h.CrossFactor)&&Math.Abs(prev.CrossFactor-h.CrossFactor)<1e-5?prev.CrossFactor:double.NaN);
                }else merged.Add(h);
            }
            if(merged.Count==0)throw new ArgumentException("Không tìm thấy giao tuyến hợp lệ. Các đoạn song song/trùng tuyến không được suy diễn.");
            if(merged.Count>300)throw new ArgumentException("Quá 300 giao tuyến. Chọn phạm vi ngắn hơn.");
            // Section is schematic paper-space geometry, never a fabricated wall:
            // x from exact observed trace; z only user-confirmed level values.
            var bounds=new Rect(0,floor,length*unit,ceiling);
            var p=Planner.Build(bounds,new Options{MillimetersPerUnit=1,Denominator=den,Paper=paper,Code=code,Title=title,Note=note,Section=true,Index=false,Columns=1,Rows=1,Dimensions=true,Slash=slash},existing);
            return new SectionResult(length*unit,floor,ceiling,reverse,ambiguous,unsupported,merged,p);
        }
    }
}