using System;

namespace HNL.VXT.Core.Geometry
{
    /// <summary>Point-pick identity is a live document and native database,
    /// not a managed database wrapper, filename, or persisted handle.</summary>
    public static class VxtPointPickIdentity
    {
        public static bool Matches(object ownerDocument, object currentDocument,
            IntPtr capturedNativeDatabase, IntPtr currentNativeDatabase, bool blockTableMatches)
            => ownerDocument != null && ReferenceEquals(ownerDocument,currentDocument) &&
               capturedNativeDatabase != IntPtr.Zero &&
               capturedNativeDatabase == currentNativeDatabase && blockTableMatches;
    }
}
