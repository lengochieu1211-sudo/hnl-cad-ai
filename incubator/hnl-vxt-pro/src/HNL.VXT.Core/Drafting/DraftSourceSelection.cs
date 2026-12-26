using System;
using System.Collections.Generic;

namespace HNL.VXT.Core.Drafting
{
    /// <summary>Deduplicate by object identity, not geometry. Previously captured roles
    /// retain their original meaning; distinct entities still require full validation.</summary>
    public sealed class DraftSourceSelection<T>
    {
        private readonly HashSet<T> captured;
        private readonly HashSet<T> picked;
        public int AlreadyCaptured { get; private set; }
        public int DuplicateInPick { get; private set; }
        public DraftSourceSelection(IEnumerable<T> prior, IEqualityComparer<T> comparer=null)
        {
            captured=new HashSet<T>(prior??Array.Empty<T>(),comparer);
            picked=new HashSet<T>(comparer);
        }
        public bool Accept(T id)
        {
            if(captured.Contains(id)){AlreadyCaptured++;return false;}
            if(!picked.Add(id)){DuplicateInPick++;return false;}
            return true;
        }
    }
}
