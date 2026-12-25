using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.Core.Drafting
{
    /// <summary>Validates measured, visible centerlines only. Never creates an axis
    /// from a profile perimeter, extents, nominal block length or inferred spacing.</summary>
    public static class ExplicitSupportAxisSet
    {
        private const double DuplicateTolerance=0.01;
        private const double ParallelTolerance=1e-7;
        private static bool Finite(double v)=>!double.IsNaN(v)&&!double.IsInfinity(v);
        private static bool Finite(Point2 p)=>Finite(p.X)&&Finite(p.Y);
        private static double Dot(Point2 a,Point2 b)=>a.X*b.X+a.Y*b.Y;
        private static double Cross(Point2 a,Point2 b)=>a.X*b.Y-a.Y*b.X;
        private static InvalidOperationException Invalid(string detail)=>
            new InvalidOperationException("Tim XP Block không xác định an toàn: "+detail);

        public static IReadOnlyList<Segment2> Validate(IEnumerable<Segment2> measured)
        {
            if(measured==null)throw Invalid("không có đường tim thật.");
            var all=measured.Take(10001).ToList();
            if(all.Count==0||all.Count>10000)throw Invalid("không có/ quá nhiều đường tim thật.");
            foreach(var s in all)
                if(!Finite(s.A)||!Finite(s.B)||!Finite(s.Length)||s.Length<=DuplicateTolerance)
                    throw Invalid("đường tim rỗng hoặc không hữu hạn.");
            // Pick a deterministic reference independent of selection enumeration
            // and endpoint reversal (including mirrored dynamic INSERT instances).
            Segment2 Lexical(Segment2 x)=>x.A.X<x.B.X||x.A.X==x.B.X&&x.A.Y<=x.B.Y?x:new Segment2(x.B,x.A);
            var seed=all.Select(Lexical).OrderBy(x=>x.A.X).ThenBy(x=>x.A.Y)
                .ThenBy(x=>x.B.X).ThenBy(x=>x.B.Y).First();
            var origin=seed.A;
            var unit=(seed.B-origin)*(1.0/seed.Length);
            if(Math.Abs(unit.X)>ParallelTolerance?unit.X<0:unit.Y<0)unit=unit*(-1);
            var projected=new List<AxisEntry>(all.Count);
            foreach(var s in all)
            {
                var direction=(s.B-s.A)*(1.0/s.Length);
                if(Math.Abs(Cross(unit,direction))>ParallelTolerance)
                    throw Invalid("nhiều tim không song song; hãy chọn nguồn từng vùng.");
                var reverse=Dot(unit,direction)<0;
                var a=reverse?s.B:s.A;var b=reverse?s.A:s.B;
                var entry=new AxisEntry
                {
                    Axis=new Segment2(a,b),Start=Dot(a-origin,unit),End=Dot(b-origin,unit),
                    LateralA=Cross(unit,a-origin),LateralB=Cross(unit,b-origin)
                };
                if(!Finite(entry.Start)||!Finite(entry.End)||!Finite(entry.LateralA)||!Finite(entry.LateralB)||
                    Math.Abs(entry.LateralA/DuplicateTolerance)>9e15)
                    throw Invalid("tọa độ tương đối quá lớn; chia vùng.");
                projected.Add(entry);
            }
            // Sweep longitudinal start. Only neighboring lateral tolerance buckets
            // can contain a duplicate/overlap. Expired segments cannot intersect
            // any later segment. No pairwise scan of all 10,000 distant XP.
            var buckets=new Dictionary<long,List<AxisEntry>>();
            var accepted=new List<AxisEntry>();
            foreach(var entry in projected.OrderBy(x=>x.Start).ThenBy(x=>x.LateralA)
                .ThenBy(x=>x.End).ThenBy(x=>x.Axis.A.X).ThenBy(x=>x.Axis.A.Y)
                .ThenBy(x=>x.Axis.B.X).ThenBy(x=>x.Axis.B.Y))
            {
                long bucket=(long)Math.Floor(entry.LateralA/DuplicateTolerance);
                bool duplicate=false;
                // +/-2 also covers floating-point rounding on an exact bucket boundary.
                for(long key=bucket-2;key<=bucket+2;key++)
                {
                    if(!buckets.TryGetValue(key,out var live))continue;
                    live.RemoveAll(old=>old.End<entry.Start-DuplicateTolerance);
                    foreach(var old in live)
                    {
                        if(entry.Axis.A.DistanceTo(old.Axis.A)<=DuplicateTolerance&&
                           entry.Axis.B.DistanceTo(old.Axis.B)<=DuplicateTolerance)
                        { duplicate=true;continue; }
                        if(Math.Abs(entry.LateralA-old.LateralA)<=DuplicateTolerance&&
                           Math.Abs(entry.LateralB-old.LateralB)<=DuplicateTolerance&&
                           Math.Min(entry.End,old.End)-Math.Max(entry.Start,old.Start)>DuplicateTolerance)
                            throw Invalid("tim trùng đoạn nhưng khác đầu mút.");
                    }
                }
                if(duplicate)continue;
                if(!buckets.TryGetValue(bucket,out var group))buckets[bucket]=group=new List<AxisEntry>();
                if(group.Count>=512)throw Invalid("quá nhiều tim gần nhau; chia vùng.");
                group.Add(entry);accepted.Add(entry);
            }
            return accepted.OrderBy(x=>x.LateralA).ThenBy(x=>x.Start).Select(x=>x.Axis).ToArray();
        }

        private sealed class AxisEntry
        {
            public Segment2 Axis;
            public double Start,End,LateralA,LateralB;
        }

        public static string Fingerprint(IEnumerable<Segment2> axes)
        {
            string Point(Point2 p)=>p.X.ToString("R",CultureInfo.InvariantCulture)+","+p.Y.ToString("R",CultureInfo.InvariantCulture);
            return string.Join(";",axes.Select(s=>Point(s.A)+":"+Point(s.B)));
        }
    }
}
