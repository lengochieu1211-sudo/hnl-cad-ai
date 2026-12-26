using System;

namespace HNL.VXT.Core.Geometry
{
    // HCF works in millimetres. Warning mode may retain only a finite,
    // plausibly bounded profile with its independent longitudinal anchor proven.
    // 2m transverse/vertical reach is deliberately much larger than XC/XP profiles,
    // but rejects broken/remote geometry and never relaxes the 0.1mm length gate.
    public static class VxtMemberWarningPolicy
    {
        private const double MaxProfileReach = 2000.0;
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        public static bool IsFiniteOrdered(double min, double max)
            => Finite(min) && Finite(max) && max >= min;
        public static bool IsBoundedAlignedGeometry(double expectedLength, double measuredLength,
            double yMin, double yMax, double zMin, double zMax)
            => Finite(expectedLength) && expectedLength > VxtDynamicMemberAnchor.EndpointTolerance &&
               Finite(measuredLength) && Math.Abs(measuredLength - expectedLength) <=
                   VxtDynamicMemberAnchor.EndpointTolerance &&
               IsFiniteOrdered(yMin, yMax) && IsFiniteOrdered(zMin, zMax) &&
               Math.Max(Math.Abs(yMin), Math.Abs(yMax)) <= MaxProfileReach &&
               Math.Max(Math.Abs(zMin), Math.Abs(zMax)) <= MaxProfileReach;
    }
}
