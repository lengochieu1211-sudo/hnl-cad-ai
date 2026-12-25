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
            var origin=all[0].A;
            var unit=(all[0].B-origin)*(1.0/all[0].Length);
            // Canonical orientation is deterministic, regardless of endpoint order/mirror.
            if(Math.Abs(unit.X)>ParallelTolerance?unit.X<0:unit.Y<0)unit=unit*(-1);
            var accepted=new List<Segment2>();
            foreach(var s in all)
            {
                var direction=(s.B-s.A)*(1.0/s.Length);
                if(Math.Abs(Cross(unit,direction))>ParallelTolerance)
                    throw Invalid("nhiều tim không song song; hãy chọn nguồn từng vùng.");
                var reverse=Dot(unit,direction)<0;
                var a=reverse?s.B:s.A;var b=reverse?s.A:s.B;
                var start=Dot(a-origin,unit);var end=Dot(b-origin,unit);
                bool duplicate=false;
                foreach(var old in accepted)
                {
                    if(a.DistanceTo(old.A)<=DuplicateTolerance&&b.DistanceTo(old.B)<=DuplicateTolerance)
                    { duplicate=true;break; }
                    if(Math.Abs(Cross(unit,a-old.A))<=DuplicateTolerance &&
                       Math.Abs(Cross(unit,b-old.B))<=DuplicateTolerance)
                    {
                        var otherStart=Dot(old.A-origin,unit);var otherEnd=Dot(old.B-origin,unit);
                        // Two overlapping but nonidentical measured axes are ambiguous.
                        // Never extend, merge, choose the longer line or fill an opening.
                        if(Math.Min(end,otherEnd)-Math.Max(start,otherStart)>DuplicateTolerance)
                            throw Invalid("tim trùng đoạn nhưng khác đầu mút.");
                    }
                }
                if(!duplicate)accepted.Add(new Segment2(a,b));
            }
            return accepted.OrderBy(s=>Cross(unit,s.A-origin))
                .ThenBy(s=>Dot(s.A-origin,unit)).ToArray();
        }

        public static string Fingerprint(IEnumerable<Segment2> axes)
        {
            string Point(Point2 p)=>p.X.ToString("R",CultureInfo.InvariantCulture)+","+p.Y.ToString("R",CultureInfo.InvariantCulture);
            return string.Join(";",axes.Select(s=>Point(s.A)+":"+Point(s.B)));
        }
    }
}
