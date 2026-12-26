using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.Core.Layout
{
    /// <summary>
    /// Splits one ceiling boundary into non-overlapping direction regions from an open
    /// or closed multi-segment guide path. Open orthogonal strips use interior corner seams;
    /// other regions retain the angle bisector at each bend.
    /// A single path segment intentionally produces no region split and is handled by the
    /// certified TwoPoints path instead.
    /// </summary>
    public class VxtGuideRequiresRegionsException : InvalidOperationException
    {
        public VxtGuideRequiresRegionsException(string message) : base(message) { }
    }

    public sealed class VxtClosedGuideRequiresRegionsException : VxtGuideRequiresRegionsException
    {
        public VxtClosedGuideRequiresRegionsException(string message) : base(message) { }
    }

    public static class VxtPolylineDirectionPartitioner
    {
        private const double Eps = 1e-7;
        private const double MinSegmentLength = 1.0;

        public static IReadOnlyList<VxtLayoutRegion> Partition(
            Boundary2 boundary,
            IReadOnlyList<Point2> pathPoints,
            bool furringFromFarEdge = false,
            IReadOnlyList<Boundary2> boundaryHoles = null,
            bool requireRectangularClosedGuide = false,
            bool requireCertifiedOpenGuide = false)
        {
            if (boundary == null) throw new ArgumentNullException(nameof(boundary));
            if (pathPoints == null) throw new ArgumentNullException(nameof(pathPoints));
            if (pathPoints.Count < 3)
                throw new ArgumentException("Tuyến gấp khúc cần ít nhất 3 điểm.", nameof(pathPoints));

            var points = RemoveConsecutiveDuplicates(pathPoints);
            if (points.Count < 3)
                throw new ArgumentException("Tuyến gấp khúc cần ít nhất 2 đoạn hợp lệ.", nameof(pathPoints));

            var isClosed = IsClosedPath(points);
            if (isClosed)
            {
                points[points.Count - 1] = points[0];
                ValidateClosedPathConvex(points);
            }

            ValidatePath(points, isClosed);
            ValidateInternalBendsInsideBoundary(boundary, points, isClosed);

            var directions = new List<Vector2>(points.Count - 1);
            for (var i = 0; i + 1 < points.Count; i++)
                directions.Add(Unit(points[i], points[i + 1]));

            // For open L/U/Z strip topology, keep horizontal runs whole at the elbows.
            // Split through actual re-entrant boundary corners, not through guide bends.
            // Broad convex rooms, other paths and ambiguous topology retain the legacy layout.
            if (!isClosed && TryPartitionOrthogonalStrip(boundary, points, directions,
                furringFromFarEdge, out var stripRegions))
                return stripRegions;

            if (!isClosed && directions.Count > 3 &&
                IsOrthogonalMultiGuide(directions))
            {
                // Strict orthogonal source boundaries can be certified as true strips.
                // Do not square a skew source or extrapolate unsupported hole geometry.
                var axis = directions[0];
                var shape = boundary.Vertices.ToList();
                if (IsAxisAlignedPolygon(shape, axis))
                {
                    if (boundaryHoles != null && boundaryHoles.Count > 0)
                        throw MultiStripError();
                    if (!TryPartitionMultiOrthogonalStrip(shape, points, directions,
                        furringFromFarEdge, out var multiRegions))
                        throw MultiStripError();
                    return multiRegions;
                }
            }

            // Legacy half-plane regions use only adjacent bisectors; on a long bent
            // corridor nonadjacent regions overlap. Live CAD must certify an actual
            // polygon partition or refuse rather than preview crisscross framing.
            if (!isClosed && requireCertifiedOpenGuide)
            {
                if (boundaryHoles == null || boundaryHoles.Count == 0)
                {
                    if (TryPartitionSkewStrip(boundary, points, directions, furringFromFarEdge, out var skewRegions))
                        return skewRegions;
                }
                throw new VxtGuideRequiresRegionsException(
                    "Không xác nhận được các dải theo tuyến gấp khúc. Hãy chọn hướng dọc cạnh biên hoặc trong dải trần, hoặc chia vùng thủ công; không tự tạo vùng chồng nhau. / " +
                    "Cannot certify non-overlapping strips for this guide; pick a guide along the source edge or inside the strip, or split regions manually.");
            }
            var ringFailure = string.Empty;
            if (isClosed && TryPartitionRectangularRing(boundary, boundaryHoles, points, directions,
                furringFromFarEdge, out var ringRegions, out ringFailure))
                return ringRegions;

            // Four-sided orthogonal closed guides need an opposite-side bisector too.
            // Adjacent corner bisectors alone overlap for elongated rectangles (KX.dxf).
            // Leave open guides, diamonds, and non-rectangular paths unchanged.
            var rectangularLoop = isClosed && directions.Count == 4;
            if (rectangularLoop)
            {
                for (var i = 0; i < directions.Count; i++)
                {
                    var a = directions[i];
                    var b = directions[(i + 1) % directions.Count];
                    if (Math.Abs(a.X * b.X + a.Y * b.Y) > 1e-5)
                    {
                        rectangularLoop = false;
                        break;
                    }
                }
            }

            if (rectangularLoop && requireRectangularClosedGuide)
            {
                var count = boundaryHoles?.Count ?? 0;
                var reason = count == 0 ? "Chưa nhận lỗ trong biên trần." :
                    "Đã nhận " + count + " lỗ nhưng không xác nhận được một vành HCN đúng tuyến: " + ringFailure;
                throw new VxtClosedGuideRequiresRegionsException(
                    "Tuyến kín vuông góc chưa chia được dải chữ nhật: " + reason +
                    " Chọn lại điểm vào phần trần quanh lỗ, hoặc chọn chế độ Chia HCN và chia vùng thủ công. " +
                    "Không tự chia chéo. / Closed orthogonal guide has no verified rectangular ring; " +
                    "pick the actual ceiling around the opening, or define rectangle regions manually.");
            }

            var regions = new List<VxtLayoutRegion>(directions.Count);
            for (var segmentIndex = 0; segmentIndex < directions.Count; segmentIndex++)
            {
                var polygon = boundary.Vertices.ToList();

                if (isClosed)
                {
                    var previousIndex = (segmentIndex - 1 + directions.Count) % directions.Count;
                    var startNormal = BisectorNormal(directions[previousIndex], directions[segmentIndex]);
                    polygon = ClipHalfPlane(
                        polygon,
                        points[segmentIndex],
                        startNormal,
                        keepPositive: true);
                }
                else if (segmentIndex > 0)
                {
                    var normal = BisectorNormal(directions[segmentIndex - 1], directions[segmentIndex]);
                    polygon = ClipHalfPlane(polygon, points[segmentIndex], normal, keepPositive: true);
                }

                if (isClosed)
                {
                    var nextIndex = (segmentIndex + 1) % directions.Count;
                    var endNormal = BisectorNormal(directions[segmentIndex], directions[nextIndex]);
                    polygon = ClipHalfPlane(
                        polygon,
                        points[segmentIndex + 1],
                        endNormal,
                        keepPositive: false);
                }
                else if (segmentIndex + 1 < directions.Count)
                {
                    var normal = BisectorNormal(directions[segmentIndex], directions[segmentIndex + 1]);
                    polygon = ClipHalfPlane(polygon, points[segmentIndex + 1], normal, keepPositive: false);
                }

                if (rectangularLoop)
                {
                    // Split the two opposite side regions at their shared center line.
                    // This preserves the area exactly once without moving any XC lattice.
                    var opposite = (segmentIndex + 2) % directions.Count;
                    var midpoint = new Point2(
                        (points[segmentIndex].X + points[opposite].X) * 0.5,
                        (points[segmentIndex].Y + points[opposite].Y) * 0.5);
                    var normal = new Vector2(
                        -directions[segmentIndex].Y, directions[segmentIndex].X);
                    var signedSide =
                        (points[segmentIndex].X - midpoint.X) * normal.X +
                        (points[segmentIndex].Y - midpoint.Y) * normal.Y;
                    polygon = ClipHalfPlane(polygon, midpoint, normal, signedSide >= 0.0);
                }

                polygon = CleanPolygon(polygon);
                if (polygon.Count < 3 || Math.Abs(SignedArea(polygon)) < 1.0)
                    throw new InvalidOperationException(
                        "Tuyến hướng tạo một vùng rỗng hoặc quá nhỏ tại đoạn " + (segmentIndex + 1) + ".");

                var angle = NormalizeDegrees(
                    Math.Atan2(directions[segmentIndex].Y, directions[segmentIndex].X) * 180.0 / Math.PI);
                regions.Add(new VxtLayoutRegion(new Boundary2(polygon), angle, furringFromFarEdge));
            }

            return regions;
        }

        // Only a true rectangular ring with one explicitly selected hole qualifies.
        // The first and opposite legs own the four corners. Remaining legs fill the
        // intermediate strips. Preserve guide ordering and actual hole-edge coordinates.
        private static bool TryPartitionRectangularRing(Boundary2 outer, IReadOnlyList<Boundary2> holes,
            IReadOnlyList<Point2> points, IReadOnlyList<Vector2> directions, bool farEdge,
            out IReadOnlyList<VxtLayoutRegion> regions, out string failure)
        {
            regions = null;
            failure = "Cần đúng một lỗ và bốn đoạn hướng.";
            if (holes == null || holes.Count != 1 || holes[0] == null || directions.Count != 4)
                return false;
            const double tol = 1e-5;
            var u = directions[0];
            var v = new Vector2(-u.Y, u.X);
            var origin = outer.Vertices[0];
            Point2 Local(Point2 p) => new Point2((p.X-origin.X)*u.X+(p.Y-origin.Y)*u.Y,
                (p.X-origin.X)*v.X+(p.Y-origin.Y)*v.Y);
            Point2 World(Point2 p) => new Point2(origin.X+p.X*u.X+p.Y*v.X,
                origin.Y+p.X*u.Y+p.Y*v.Y);
            for (int i = 0; i < 4; i++)
            {
                var d = directions[i];
                var dot = i % 2 == 0 ? d.X*v.X+d.Y*v.Y : d.X*u.X+d.Y*u.Y;
                if (Math.Abs(dot) > 1e-9) { failure = "Tuyến hướng không vuông góc chính xác."; return false; }
            }
            if (!TryRectangle(outer.Vertices.Select(Local).ToList(), out var a, out var b))
            { failure = "Biên ngoài không phải HCN cùng trục tuyến."; return false; }
            if (!TryRectangle(holes[0].Vertices.Select(Local).ToList(), out var c, out var d2))
            { failure = "Biên lỗ không phải HCN cùng trục tuyến."; return false; }
            if (c.X-a.X <= 1 || c.Y-a.Y <= 1 || b.X-d2.X <= 1 || b.Y-d2.Y <= 1)
            { failure = "Lỗ không nằm kín bên trong biên ngoài."; return false; }

            var strips = new[] {
                Rect(a.X, a.Y, b.X, c.Y), Rect(a.X, d2.Y, b.X, b.Y),
                Rect(a.X, c.Y, c.X, d2.Y), Rect(d2.X, c.Y, b.X, d2.Y)
            };
            // The selected closed rectangle specifies directions, not a strip centreline.
            // Certify the guide shape itself, then assign its two opposite horizontal
            // and vertical edges by their relative transverse coordinates. This works
            // on the real outer/inner edge, at a seam, or for a translated guide
            // without changing the strictly certified rectangular ring.
            if (!TryRectangle(points.Take(4).Select(Local).ToList(), out var guideMin, out var guideMax) ||
                guideMax.X-guideMin.X <= 1 || guideMax.Y-guideMin.Y <= 1)
            { failure = "Tuyến hướng không phải HCN kín hợp lệ."; return false; }
            var claimed = new HashSet<int>();
            var result = new List<VxtLayoutRegion>(4);
            for (int i = 0; i < 4; i++)
            {
                var m = Local((points[i]+points[i+1])*0.5);
                var horizontal = i % 2 == 0;
                var transverse = horizontal ? m.Y : m.X;
                var low = horizontal ? guideMin.Y : guideMin.X;
                var high = horizontal ? guideMax.Y : guideMax.X;
                var onLow = Math.Abs(transverse-low) <= tol;
                var onHigh = Math.Abs(transverse-high) <= tol;
                if (onLow == onHigh) { failure = "Không xác định duy nhất cạnh tuyến " + (i+1) + "."; return false; }
                var found = horizontal ? (onLow ? 0 : 1) : (onLow ? 2 : 3);
                if (!claimed.Add(found)) { failure = "Tuyến hướng có cạnh trùng."; return false; }
                var poly = strips[found].Select(World).ToList();
                if (Math.Abs(SignedArea(strips[found])) < 1) { failure = "Dải quá nhỏ."; return false; }
                result.Add(MakeRegion(poly, directions[i], farEdge));
            }
            var wanted = Math.Abs(SignedArea(outer.Vertices.Select(Local).ToList())) -
                Math.Abs(SignedArea(holes[0].Vertices.Select(Local).ToList()));
            var total = strips.Sum(r => Math.Abs(SignedArea(r)));
            if (Math.Abs(total-wanted) > Math.Max(0.01, wanted*1e-8)) { failure = "Kiểm tra diện tích không đạt."; return false; }
            failure = string.Empty;
            regions = result;
            return true;
        }

        private static List<Point2> Rect(double x0, double y0, double x1, double y1)
            => new List<Point2> { new Point2(x0,y0), new Point2(x1,y0),
                new Point2(x1,y1), new Point2(x0,y1) };

        private static bool TryRectangle(List<Point2> polygon, out Point2 min, out Point2 max)
        {
            min = new Point2(polygon.Min(p => p.X), polygon.Min(p => p.Y));
            max = new Point2(polygon.Max(p => p.X), polygon.Max(p => p.Y));
            const double tol = 1e-5;
            // Remove only strictly redundant, forward collinear points (PEDIT/JOIN).
            // This does not square a skew/rounded/concave boundary.
            var originalArea = Math.Abs(SignedArea(polygon));
            bool changed;
            do
            {
                changed = false;
                for(int i=0;i<polygon.Count && polygon.Count>4;i++)
                {
                    var a=polygon[(i+polygon.Count-1)%polygon.Count];
                    var p=polygon[i]; var b=polygon[(i+1)%polygon.Count];
                    var dx=b.X-a.X; var dy=b.Y-a.Y;
                    var len2=dx*dx+dy*dy;
                    if(len2<=1e-12) continue;
                    var t=((p.X-a.X)*dx+(p.Y-a.Y)*dy)/len2;
                    if(t<=0 || t>=1 || DistancePointToSegment(p,a,b)>1e-7) continue;
                    polygon.RemoveAt(i); changed=true; break;
                }
            } while(changed);
            if(Math.Abs(Math.Abs(SignedArea(polygon))-originalArea)>Math.Max(.01,originalArea*1e-10)) return false;
            if (polygon.Count != 4 || max.X-min.X <= 1 || max.Y-min.Y <= 1) return false;
            var corners = Rect(min.X,min.Y,max.X,max.Y);
            var ordered = new List<int>();
            foreach (var p in polygon)
            {
                var k = corners.FindIndex(q => q.DistanceTo(p) <= tol);
                if (k < 0 || ordered.Contains(k)) return false;
                ordered.Add(k);
            }
            // Reject crossed ordering; winding may be CW or CCW.
            for (int i=0; i<4; i++)
            {
                int delta = Math.Abs(ordered[i]-ordered[(i+1)%4]);
                if (delta != 1 && delta != 3) return false;
            }
            return true;
        }

        private static InvalidOperationException MultiStripError() =>
            new InvalidOperationException("Không thể xác nhận chia dải chữ nhật không chồng/lọt vùng. " +
                "Hãy chia vùng thủ công hoặc thiết lập lại hướng. / Unable to certify rectangular strips; " +
                "split regions manually or redraw the direction guide.");

        private static bool IsOrthogonalMultiGuide(IReadOnlyList<Vector2> directions)
        {
            var u = directions[0];
            for (int i = 0; i < directions.Count; i++)
            {
                var d = directions[i];
                var off = i % 2 == 0 ? d.X*u.Y-d.Y*u.X : d.X*u.X+d.Y*u.Y;
                if (Math.Abs(off) > 1e-9) return false;
            }
            return true;
        }

        private static Point2 InBasis(Point2 p, Point2 origin, Vector2 u) =>
            new Point2((p.X-origin.X)*u.X+(p.Y-origin.Y)*u.Y,
                -(p.X-origin.X)*u.Y+(p.Y-origin.Y)*u.X);

        private static bool IsAxisAlignedPolygon(IReadOnlyList<Point2> polygon, Vector2 u)
        {
            const double t = 1e-5;
            if (polygon.Count < 4) return false;
            var origin = polygon[0];
            for (int i=0; i<polygon.Count; i++)
            {
                var a=InBasis(polygon[i],origin,u);
                var b=InBasis(polygon[(i+1)%polygon.Count],origin,u);
                var dx=Math.Abs(b.X-a.X); var dy=Math.Abs(b.Y-a.Y);
                if (Math.Max(dx,dy)<=t || Math.Min(dx,dy)>t) return false;
            }
            return true;
        }

        // For orthogonal polygons the intersection of any two edge bounds is the
        // actual intersection. Reject nonadjacent touches as well as crossings.
        private static bool IsSimpleAxisAlignedPolygon(IReadOnlyList<Point2> polygon, Vector2 u)
        {
            if (!IsAxisAlignedPolygon(polygon,u)) return false;
            const double t=1e-5;
            var p=polygon.Select(q=>InBasis(q,polygon[0],u)).ToArray();
            for(int i=0;i<p.Length;i++)
            {
                var prev=p[(i+p.Length-1)%p.Length]; var a=p[i]; var b=p[(i+1)%p.Length];
                var ax=a.X-prev.X; var ay=a.Y-prev.Y;
                var bx=b.X-a.X; var by=b.Y-a.Y;
                // Adjacent collinear reversal creates an overlapping edge.
                if (Math.Abs(ax*by-ay*bx)<=t && ax*bx+ay*by<0) return false;
                for(int j=i+1;j<p.Length;j++)
                {
                    if(j==i+1 || (i==0 && j==p.Length-1)) continue;
                    var c=p[j]; var d=p[(j+1)%p.Length];
                    if(Math.Max(Math.Min(a.X,b.X),Math.Min(c.X,d.X)) <=
                        Math.Min(Math.Max(a.X,b.X),Math.Max(c.X,d.X))+t &&
                       Math.Max(Math.Min(a.Y,b.Y),Math.Min(c.Y,d.Y)) <=
                        Math.Min(Math.Max(a.Y,b.Y),Math.Max(c.Y,d.Y))+t) return false;
                }
            }
            return true;
        }

        private static double LocalArea(IReadOnlyList<Point2> polygon, Vector2 u) =>
            Math.Abs(SignedArea(polygon.Select(p=>InBasis(p,polygon[0],u)).ToList()));

        private static bool IsRectangularStrip(List<Point2> polygon, Vector2 u)
        {
            if(!IsSimpleAxisAlignedPolygon(polygon,u)) return false;
            var p=polygon.Select(q=>InBasis(q,polygon[0],u)).ToList();
            var area=(p.Max(q=>q.X)-p.Min(q=>q.X))*(p.Max(q=>q.Y)-p.Min(q=>q.Y));
            return area>=1 && Math.Abs(area-LocalArea(polygon,u))<=Math.Max(.01,area*1e-9);
        }

        private static bool StrictlyInside(List<Point2> polygon, Point2 p)
        {
            if(!ContainsOrTouches(polygon,p)) return false;
            for(int i=0;i<polygon.Count;i++)
                if(DistancePointToSegment(p,polygon[i],polygon[(i+1)%polygon.Count])<=.01)
                    return false;
            return true;
        }

        private static bool TryPartitionMultiOrthogonalStrip(List<Point2> boundary,
            IReadOnlyList<Point2> points, IReadOnlyList<Vector2> directions,
            bool farEdge, out IReadOnlyList<VxtLayoutRegion> regions)
        {
            regions=null;
            // Generous practical bound, with an independent candidate budget below.
            if(directions.Count>24 || boundary.Count>256) return false;
            var axis=directions[0];
            if(!IsSimpleAxisAlignedPolygon(boundary,axis)) return false;
            var witnesses=Enumerable.Range(0,directions.Count)
                .Select(i=>(points[i]+points[i+1])*.5).ToArray();
            if(witnesses.Any(p=>!StrictlyInside(boundary,p))) return false;
            var result=new List<VxtLayoutRegion>();
            int budget=1024;
            if(!TryPeelMultiStrip(boundary,0,points,directions,witnesses,axis,farEdge,result,ref budget))
                return false;
            var area=LocalArea(boundary,axis);
            var total=result.Sum(r=>LocalArea(r.RegionBoundary.Vertices,axis));
            if(result.Count!=directions.Count || Math.Abs(area-total)>Math.Max(.01,area*1e-8))
                return false;
            regions=result;
            return true;
        }

        private static bool TryPeelMultiStrip(List<Point2> remainder, int i,
            IReadOnlyList<Point2> points, IReadOnlyList<Vector2> directions,
            IReadOnlyList<Point2> witnesses, Vector2 axis, bool farEdge,
            List<VxtLayoutRegion> result, ref int budget)
        {
            if(i==directions.Count-1)
            {
                if(!IsRectangularStrip(remainder,axis) || !StrictlyInside(remainder,witnesses[i]))
                    return false;
                result.Add(MakeRegion(remainder,directions[i],farEdge));
                return true;
            }

            var sign=Math.Sign(SignedArea(remainder.Select(p=>InBasis(p,remainder[0],axis)).ToList()));
            var reflexes=Enumerable.Range(0,remainder.Count)
                .Where(k=>sign*Cross(remainder[(k+remainder.Count-1)%remainder.Count],
                    remainder[k],remainder[(k+1)%remainder.Count]) < -Eps)
                .OrderBy(k=>remainder[k].DistanceTo(points[i+1])).ThenBy(k=>k).ToList();
            var area=LocalArea(remainder,axis);
            foreach(int k in reflexes)
            foreach(int sense in new[]{-1,1})
            {
                if(--budget<0) return false;
                var ray=new Vector2(axis.X*sense,axis.Y*sense);
                if(!TrySplitAtInteriorRay(remainder,k,ray,out var a,out var b)) continue;
                bool inA=StrictlyInside(a,witnesses[i]), inB=StrictlyInside(b,witnesses[i]);
                if(inA==inB) continue;
                var owned=inA?a:b; var rest=inA?b:a;
                if(!IsRectangularStrip(owned,axis) || !IsSimpleAxisAlignedPolygon(rest,axis)) continue;
                if(witnesses.Skip(i+1).Any(p=>ContainsOrTouches(owned,p)||!StrictlyInside(rest,p))) continue;
                if(Math.Abs(LocalArea(owned,axis)+LocalArea(rest,axis)-area)>
                    Math.Max(.01,area*1e-8)) continue;
                result.Add(MakeRegion(owned,directions[i],farEdge));
                if(TryPeelMultiStrip(rest,i+1,points,directions,witnesses,axis,farEdge,result,ref budget))
                    return true;
                result.RemoveAt(result.Count-1);
            }
            return false;
        }

        private static bool IsSimplePolygon(List<Point2> polygon)
        {
            if (polygon.Count<3) return false;
            const double tol=1e-7;
            for(int i=0;i<polygon.Count;i++)
            {
                var a=polygon[i]; var b=polygon[(i+1)%polygon.Count];
                if(a.DistanceTo(b)<=tol) return false;
                var prev=polygon[(i+polygon.Count-1)%polygon.Count];
                // Adjacent segments may share one endpoint, never reverse along it.
                if(DistancePointToSegment(b,prev,a)<=tol ||
                   DistancePointToSegment(prev,a,b)<=tol) return false;
                for(int j=i+1;j<polygon.Count;j++)
                {
                    if(j==i+1 || (i==0 && j==polygon.Count-1)) continue;
                    var c=polygon[j]; var d=polygon[(j+1)%polygon.Count];
                    if(SegmentsProperlyIntersect(a,b,c,d) ||
                       DistancePointToSegment(a,c,d)<=tol ||
                       DistancePointToSegment(b,c,d)<=tol ||
                       DistancePointToSegment(c,a,b)<=tol ||
                       DistancePointToSegment(d,a,b)<=tol) return false;
                }
            }
            return true;
        }

        private static bool IsConvexStrip(List<Point2> polygon, Vector2 axis)
        {
            if(!IsSimplePolygon(polygon) || LocalArea(polygon,axis)<1) return false;
            var sign=Math.Sign(SignedArea(polygon.Select(p=>InBasis(p,polygon[0],axis)).ToList()));
            for(int i=0;i<polygon.Count;i++)
            {
                var a=polygon[(i+polygon.Count-1)%polygon.Count];
                var b=polygon[i]; var c=polygon[(i+1)%polygon.Count];
                if(sign*Cross(a,b,c)<-Math.Max(Eps,a.DistanceTo(b)*b.DistanceTo(c)*1e-10)) return false;
            }
            return true;
        }

        private static bool TryPartitionSkewStrip(Boundary2 boundary, IReadOnlyList<Point2> points,
            IReadOnlyList<Vector2> directions,bool farEdge,out IReadOnlyList<VxtLayoutRegion> regions)
        {
            regions=null;
            if(directions.Count>24 || boundary.Vertices.Count>256) return false;
            var polygon=boundary.Vertices.ToList();
            if(!IsSimplePolygon(polygon)) return false;
            var witnesses=new Point2[directions.Count][];
            for(int i=0;i<directions.Count;i++)
                if(!TryBuildSkewGuideWitnesses(polygon,points[i],points[i+1],directions[i],out witnesses[i]))
                    return false;
            var result=new List<VxtLayoutRegion>();
            int budget=2048;
            var axis=directions[0];
            if(!TryPeelSkewStrip(polygon,0,points,directions,witnesses,farEdge,result,ref budget))
                return false;
            var area=LocalArea(polygon,axis);
            if(result.Count!=directions.Count || Math.Abs(result.Sum(r=>LocalArea(r.RegionBoundary.Vertices,axis))-area)>
                Math.Max(.01,area*1e-8)) return false;
            regions=result;
            return true;
        }

        // A guide defines direction, not necessarily the centreline. If it lies
        // on an actual source edge (or continuous collinear chain), determine
        // ownership witnesses halfway across the *actual* local inward section.
        // Never change the original picked guide direction or source geometry.
        private static bool TryBuildSkewGuideWitnesses(List<Point2> polygon,Point2 start,Point2 end,
            Vector2 direction,out Point2[] witnesses)
        {
            witnesses=new[]{.3,.5,.7}.Select(t=>start+(end-start)*t).ToArray();
            if(witnesses.All(p=>StrictlyInside(polygon,p))) return true;

            // Require the ENTIRE guide leg to be covered by collinear source
            // edges with consistent interior side. An isolated touch, gap,
            // crossing or arbitrary offset cannot become an edge guide.
            const double tol=1e-5;
            var intervals=new List<(double lo,double hi)>();
            var length=start.DistanceTo(end);
            int edgeSense=0;
            for(int i=0;i<polygon.Count;i++)
            {
                var a=polygon[i]; var b=polygon[(i+1)%polygon.Count];
                var ax=a.X-start.X; var ay=a.Y-start.Y;
                var bx=b.X-start.X; var by=b.Y-start.Y;
                if(Math.Abs(ax*direction.Y-ay*direction.X)>tol ||
                   Math.Abs(bx*direction.Y-by*direction.X)>tol) continue;
                var ta=ax*direction.X+ay*direction.Y;
                var tb=bx*direction.X+by*direction.Y;
                var lo=Math.Max(0,Math.Min(ta,tb));
                var hi=Math.Min(length,Math.Max(ta,tb));
                if(hi-lo<=tol) continue;
                int sense=Math.Sign(tb-ta);
                if(edgeSense!=0 && edgeSense!=sense) return false;
                edgeSense=sense;
                intervals.Add((lo,hi));
            }
            if(edgeSense==0) return false;
            double covered=0;
            foreach(var span in intervals.OrderBy(x=>x.lo))
            {
                if(span.lo>covered+tol) return false;
                covered=Math.Max(covered,span.hi);
            }
            if(covered<length-tol) return false;

            // Inward normal from the validated simple polygon winding and source
            // edge traversal (works for CW/CCW and reversed picked directions).
            int sign=Math.Sign(SignedArea(polygon.Select(p=>InBasis(p,polygon[0],direction)).ToList()));
            if(sign==0) return false;
            var inward=new Vector2(-direction.Y*sign*edgeSense,direction.X*sign*edgeSense);
            for(int i=0;i<witnesses.Length;i++)
            {
                if(!TryInwardSectionWitness(polygon,witnesses[i],inward,out var inside))return false;
                witnesses[i]=inside;
            }
            return true;
        }

        private static bool TryInwardSectionWitness(List<Point2> polygon,Point2 origin,
            Vector2 inward,out Point2 witness)
        {
            witness=origin;
            double best=double.PositiveInfinity;
            for(int i=0;i<polygon.Count;i++)
            {
                var a=polygon[i];var b=polygon[(i+1)%polygon.Count];
                var dx=b.X-a.X;var dy=b.Y-a.Y;
                var det=inward.X*dy-inward.Y*dx;
                if(Math.Abs(det)<=Eps)continue;
                var ax=a.X-origin.X;var ay=a.Y-origin.Y;
                var t=(ax*dy-ay*dx)/det;
                var u=(ax*inward.Y-ay*inward.X)/det;
                if(t>1e-5 && u>=-Eps && u<=1+Eps && t<best)best=t;
            }
            // The first exit bounds the local section. Verify interior near
            // both ends as well as at the chosen witness; no fixed offset.
            if(double.IsInfinity(best)||best<=.1)return false;
            foreach(double t in new[]{.1,.5,.9})
            {
                var p=new Point2(origin.X+inward.X*best*t,origin.Y+inward.Y*best*t);
                if(!StrictlyInside(polygon,p))return false;
            }
            witness=new Point2(origin.X+inward.X*best*.5,origin.Y+inward.Y*best*.5);
            return true;
        }

        private static bool TryPeelSkewStrip(List<Point2> remainder,int i,
            IReadOnlyList<Point2> points,IReadOnlyList<Vector2> directions,Point2[][] witnesses,
            bool farEdge,List<VxtLayoutRegion> result,ref int budget)
        {
            var u=directions[i];
            if(i==directions.Count-1)
            {
                if(!IsConvexStrip(remainder,u) || witnesses[i].Any(p=>!StrictlyInside(remainder,p))) return false;
                result.Add(MakeRegion(remainder,u,farEdge));
                return true;
            }

            var v=directions[i+1];
            // First (alternating) leg owns the elbow by preference. If its edge
            // extension cannot make a certified convex strip, try the perpendicular
            // cut to the other leg, then a true reflex-anchored miter seam. No synthetic
            // right-angle shape is imposed on an oblique boundary.
            var owner=i%2==0?u:v; var nonOwner=i%2==0?v:u;
            var bisector=BisectorNormal(u,v);
            var rays=new[]{owner,new Vector2(-nonOwner.Y,nonOwner.X),
                new Vector2(-bisector.Y,bisector.X)};
            var sign=Math.Sign(SignedArea(remainder.Select(p=>InBasis(p,remainder[0],u)).ToList()));
            var reflexes=Enumerable.Range(0,remainder.Count)
                .Where(k=>sign*Cross(remainder[(k+remainder.Count-1)%remainder.Count],
                    remainder[k],remainder[(k+1)%remainder.Count])<-Eps)
                .OrderBy(k=>remainder[k].DistanceTo(points[i+1])).ThenBy(k=>k).ToList();
            var area=LocalArea(remainder,u);
            foreach(int k in reflexes)
            foreach(var r in rays)
            foreach(int sense in new[]{-1,1})
            {
                if(--budget<0) return false;
                var ray=new Vector2(r.X*sense,r.Y*sense);
                if(!TrySplitAtInteriorRay(remainder,k,ray,out var a,out var b)) continue;
                bool inA=witnesses[i].All(p=>StrictlyInside(a,p));
                bool inB=witnesses[i].All(p=>StrictlyInside(b,p));
                if(inA==inB) continue;
                var owned=inA?a:b; var rest=inA?b:a;
                if(!IsConvexStrip(owned,u) || !IsSimplePolygon(rest)) continue;
                if(witnesses.Skip(i+1).SelectMany(w=>w).Any(p=>ContainsOrTouches(owned,p)||!StrictlyInside(rest,p))) continue;
                if(Math.Abs(LocalArea(owned,u)+LocalArea(rest,u)-area)>Math.Max(.01,area*1e-8)) continue;
                result.Add(MakeRegion(owned,u,farEdge));
                if(TryPeelSkewStrip(rest,i+1,points,directions,witnesses,farEdge,result,ref budget)) return true;
                result.RemoveAt(result.Count-1);
            }
            return false;
        }

        private static bool TryPartitionOrthogonalStrip(
            Boundary2 boundary, IReadOnlyList<Point2> points, IReadOnlyList<Vector2> directions,
            bool furringFromFarEdge, out IReadOnlyList<VxtLayoutRegion> regions)
        {
            regions = null;
            // Deliberately limited to the approved open two/three-leg L/U/Z patterns.
            if (directions.Count < 2 || directions.Count > 3) return false;
            const double axisTolerance = 0.035; // about 2 degrees
            var horizontal = new List<bool>();
            foreach (var direction in directions)
            {
                if (Math.Abs(direction.Y) <= axisTolerance) horizontal.Add(true);
                else if (Math.Abs(direction.X) <= axisTolerance) horizontal.Add(false);
                else return false;
            }
            for (int i = 1; i < horizontal.Count; i++)
                if (horizontal[i] == horizontal[i - 1]) return false;

            var remainder = boundary.Vertices.ToList();
            var result = new List<VxtLayoutRegion>();
            var originalArea = Math.Abs(SignedArea(remainder));
            if (originalArea < 1.0) return false;
            // A midpoint is only an ownership witness, never the cut coordinate.
            var witnesses = new List<Point2>();
            for (int i = 0; i < directions.Count; i++)
            {
                var midpoint = (points[i] + points[i + 1]) * 0.5;
                if (!ContainsOrTouches(remainder, midpoint)) return false;
                witnesses.Add(midpoint);
            }

            for (int i = 0; i < directions.Count - 1; i++)
            {
                var axis = horizontal[i] ? directions[i] : directions[i + 1];
                var sign = Math.Sign(SignedArea(remainder));
                var reflexes = Enumerable.Range(0, remainder.Count)
                    .Where(k => sign * Cross(remainder[(k + remainder.Count - 1) % remainder.Count],
                        remainder[k], remainder[(k + 1) % remainder.Count]) < -Eps)
                    .OrderBy(k => remainder[k].DistanceTo(points[i + 1]));
                List<Point2> owned = null, rest = null;
                foreach (int k in reflexes)
                {
                    foreach (int sense in new[] { -1, 1 })
                    {
                        var ray = new Vector2(axis.X * sense, axis.Y * sense);
                        if (!TrySplitAtInteriorRay(remainder, k, ray, out var a, out var b))
                            continue;
                        var inA = ContainsOrTouches(a, witnesses[i]);
                        var inB = ContainsOrTouches(b, witnesses[i]);
                        if (inA == inB) continue;
                        var candidateOwned = inA ? a : b;
                        var candidateRest = inA ? b : a;
                        // A reflex can also be a local notch. It is a valid elbow seam only
                        // if it separates exactly this guide leg from all subsequent legs.
                        if (witnesses.Skip(i + 1).Any(p => ContainsOrTouches(candidateOwned, p) ||
                            !ContainsOrTouches(candidateRest, p))) continue;
                        owned = candidateOwned;
                        rest = candidateRest;
                        break;
                    }
                    if (owned != null) break;
                }
                if (owned == null) return false;
                result.Add(MakeRegion(owned, directions[i], furringFromFarEdge));
                remainder = rest;
            }

            result.Add(MakeRegion(remainder, directions[directions.Count - 1], furringFromFarEdge));
            // A successful seam splits one simple polygon into two; check conservation
            // as an additional guard against endpoint and floating-point degeneracy.
            var total = result.Sum(r => Math.Abs(SignedArea(r.RegionBoundary.Vertices)));
            if (Math.Abs(total - originalArea) > Math.Max(0.01, originalArea * 1e-8)) return false;
            regions = result;
            return true;
        }

        private static VxtLayoutRegion MakeRegion(List<Point2> polygon, Vector2 direction, bool farEdge)
            => new VxtLayoutRegion(new Boundary2(polygon),
                NormalizeDegrees(Math.Atan2(direction.Y, direction.X) * 180.0 / Math.PI), farEdge);

        private static bool TrySplitAtInteriorRay(List<Point2> polygon, int from, Vector2 ray,
            out List<Point2> first, out List<Point2> second)
        {
            first = second = null;
            var start = polygon[from];
            var best = double.PositiveInfinity;
            var edge = -1;
            Point2 hit = start;
            // Nearest forward intersection is the first exit from a strip. Reject
            // coincident/tangent rays, which would make a zero-width boundary bridge.
            for (var i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                var dx = b.X - a.X;
                var dy = b.Y - a.Y;
                var det = ray.X * dy - ray.Y * dx;
                if (Math.Abs(det) <= Eps) continue;
                var ax = a.X - start.X;
                var ay = a.Y - start.Y;
                var t = (ax * dy - ay * dx) / det;
                var u = (ax * ray.Y - ay * ray.X) / det;
                if (t <= 0.01 || u < -Eps || u > 1.0 + Eps || t >= best) continue;
                best = t;
                hit = new Point2(start.X + t * ray.X, start.Y + t * ray.Y);
                edge = i;
            }
            if (edge < 0) return false;
            // Require strictly interior chord samples; the terminating hit itself
            // is on the source boundary and is retained without snapping geometry.
            foreach (double t in new[] { 0.01, 0.25, 0.5, 0.75, 0.99 })
            {
                var p = start + (hit - start) * t;
                if (!ContainsOrTouches(polygon, p)) return false;
                for (int i = 0; i < polygon.Count; i++)
                    if (DistancePointToSegment(p, polygon[i], polygon[(i + 1) % polygon.Count]) <= 0.001)
                        return false;
            }
            var aPath = new List<Point2>();
            for (int k = from;; k = (k + 1) % polygon.Count)
            {
                aPath.Add(polygon[k]);
                if (k == edge) break;
            }
            aPath.Add(hit);
            var bPath = new List<Point2> { hit };
            for (int k = (edge + 1) % polygon.Count;; k = (k + 1) % polygon.Count)
            {
                bPath.Add(polygon[k]);
                if (k == from) break;
            }
            aPath = CleanPolygon(aPath);
            bPath = CleanPolygon(bPath);
            if (aPath.Count < 3 || bPath.Count < 3 ||
                Math.Abs(SignedArea(aPath)) < 1.0 || Math.Abs(SignedArea(bPath)) < 1.0)
                return false;
            first = aPath;
            second = bPath;
            return true;
        }

        private static List<Point2> RemoveConsecutiveDuplicates(IReadOnlyList<Point2> source)
        {
            var result = new List<Point2>();
            foreach (var point in source)
            {
                if (result.Count == 0 || result[result.Count - 1].DistanceTo(point) > MinSegmentLength)
                    result.Add(point);
            }
            return result;
        }

        private static bool IsClosedPath(IReadOnlyList<Point2> points)
            => points != null &&
               points.Count > 3 &&
               points[0].DistanceTo(points[points.Count - 1]) <= MinSegmentLength;

        private static void ValidateClosedPathConvex(IReadOnlyList<Point2> points)
        {
            var vertexCount = points.Count - 1;
            double sign = 0.0;

            for (var i = 0; i < vertexCount; i++)
            {
                var a = points[(i - 1 + vertexCount) % vertexCount];
                var b = points[i];
                var c = points[(i + 1) % vertexCount];
                var cross = Cross(a, b, c);
                if (Math.Abs(cross) <= Eps) continue;

                var current = Math.Sign(cross);
                if (Math.Abs(sign) <= Eps)
                {
                    sign = current;
                    continue;
                }

                if (sign * current < 0.0)
                    throw new InvalidOperationException(
                        "Tuyến kín lõm chưa thể chia vùng hướng an toàn; hãy dùng tuyến kín lồi hoặc tuyến mở.");
            }

            if (Math.Abs(sign) <= Eps)
                throw new InvalidOperationException("Tuyến kín không tạo được diện tích hợp lệ.");
        }

        private static void ValidatePath(IReadOnlyList<Point2> points, bool isClosed)
        {
            for (var i = 0; i + 1 < points.Count; i++)
            {
                if (points[i].DistanceTo(points[i + 1]) <= MinSegmentLength)
                    throw new InvalidOperationException("Tuyến hướng có đoạn quá ngắn.");
            }

            if (isClosed)
            {
                var segmentCount = points.Count - 1;
                for (var vertexIndex = 0; vertexIndex < segmentCount; vertexIndex++)
                {
                    var previousIndex = (vertexIndex - 1 + segmentCount) % segmentCount;
                    var previous = Unit(points[previousIndex], points[previousIndex + 1]);
                    var next = Unit(points[vertexIndex], points[vertexIndex + 1]);
                    ValidateBend(previous, next, vertexIndex + 1);
                }
            }
            else
            {
                for (var i = 0; i + 2 < points.Count; i++)
                {
                    var previous = Unit(points[i], points[i + 1]);
                    var next = Unit(points[i + 1], points[i + 2]);
                    ValidateBend(previous, next, i + 2);
                }
            }

            for (var i = 0; i + 1 < points.Count; i++)
            {
                for (var j = i + 2; j + 1 < points.Count; j++)
                {
                    if (SegmentsProperlyIntersect(points[i], points[i + 1], points[j], points[j + 1]))
                        throw new InvalidOperationException(
                            "Tuyến hướng tự cắt; hãy vẽ tuyến không giao nhau.");
                }
            }
        }

        private static void ValidateBend(Vector2 previous, Vector2 next, int pointNumber)
        {
            var sumX = previous.X + next.X;
            var sumY = previous.Y + next.Y;
            if (Math.Sqrt(sumX * sumX + sumY * sumY) < 1e-5)
                throw new InvalidOperationException(
                    "Tuyến hướng có đoạn quay ngược 180 độ tại điểm " + pointNumber + ".");
        }

        private static void ValidateInternalBendsInsideBoundary(
            Boundary2 boundary,
            IReadOnlyList<Point2> points,
            bool isClosed)
        {
            var start = isClosed ? 0 : 1;
            var endExclusive = points.Count - 1;

            for (var i = start; i < endExclusive; i++)
            {
                if (!ContainsOrTouches(boundary.Vertices, points[i]))
                    throw new InvalidOperationException(
                        "Điểm gấp " + (i + 1) + " của tuyến hướng nằm ngoài biên trần.");
            }
        }

        private static bool ContainsOrTouches(IReadOnlyList<Point2> polygon, Point2 point)
        {
            var inside = false;
            for (var i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];

                if (DistancePointToSegment(point, a, b) <= 0.01)
                    return true;

                var crosses = (a.Y > point.Y) != (b.Y > point.Y);
                if (!crosses) continue;
                var x = a.X + (point.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                if (x >= point.X - Eps)
                    inside = !inside;
            }
            return inside;
        }

        private static double DistancePointToSegment(Point2 p, Point2 a, Point2 b)
        {
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var length2 = dx * dx + dy * dy;
            if (length2 <= Eps) return p.DistanceTo(a);
            var t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length2;
            t = Math.Max(0.0, Math.Min(1.0, t));
            var q = new Point2(a.X + t * dx, a.Y + t * dy);
            return p.DistanceTo(q);
        }

        private static Vector2 BisectorNormal(Vector2 previous, Vector2 next)
        {
            var x = previous.X + next.X;
            var y = previous.Y + next.Y;
            var length = Math.Sqrt(x * x + y * y);
            if (length < 1e-5)
                throw new InvalidOperationException("Không thể tạo đường phân vùng tại góc quay ngược 180 độ.");
            return new Vector2(x / length, y / length);
        }

        private static List<Point2> ClipHalfPlane(
            IReadOnlyList<Point2> polygon,
            Point2 origin,
            Vector2 normal,
            bool keepPositive)
        {
            var output = new List<Point2>();
            if (polygon == null || polygon.Count == 0) return output;

            var previous = polygon[polygon.Count - 1];
            var previousValue = SignedDistance(previous, origin, normal);
            var previousInside = IsInside(previousValue, keepPositive);

            for (var i = 0; i < polygon.Count; i++)
            {
                var current = polygon[i];
                var currentValue = SignedDistance(current, origin, normal);
                var currentInside = IsInside(currentValue, keepPositive);

                if (currentInside != previousInside)
                {
                    var denominator = previousValue - currentValue;
                    if (Math.Abs(denominator) > Eps)
                    {
                        var t = previousValue / denominator;
                        output.Add(new Point2(
                            previous.X + (current.X - previous.X) * t,
                            previous.Y + (current.Y - previous.Y) * t));
                    }
                }

                if (currentInside)
                    output.Add(current);

                previous = current;
                previousValue = currentValue;
                previousInside = currentInside;
            }

            return output;
        }

        private static bool IsInside(double signedDistance, bool keepPositive)
            => keepPositive ? signedDistance >= -Eps : signedDistance <= Eps;

        private static double SignedDistance(Point2 point, Point2 origin, Vector2 normal)
            => (point.X - origin.X) * normal.X + (point.Y - origin.Y) * normal.Y;

        private static List<Point2> CleanPolygon(IReadOnlyList<Point2> polygon)
        {
            var result = new List<Point2>();
            if (polygon == null) return result;

            foreach (var point in polygon)
            {
                if (result.Count == 0 || result[result.Count - 1].DistanceTo(point) > Eps)
                    result.Add(point);
            }

            if (result.Count > 1 && result[0].DistanceTo(result[result.Count - 1]) <= Eps)
                result.RemoveAt(result.Count - 1);

            return result;
        }

        private static double SignedArea(IReadOnlyList<Point2> polygon)
        {
            var sum = 0.0;
            for (var i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                sum += a.X * b.Y - b.X * a.Y;
            }
            return sum * 0.5;
        }

        private static Vector2 Unit(Point2 a, Point2 b)
        {
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length <= MinSegmentLength)
                throw new InvalidOperationException("Tuyến hướng có đoạn quá ngắn.");
            return new Vector2(dx / length, dy / length);
        }

        private static bool SegmentsProperlyIntersect(Point2 a, Point2 b, Point2 c, Point2 d)
        {
            if (a.DistanceTo(c) <= Eps || a.DistanceTo(d) <= Eps ||
                b.DistanceTo(c) <= Eps || b.DistanceTo(d) <= Eps)
                return false;

            var abC = Cross(a, b, c);
            var abD = Cross(a, b, d);
            var cdA = Cross(c, d, a);
            var cdB = Cross(c, d, b);
            return ((abC > Eps && abD < -Eps) || (abC < -Eps && abD > Eps)) &&
                   ((cdA > Eps && cdB < -Eps) || (cdA < -Eps && cdB > Eps));
        }

        private static double Cross(Point2 a, Point2 b, Point2 p)
            => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);

        private static double NormalizeDegrees(double value)
        {
            value %= 180.0;
            return value < 0.0 ? value + 180.0 : value;
        }

        private struct Vector2
        {
            public Vector2(double x, double y)
            {
                X = x;
                Y = y;
            }

            public double X;
            public double Y;
        }
    }
}
