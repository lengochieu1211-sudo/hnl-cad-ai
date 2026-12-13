// NET45-only compatibility for the canonical Array.Empty<T>() calls.
// Match the framework API: return one cached zero-length array per closed T.
namespace HNL.VXT.Core.Compatibility
{
    public static class LegacyArray
    {
        private static class Cache<T>
        {
            internal static readonly T[] Items = new T[0];
        }

        public static T[] Empty<T>() => Cache<T>.Items;
    }
}
