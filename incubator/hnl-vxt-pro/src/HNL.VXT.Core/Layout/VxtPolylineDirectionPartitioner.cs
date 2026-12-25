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
    public static class VxtPolylineDirectionPartitioner
    {
        private const double Eps = 1e-7;
        private const double MinSegmentLength = 1.0;

        public static IReadOnlyList<VxtLayoutRegion> Partition(
            Boundary2 boundary,
            IReadOnlyList<Point2> pathPoints,
            bool furringFromFarEdge = false)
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
