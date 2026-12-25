using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.Core.Preview
{
    /// <summary>Detect positive-area overlap of sampled ceiling regions (outer minus holes).
    /// Test interior scanlines between all vertices/edge crossings; touching edges and
    /// islands wholly inside holes are valid. Never union or change original geometry.</summary>
    public static class VxtRegionOverlapGuard
    {
        private const double Eps = 1e-8;
        private const double AreaTolerance = .01; // square mm
        private const long MaximumWork = 10000000;

        public static void Validate(IReadOnlyList<Boundary2> boundaries,
            IReadOnlyList<List<Boundary2>> holeGroups)
        {
            if (boundaries == null || boundaries.Count < 2) return;
            var regions = boundaries.Select((b,i) => new Region(b,
                holeGroups != null && i < holeGroups.Count ? holeGroups[i] : null,i))
                .OrderBy(r => r.Bounds.Min.X).ToList();
            long work = 0;
            for (int i=0;i<regions.Count;i++)
                for (int j=i+1;j<regions.Count;j++)
                {
                    var a=regions[i]; var b=regions[j];
                    if (b.Bounds.Min.X >= a.Bounds.Max.X-Eps) break;
                    Charge(ref work,1);
                    if (Math.Min(a.Bounds.Max.Y,b.Bounds.Max.Y)-
                        Math.Max(a.Bounds.Min.Y,b.Bounds.Min.Y)<=Eps) continue;
                    if (Overlaps(a,b,ref work))
                        throw new InvalidOperationException("HCF: Mảng M"+(a.Index+1).ToString("00")+
                            " và M"+(b.Index+1).ToString("00")+" chồng diện tích. Hãy chọn các vùng không trùng, hoặc xử lý từng hệ trần riêng.");
                }
        }

        private sealed class Region
        {
            internal Region(Boundary2 outer,List<Boundary2> holes,int index)
            {
                Outer=outer ?? throw new ArgumentNullException(nameof(outer));
                Holes=(holes ?? new List<Boundary2>()).Where(h=>h!=null).ToList();
                Bounds=outer.GetBounds();
                Index=index;
            }
            internal Boundary2 Outer;
            internal List<Boundary2> Holes;
            internal (Point2 Min, Point2 Max) Bounds;
            internal int Index;
            internal IEnumerable<Boundary2> Loops => new[]{Outer}.Concat(Holes);
        }

        private static bool Overlaps(Region a,Region b,ref long work)
        {
            var min=Math.Max(a.Bounds.Min.Y,b.Bounds.Min.Y);
            var max=Math.Min(a.Bounds.Max.Y,b.Bounds.Max.Y);
            var loops=a.Loops.Concat(b.Loops).ToList();
            var points=loops.SelectMany(l=>l.Vertices).ToList();
            var levels=new List<double>{min,max};
            levels.AddRange(points.Where(p=>p.Y>min && p.Y<max).Select(p=>p.Y));
            // Crossings between segments can change interval ordering even where
            // there is no vertex. Include all loops, including holes.
            var edges=new List<Segment2>();
            foreach(var loop in loops)
                for(int i=0;i<loop.Vertices.Count;i++)
                {
                    var p=loop.Vertices[i];var q=loop.Vertices[(i+1)%loop.Vertices.Count];
                    if(Math.Max(p.Y,q.Y)>min && Math.Min(p.Y,q.Y)<max &&
                        Math.Abs(p.Y-q.Y)>Eps) edges.Add(new Segment2(p,q));
                }
            Charge(ref work,(long)edges.Count*(edges.Count-1)/2);
            for(int i=0;i<edges.Count;i++)
                for(int j=0;j<i;j++)
                {
                    double y;
                    if(CrossingY(edges[i],edges[j],out y) && y>min && y<max)
                        levels.Add(y);
                }
            levels.Sort();
            double area=0;
            var ah=a.Holes.Select(h=>h.Vertices).ToList();
            var bh=b.Holes.Select(h=>h.Vertices).ToList();
            // Reuse actual planner clipping, which subtracts hole union rather
            // than treating an overlapping pair of voids as filled.
            for(int i=1;i<levels.Count;i++)
            {
                var dy=levels[i]-levels[i-1];
                if(dy<=Eps) continue;
                Charge(ref work,points.Count);
                var y=levels[i-1]+dy*.5;
                var sa=PolygonScanline.ClipHorizontal(a.Outer.Vertices,ah,y);
                var sb=PolygonScanline.ClipHorizontal(b.Outer.Vertices,bh,y);
                int ia=0,ib=0;
                double width=0;
                while(ia<sa.Count && ib<sb.Count)
                {
                    var ea=sa[ia];var eb=sb[ib];
                    var lo=Math.Max(ea.A.X,eb.A.X);var hi=Math.Min(ea.B.X,eb.B.X);
                    if(hi-lo>Eps) width+=hi-lo;
                    if(ea.B.X<eb.B.X) ia++;else ib++;
                }
                area+=width*dy;
                if(area>AreaTolerance) return true;
            }
            return false;
        }

        private static bool CrossingY(Segment2 e,Segment2 f,out double y)
        {
            y=0;
            if(Math.Max(e.A.Y,e.B.Y)<Math.Min(f.A.Y,f.B.Y) ||
               Math.Max(f.A.Y,f.B.Y)<Math.Min(e.A.Y,e.B.Y) ||
               Math.Max(e.A.X,e.B.X)<Math.Min(f.A.X,f.B.X) ||
               Math.Max(f.A.X,f.B.X)<Math.Min(e.A.X,e.B.X)) return false;
            var rx=e.B.X-e.A.X;var ry=e.B.Y-e.A.Y;
            var sx=f.B.X-f.A.X;var sy=f.B.Y-f.A.Y;
            var den=rx*sy-ry*sx;
            if(Math.Abs(den)<=Eps) return false; // collinear ordering changes only at vertices
            var qx=f.A.X-e.A.X;var qy=f.A.Y-e.A.Y;
            var t=(qx*sy-qy*sx)/den;var u=(qx*ry-qy*rx)/den;
            if(t<=0 || t>=1 || u<=0 || u>=1) return false;
            y=e.A.Y+t*ry;
            return VxtGridWorkloadGuard.Finite(y);
        }
        private static void Charge(ref long work,long add)
        {
            work+=add;
            if(work>MaximumWork)
                throw new InvalidOperationException("HCF: Kiểm tra vùng chồng quá phức tạp; chia nhóm biên để kiểm tra riêng.");
        }
    }
}
