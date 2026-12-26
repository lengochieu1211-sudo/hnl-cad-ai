using System;
using System.Collections.Generic;

namespace HNL.VXT.Core.Geometry
{
    /// <summary>Conservative footprint containment against a sampled room outline and its voids.</summary>
    public static class VxtMemberFootprintSafety
    {
        private const double Eps = 1e-7;

        public static bool IsContained(Boundary2 footprint, Boundary2 outer, IReadOnlyList<Boundary2> holes)
        {
            if (!Valid(footprint) || !Valid(outer)) return false;
            var innerBox = footprint.GetBounds();
            var outerBox = outer.GetBounds();
            if (innerBox.Min.X < outerBox.Min.X - Eps || innerBox.Min.Y < outerBox.Min.Y - Eps ||
                innerBox.Max.X > outerBox.Max.X + Eps || innerBox.Max.Y > outerBox.Max.Y + Eps) return false;
            var v = footprint.Vertices;
            for (int i = 0; i < v.Count; i++)
            {
                if (!InsideOrOn(outer, v[i]) ||
                    !EdgeInside(outer, v[i], v[(i + 1) % v.Count])) return false;
            }

            if (holes == null) return true;
            foreach (var hole in holes)
            {
                if (!Valid(hole)) return false;
                var hb = hole.GetBounds();
                if (innerBox.Max.X + Eps < hb.Min.X || hb.Max.X + Eps < innerBox.Min.X ||
                    innerBox.Max.Y + Eps < hb.Min.Y || hb.Max.Y + Eps < innerBox.Min.Y) continue;
                var h = hole.Vertices;
                // Catch holes wholly enclosed by the footprint and vice versa.
                foreach (var pt in h) if (InsideOrOn(footprint, pt)) return false;
                foreach (var pt in v) if (InsideOrOn(hole, pt)) return false;
                for (int i = 0; i < v.Count; i++)
                    for (int j = 0; j < h.Count; j++)
                        if (IntersectionParameters(v[i], v[(i + 1) % v.Count],
                            h[j], h[(j + 1) % h.Count]).Count > 0) return false;
            }
            return true;
        }

        // A genuinely zero-transverse-width evaluated member is a line segment,
        // not an invalid polygon. Test the entire line, not just its endpoints.
        // Hole contact is rejected consistently with the finite-width footprint.
        public static bool IsSegmentContained(Point2 a, Point2 b, Boundary2 outer,
            IReadOnlyList<Boundary2> holes)
        {
            if (!Finite(a.X) || !Finite(a.Y) || !Finite(b.X) || !Finite(b.Y) ||
                a.DistanceTo(b) <= Eps || !Valid(outer) ||
                !InsideOrOn(outer,a) || !InsideOrOn(outer,b) || !EdgeInside(outer,a,b))
                return false;
            if (holes == null) return true;
            foreach (var hole in holes)
            {
                if (!Valid(hole) || InsideOrOn(hole,a) || InsideOrOn(hole,b)) return false;
                var v=hole.Vertices;
                for (int j=0;j<v.Count;j++)
                    if (IntersectionParameters(a,b,v[j],v[(j+1)%v.Count]).Count != 0)
                        return false;
            }
            return true;
        }

        private static bool Finite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);

        private static bool Valid(Boundary2 p)
        {
            if (p == null) return false;
            foreach (var v in p.Vertices)
                if (double.IsInfinity(v.X) || double.IsNaN(v.X) ||
                    double.IsInfinity(v.Y) || double.IsNaN(v.Y)) return false;
            return true;
        }

        private static double Cross(double ax, double ay, double bx, double by) => ax * by - ay * bx;

        private static bool InsideOrOn(Boundary2 p, Point2 q)
        {
            bool inside = false;
            var v = p.Vertices;
            for (int j = 0; j < v.Count; j++)
            {
                var a = v[j]; var b = v[(j + 1) % v.Count];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                var len = Math.Sqrt(dx * dx + dy * dy);
                if (len > Eps && Math.Abs(Cross(dx, dy, q.X - a.X, q.Y - a.Y)) <= Eps * len &&
                    q.X >= Math.Min(a.X, b.X) - Eps && q.X <= Math.Max(a.X, b.X) + Eps &&
                    q.Y >= Math.Min(a.Y, b.Y) - Eps && q.Y <= Math.Max(a.Y, b.Y) + Eps)
                    return true;
                if ((a.Y > q.Y) != (b.Y > q.Y) &&
                    a.X + (q.Y - a.Y) * dx / dy > q.X) inside = !inside;
            }
            return inside;
        }

        private static bool EdgeInside(Boundary2 outer, Point2 a, Point2 b)
        {
            var cuts = new List<double> { 0, 1 };
            var v = outer.Vertices;
            for (int j = 0; j < v.Count; j++)
                cuts.AddRange(IntersectionParameters(a, b, v[j], v[(j + 1) % v.Count]));
            cuts.Sort();
            for (int j = 1; j < cuts.Count; j++)
            {
                var t = (cuts[j - 1] + cuts[j]) * 0.5;
                var sample = new Point2(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
                if (!InsideOrOn(outer, sample)) return false;
            }
            return true;
        }

        private static List<double> IntersectionParameters(Point2 a, Point2 b, Point2 c, Point2 d)
        {
            var cuts = new List<double>();
            double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
            double rl = Math.Sqrt(rx * rx + ry * ry), sl = Math.Sqrt(sx * sx + sy * sy);
            if (rl <= Eps) return cuts;
            double qx = c.X - a.X, qy = c.Y - a.Y;
            double denom = Cross(rx, ry, sx, sy);
            if (Math.Abs(denom) <= 1e-14 * rl * sl)
            {
                if (Math.Abs(Cross(qx, qy, rx, ry)) > Eps * rl) return cuts;
                var tc = (qx * rx + qy * ry) / (rl * rl);
                var td = ((d.X - a.X) * rx + (d.Y - a.Y) * ry) / (rl * rl);
                var lo = Math.Max(0, Math.Min(tc, td));
                var hi = Math.Min(1, Math.Max(tc, td));
                if (hi >= lo) { cuts.Add(lo); cuts.Add(hi); }
                return cuts;
            }

            var t = Cross(qx, qy, sx, sy) / denom;
            var u = Cross(qx, qy, rx, ry) / denom;
            if (t >= -Eps / rl && t <= 1 + Eps / rl &&
                u >= -Eps / Math.Max(sl, Eps) && u <= 1 + Eps / Math.Max(sl, Eps))
                cuts.Add(Math.Min(1, Math.Max(0, t)));
            return cuts;
        }
    }
}
