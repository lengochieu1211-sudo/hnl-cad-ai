using System;

namespace HNL.VXT.Core.Geometry
{
    /// <summary>Longitudinal-only anchoring after evaluating a member's actual geometry.</summary>
    public static class VxtDynamicMemberAnchor
    {
        public const double EndpointTolerance = 0.1;

        // Exact remainder only, so even a very small noncardinal angle must
        // use the actual transformed-copy measurement instead.
        public static bool IsExactCardinalAngle(double angle)
            => Finite(angle) && Math.IEEERemainder(angle, Math.PI * 0.5) == 0.0;

        public static bool TryShift(double evaluatedMin, double evaluatedMax, double targetLength, out double shift)
        {
            shift = 0.0;
            if (!Finite(evaluatedMin) || !Finite(evaluatedMax) || !Finite(targetLength) ||
                targetLength <= EndpointTolerance || evaluatedMax <= evaluatedMin ||
                Math.Abs((evaluatedMax - evaluatedMin) - targetLength) > EndpointTolerance)
                return false;
            shift = -evaluatedMin;
            return Finite(shift);
        }

        public static bool VerifyEndpoints(double evaluatedMin, double evaluatedMax,
            double insertionOffset, double targetLength)
        {
            return Finite(evaluatedMin) && Finite(evaluatedMax) &&
                   Finite(insertionOffset) && Finite(targetLength) && targetLength > EndpointTolerance &&
                   Math.Abs(insertionOffset + evaluatedMin) <= EndpointTolerance &&
                   Math.Abs(insertionOffset + evaluatedMax - targetLength) <= EndpointTolerance;
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
