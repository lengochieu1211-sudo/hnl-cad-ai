using HNL.VXT.Core.Drafting;
namespace HNL.VXT.UI.Hosting
{
    // Optional extension; no legacy ceiling contract change.
    public interface IVxtDraftHost
    {
        void RequestDraft(DraftSettings settings, bool create);
        void ClearDraft(bool eraseNative=true);
    }
}
