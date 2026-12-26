using System;
using System.Linq;

namespace HNL.VXT.Core.Drafting
{
    /// <summary>No persistent or automatic approval. Actual sheet output requires
    /// explicit per-Create confirmation; framing-only is not blocked.</summary>
    public static class DraftCreateApproval
    {
        public static bool RequiresConfirmation(DraftPlan plan)
            => plan!=null&&plan.Paths.Any(p=>p.Kind==DraftKind.SheetCeiling||p.Kind==DraftKind.SheetA||p.Kind==DraftKind.SheetB);
        public static bool Confirm(DraftSettings settings,DraftPlan plan,Func<bool,bool> ask)
        {
            if(!RequiresConfirmation(plan))return true;
            return ask!=null&&ask(settings.Mode==DraftMode.ConcealedSheets
                ? plan.HasUnverifiedCrossSeams : settings.AllowCrossSeamsWithoutContinuousBacking);
        }
    }
}
