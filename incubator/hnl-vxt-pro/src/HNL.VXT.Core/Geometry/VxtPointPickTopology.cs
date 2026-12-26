using System.Collections.Generic;
using System.Linq;

namespace HNL.VXT.Core.Geometry
{
    /// <summary>Traced regions have no source ObjectId. A stale pick may only be
    /// reused when actual read-only re-trace proves exact outer and hole topology.</summary>
    public static class VxtPointPickTopology
    {
        public static bool Equivalent(Boundary2 oldOuter,IReadOnlyList<Boundary2> oldHoles,
            Boundary2 newOuter,IReadOnlyList<Boundary2> newHoles)
        {
            return oldHoles!=null&&newHoles!=null&&
                !VxtBoundaryIdentity.ContainsDuplicate(oldHoles)&&!VxtBoundaryIdentity.ContainsDuplicate(newHoles)&&
                VxtBoundaryIdentity.Equivalent(oldOuter,newOuter)&&VxtBoundaryIdentity.SameSet(oldHoles,newHoles);
        }
        public static bool TraceConsistent(Boundary2 tracedOuter,IReadOnlyList<Boundary2> tracedHoles,
            Boundary2 fallbackOuter,IReadOnlyList<Boundary2> fallbackHoles)
        {
            // The initial source-loop fallback may recover omitted islands, but a
            // contradictory trace cannot be hidden behind same-layer closed loops.
            return tracedHoles!=null&&fallbackHoles!=null&&
                !VxtBoundaryIdentity.ContainsDuplicate(tracedHoles)&&!VxtBoundaryIdentity.ContainsDuplicate(fallbackHoles)&&
                VxtBoundaryIdentity.Equivalent(tracedOuter,fallbackOuter)&&
                tracedHoles.All(h=>fallbackHoles.Any(candidate=>VxtBoundaryIdentity.Equivalent(h,candidate)));
        }
    }
}
