using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.AutoCAD
{
    /// <summary>
    /// Adapts a selected XC/XP block to a requested member length without blindly
    /// writing that length into every writable Double property. This specifically
    /// protects dynamic blocks that contain Array/Count/Spacing actions.
    /// </summary>
    internal static class VxtDynamicBlockAdapter
    {
        private static readonly Dictionary<string, string> PreferredProperties =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string InspectAndRemember(BlockReference br, string effectiveName)
        {
            if (br == null || string.IsNullOrWhiteSpace(effectiveName)) return string.Empty;
            var referenceLength = GetVisibleLength(br);
            var candidate = FindBestProperty(br, referenceLength);
            if (!string.IsNullOrWhiteSpace(candidate)) PreferredProperties[effectiveName] = candidate;
            else PreferredProperties.Remove(effectiveName);
            return candidate ?? string.Empty;
        }

        public static string ApplyMemberLength(BlockReference br, string effectiveName, double targetLength)
        {
            if (br == null || targetLength <= 1e-8) return "none";

            string preferred = null;
            if (!string.IsNullOrWhiteSpace(effectiveName))
                PreferredProperties.TryGetValue(effectiveName, out preferred);

            if (TrySetDynamicLength(br, targetLength, preferred, out var usedProperty))
            {
                if (!string.IsNullOrWhiteSpace(effectiveName) && !string.IsNullOrWhiteSpace(usedProperty))
                    PreferredProperties[effectiveName] = usedProperty;
                return "dynamic:" + usedProperty;
            }

            // If a dynamic block exposes Array/Count/Spacing controls but no unambiguous
            // member-length property, do not XScale it. Scaling the whole reference would also
            // stretch array pitch/offsets even though we did not directly modify those properties.
            // Returning "unchanged" tells Create to erase this trial BlockReference and fall back
            // to Polyline/MLINE geometry, which is safer than corrupting the user's block logic.
            if (IsArraySensitive(br)) return "unchanged";

            // Static or simple non-array block: local X scaling is a safe last resort.
            var currentLength = GetVisibleLength(br);
            if (currentLength > 1e-8)
            {
                try
                {
                    var scale = br.ScaleFactors;
                    var factor = targetLength / currentLength;
                    br.ScaleFactors = new Scale3d(scale.X * factor, scale.Y, scale.Z);
                    return "xscale";
                }
                catch
                {
                    // Caller may fall back to plain geometry if desired.
                }
            }

            return "unchanged";
        }

        // Draft wall members require a genuine dynamic distance property; unlike the
        // legacy member helper, there is no reference-X-scale fallback.
        internal static bool TryApplyWallDynamicLength(BlockReference br,double length,out string property)
            => TrySetDynamicLength(br,length,null,out property);

        public static bool IsArraySensitive(BlockReference br)
        {
            if (br == null) return false;
            try
            {
                if (!br.IsDynamicBlock) return false;
                foreach (DynamicBlockReferenceProperty prop in br.DynamicBlockReferencePropertyCollection)
                {
                    if (DynamicBlockPropertyPolicy.IsRisky(prop.PropertyName, SafeDescription(prop))) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TrySetDynamicLength(
            BlockReference br,
            double targetLength,
            string preferred,
            out string usedProperty)
        {
            usedProperty = string.Empty;
            try
            {
                if (!br.IsDynamicBlock) return false;
                var props = br.DynamicBlockReferencePropertyCollection
                    .Cast<DynamicBlockReferenceProperty>()
                    .Where(p => !p.ReadOnly && p.Value is double &&
                                !DynamicBlockPropertyPolicy.IsRisky(p.PropertyName, SafeDescription(p)))
                    .ToList();
                if (props.Count == 0) return false;

                DynamicBlockReferenceProperty chosen = null;
                if (!string.IsNullOrWhiteSpace(preferred))
                    chosen = props.FirstOrDefault(p =>
                        string.Equals(p.PropertyName, preferred, StringComparison.OrdinalIgnoreCase));

                if (chosen == null)
                {
                    var referenceLength = GetVisibleLength(br);
                    chosen = props
                        .Select(p => new
                        {
                            Property = p,
                            Score = DynamicBlockPropertyPolicy.ScoreLengthProperty(
                                p.PropertyName, SafeDescription(p), Convert.ToDouble(p.Value), referenceLength)
                        })
                        .Where(x => x.Score >= 45)
                        .OrderByDescending(x => x.Score)
                        .ThenBy(x => x.Property.PropertyName, StringComparer.OrdinalIgnoreCase)
                        .Select(x => x.Property)
                        .FirstOrDefault();
                }

                if (chosen == null) return false;
                chosen.Value = targetLength;
                usedProperty = chosen.PropertyName;
                try { br.RecordGraphicsModified(true); } catch { }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string FindBestProperty(BlockReference br, double referenceLength)
        {
            try
            {
                if (!br.IsDynamicBlock) return string.Empty;
                return br.DynamicBlockReferencePropertyCollection
                    .Cast<DynamicBlockReferenceProperty>()
                    .Where(p => !p.ReadOnly && p.Value is double)
                    .Select(p => new
                    {
                        Property = p,
                        Score = DynamicBlockPropertyPolicy.ScoreLengthProperty(
                            p.PropertyName, SafeDescription(p), Convert.ToDouble(p.Value), referenceLength)
                    })
                    .Where(x => x.Score >= 45)
                    .OrderByDescending(x => x.Score)
                    .ThenBy(x => x.Property.PropertyName, StringComparer.OrdinalIgnoreCase)
                    .Select(x => x.Property.PropertyName)
                    .FirstOrDefault() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static double GetVisibleLength(BlockReference br)
        {
            return TryGetAlignedBounds(br, out var bounds) ? bounds.MaxPoint.X - bounds.MinPoint.X : 0.0;
        }

        // Measure the evaluated reference in its longitudinal axes. Do not
        // project a WCS AABB into the block axis: rotation can inflate length.
        internal static bool TryGetAlignedBounds(BlockReference br, out Extents3d bounds)
        {
            bounds = default(Extents3d);
            try
            {
                if (br == null || Math.Abs(br.Normal.Z - 1.0) > 1e-8) return false;
                return TryGetAlignedEntityBounds(br, br.Position, br.Rotation, out bounds);
            }
            catch { return false; }
        }

        internal static bool TryGetAlignedEntityBounds(Entity entity, Point3d origin, double angle, out Extents3d bounds)
        {
            bounds = default(Extents3d);
            try
            {
                var inverse = Matrix3d.Rotation(-angle, Vector3d.ZAxis, origin);
                var actual = entity.GeometricExtents;
                if (VxtDynamicMemberAnchor.IsExactCardinalAngle(angle))
                {
                    // Cardinal rotation only permutes/sign-flips X/Y axes; the
                    // original evaluated WCS box transforms to an exact aligned box.
                    // No noncardinal approximate shortcut or dynamic clone needed.
                    var wc = new[]
                    {
                        new Point3d(actual.MinPoint.X, actual.MinPoint.Y, origin.Z).TransformBy(inverse),
                        new Point3d(actual.MaxPoint.X, actual.MinPoint.Y, origin.Z).TransformBy(inverse),
                        new Point3d(actual.MaxPoint.X, actual.MaxPoint.Y, origin.Z).TransformBy(inverse),
                        new Point3d(actual.MinPoint.X, actual.MaxPoint.Y, origin.Z).TransformBy(inverse)
                    };
                    bounds = new Extents3d(
                        new Point3d(wc.Min(p => p.X), wc.Min(p => p.Y), actual.MinPoint.Z),
                        new Point3d(wc.Max(p => p.X), wc.Max(p => p.Y), actual.MaxPoint.Z));
                }
                else
                {
                    using (var aligned = entity.GetTransformedCopy(inverse))
                        bounds = aligned.GeometricExtents;
                }
                if (!Finite(bounds.MinPoint.X) || !Finite(bounds.MaxPoint.X) ||
                    !Finite(bounds.MinPoint.Y) || !Finite(bounds.MaxPoint.Y) ||
                    bounds.MaxPoint.X <= bounds.MinPoint.X || bounds.MaxPoint.Y < bounds.MinPoint.Y) return false;

                // Reject a stale/undersized clone after dynamic evaluation.
                var z = origin.Z;
                var forward = inverse.Inverse();
                var corners = new[]
                {
                    new Point3d(bounds.MinPoint.X, bounds.MinPoint.Y, z).TransformBy(forward),
                    new Point3d(bounds.MaxPoint.X, bounds.MinPoint.Y, z).TransformBy(forward),
                    new Point3d(bounds.MaxPoint.X, bounds.MaxPoint.Y, z).TransformBy(forward),
                    new Point3d(bounds.MinPoint.X, bounds.MaxPoint.Y, z).TransformBy(forward)
                };
                const double eps = 1e-7;
                return Finite(actual.MinPoint.X) && Finite(actual.MaxPoint.X) &&
                       Finite(actual.MinPoint.Y) && Finite(actual.MaxPoint.Y) &&
                       actual.MinPoint.X >= corners.Min(p => p.X) - eps &&
                       actual.MaxPoint.X <= corners.Max(p => p.X) + eps &&
                       actual.MinPoint.Y >= corners.Min(p => p.Y) - eps &&
                       actual.MaxPoint.Y <= corners.Max(p => p.Y) + eps;
            }
            catch { return false; }
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        internal static bool TryAlignEvaluatedMember(BlockReference br, Point3d start, Point3d end,
            out string detail)
        {
            detail = "Không đọc được biên hình học Block sau khi thay đổi chiều dài.";
            try
            {
                if (!TryGetAlignedBounds(br, out var before)) return false;
                var origin = br.Position;
                var axis = end - start;
                var len = axis.Length;
                if (len <= VxtDynamicMemberAnchor.EndpointTolerance) return false;
                var dir = axis.GetNormal();
                // Aligned extents use the same WCS insertion point as the rotation pivot.
                var lo = before.MinPoint.X - origin.X;
                var hi = before.MaxPoint.X - origin.X;
                detail = "Chiều dài hình học " + (hi - lo).ToString("0.###") +
                         " / dự kiến " + len.ToString("0.###") + "; X-min " + lo.ToString("0.###") + ".";
                if (!VxtDynamicMemberAnchor.TryShift(lo, hi, len, out var shift)) return false;
                var properties = br.IsDynamicBlock
                    ? br.DynamicBlockReferencePropertyCollection.Cast<DynamicBlockReferenceProperty>()
                        .Select(p => new KeyValuePair<string, object>(p.PropertyName, p.Value)).ToArray()
                    : new KeyValuePair<string, object>[0];
                var scale = br.ScaleFactors;
                var angle = br.Rotation;
                // Only longitudinal translation; do not alter scale, angle, or property values.
                if (Math.Abs(shift) > 1e-8) br.Position = origin + dir * shift;
                if (!TryGetAlignedBounds(br, out var after)) return false;
                var now = br.Position;
                var postLo = after.MinPoint.X - now.X;
                var postHi = after.MaxPoint.X - now.X;
                var offset = (now - start).DotProduct(dir);
                var lateral = (now - start) - dir * offset;
                if (!VxtDynamicMemberAnchor.VerifyEndpoints(postLo, postHi, offset, len) ||
                    lateral.Length > VxtDynamicMemberAnchor.EndpointTolerance ||
                    Math.Abs((after.MinPoint.Y - now.Y) - (before.MinPoint.Y - origin.Y)) > VxtDynamicMemberAnchor.EndpointTolerance ||
                    Math.Abs((after.MaxPoint.Y - now.Y) - (before.MaxPoint.Y - origin.Y)) > VxtDynamicMemberAnchor.EndpointTolerance ||
                    !scale.Equals(br.ScaleFactors) || Math.Abs(angle - br.Rotation) > 1e-8)
                    return false;

                if (br.IsDynamicBlock)
                {
                    var final = br.DynamicBlockReferencePropertyCollection.Cast<DynamicBlockReferenceProperty>()
                        .Select(p => new KeyValuePair<string, object>(p.PropertyName, p.Value)).ToArray();
                    if (!properties.SequenceEqual(final)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        private static string SafeDescription(DynamicBlockReferenceProperty prop)
        {
            try { return prop.Description ?? string.Empty; }
            catch { return string.Empty; }
        }
    }
}
