using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.Core.Preview
{
    internal static class PolygonScanline
    {
        private const double Eps = 1e-8;

        public static IReadOnlyList<Segment2> ClipVertical(IReadOnlyList<Point2> polygon, double x)
            => ClipVertical(new[] { polygon }, x);

        public static IReadOnlyList<Segment2> ClipVertical(
            IEnumerable<IReadOnlyList<Point2>> polygons,
            double x)
        {
            var hits = new List<double>();
            foreach (var polygon in polygons ?? Enumerable.Empty<IReadOnlyList<Point2>>())
            {
                if (polygon == null || polygon.Count < 3) continue;
                for (var i = 0; i < polygon.Count; i++)
                {
                    var a = polygon[i];
                    var b = polygon[(i + 1) % polygon.Count];
                    var crosses = (a.X <= x && b.X > x) || (b.X <= x && a.X > x);
                    if (!crosses) continue;
                    var t = (x - a.X) / (b.X - a.X);
                    hits.Add(a.Y + t * (b.Y - a.Y));
                }
            }
            hits.Sort();
            return PairHits(hits, y => new Point2(x, y));
        }

        public static IReadOnlyList<Segment2> ClipHorizontal(IReadOnlyList<Point2> polygon, double y)
            => ClipHorizontal(new[] { polygon }, y);

        public static IReadOnlyList<Segment2> ClipHorizontal(
            IEnumerable<IReadOnlyList<Point2>> polygons,
            double y)
        {
            var hits = new List<double>();
            foreach (var polygon in polygons ?? Enumerable.Empty<IReadOnlyList<Point2>>())
            {
                if (polygon == null || polygon.Count < 3) continue;
                for (var i = 0; i < polygon.Count; i++)
                {
                    var a = polygon[i];
                    var b = polygon[(i + 1) % polygon.Count];
                    var crosses = (a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y);
                    if (!crosses) continue;
                    var t = (y - a.Y) / (b.Y - a.Y);
                    hits.Add(a.X + t * (b.X - a.X));
                }
            }
            hits.Sort();
            return PairHits(hits, x => new Point2(x, y));
        }

        public static IReadOnlyList<Segment2> ClipHorizontal(
            IReadOnlyList<Point2> outer,
            IEnumerable<IReadOnlyList<Point2>> holes,
            double y)
        {
            var source = ClipHorizontal(outer, y);
            var cuts = (holes ?? Enumerable.Empty<IReadOnlyList<Point2>>())
                .Where(h => h != null && h.Count >= 3)
                .SelectMany(h => ClipHorizontal(h, y))
                .ToList();

            return SubtractHorizontal(source, cuts, y);
        }

        private static IReadOnlyList<Segment2> SubtractHorizontal(
            IEnumerable<Segment2> source,
            IEnumerable<Segment2> cuts,
            double y)
        {
            var cutRanges = (cuts ?? Enumerable.Empty<Segment2>())
                .Select(s => Tuple.Create(
                    Math.Min(s.A.X, s.B.X),
                    Math.Max(s.A.X, s.B.X)))
                .Where(r => r.Item2 - r.Item1 > Eps)
                .OrderBy(r => r.Item1)
                .ToList();

            var result = new List<Segment2>();
            foreach (var segment in source ?? Enumerable.Empty<Segment2>())
            {
                var pieces = new List<Tuple<double, double>>
                {
                    Tuple.Create(
                        Math.Min(segment.A.X, segment.B.X),
                        Math.Max(segment.A.X, segment.B.X))
                };

                foreach (var cut in cutRanges)
                {
                    var next = new List<Tuple<double, double>>();
                    foreach (var piece in pieces)
                    {
                        var a = piece.Item1;
                        var b = piece.Item2;
                        var c = cut.Item1;
                        var d = cut.Item2;

                        if (d <= a + Eps || c >= b - Eps)
                        {
                            next.Add(piece);
                            continue;
                        }

                        if (c > a + Eps)
                            next.Add(Tuple.Create(a, Math.Min(b, c)));
                        if (d < b - Eps)
                            next.Add(Tuple.Create(Math.Max(a, d), b));
                    }

                    pieces = next;
                    if (pieces.Count == 0) break;
                }

                foreach (var piece in pieces)
                {
                    if (piece.Item2 - piece.Item1 <= Eps) continue;
                    result.Add(new Segment2(
                        new Point2(piece.Item1, y),
                        new Point2(piece.Item2, y)));
                }
            }

            return result;
        }

        public static IReadOnlyList<Segment2> ClipVertical(
            IReadOnlyList<Point2> outer,
            IEnumerable<IReadOnlyList<Point2>> holes,
            double x)
        {
            var source = ClipVertical(outer, x);
            var cuts = (holes ?? Enumerable.Empty<IReadOnlyList<Point2>>())
                .Where(h => h != null && h.Count >= 3)
                .SelectMany(h => ClipVertical(h, x))
                .ToList();

            return SubtractVertical(source, cuts, x);
        }

        private static IReadOnlyList<Segment2> SubtractVertical(
            IEnumerable<Segment2> source,
            IEnumerable<Segment2> cuts,
            double x)
        {
            var cutRanges = (cuts ?? Enumerable.Empty<Segment2>())
                .Select(s => Tuple.Create(
                    Math.Min(s.A.Y, s.B.Y),
                    Math.Max(s.A.Y, s.B.Y)))
                .Where(r => r.Item2 - r.Item1 > Eps)
                .OrderBy(r => r.Item1)
                .ToList();

            var result = new List<Segment2>();
            foreach (var segment in source ?? Enumerable.Empty<Segment2>())
            {
                var pieces = new List<Tuple<double, double>>
                {
                    Tuple.Create(
                        Math.Min(segment.A.Y, segment.B.Y),
                        Math.Max(segment.A.Y, segment.B.Y))
                };

                foreach (var cut in cutRanges)
                {
                    var next = new List<Tuple<double, double>>();
                    foreach (var piece in pieces)
                    {
                        var a = piece.Item1;
                        var b = piece.Item2;
                        var c = cut.Item1;
                        var d = cut.Item2;

                        if (d <= a + Eps || c >= b - Eps)
                        {
                            next.Add(piece);
                            continue;
                        }

                        if (c > a + Eps)
                            next.Add(Tuple.Create(a, Math.Min(b, c)));
                        if (d < b - Eps)
                            next.Add(Tuple.Create(Math.Max(a, d), b));
                    }

                    pieces = next;
                    if (pieces.Count == 0) break;
                }

                foreach (var piece in pieces)
                {
                    if (piece.Item2 - piece.Item1 <= Eps) continue;
                    result.Add(new Segment2(
                        new Point2(x, piece.Item1),
                        new Point2(x, piece.Item2)));
                }
            }

            return result;
        }

        private static IReadOnlyList<Segment2> PairHits(List<double> hits, Func<double, Point2> makePoint)
        {
            // The half-open test already handles shared vertices. Coincident hits
            // on a retraced clipping seam carry *two* crossings (even parity);
            // deduplicating one turns a void into filled material and loses a real span.
            var segments = new List<Segment2>();
            for (var i = 0; i + 1 < hits.Count; i += 2)
            {
                if (hits[i + 1] - hits[i] <= Eps) continue;
                var a = makePoint(hits[i]);
                var b = makePoint(hits[i + 1]);
                if (segments.Count > 0 && segments[segments.Count - 1].B.DistanceTo(a) <= Eps)
                    segments[segments.Count - 1] = new Segment2(segments[segments.Count - 1].A, b);
                else
                    segments.Add(new Segment2(a, b));
            }
            return segments;
        }
    }
}
