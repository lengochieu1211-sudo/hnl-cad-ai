using System;
using System.Collections.Generic;
using System.Linq;
namespace HNL.HDP
{
    public sealed class ObservedExtent
    {
        public readonly double L,B,R,T;
        public ObservedExtent(double x,double y,double xx,double yy){
            if(!Rect.Finite(x)||!Rect.Finite(y)||!Rect.Finite(xx)||!Rect.Finite(yy))throw new ArgumentException("Extents không hợp lệ.");
            L=Math.Min(x,xx);B=Math.Min(y,yy);R=Math.Max(x,xx);T=Math.Max(y,yy);
        }
        public bool Overlaps(Rect r){const double e=1e-6;return L<=r.R+e&&R>=r.L-e&&B<=r.T+e&&T>=r.B-e;}
    }
    public enum ObservedStatus { Unknown, IntersectsExtent, VerifiedNoExtent }
    public sealed class ObservedModel
    {
        public readonly List<ObservedExtent> Extents;
        public readonly bool Complete;
        public readonly int UncertainCount;
        public ObservedModel(IEnumerable<ObservedExtent> extents,bool complete,int uncertain){
            Extents=(extents??new ObservedExtent[0]).ToList();Complete=complete;UncertainCount=uncertain;
        }
        public ObservedStatus Classify(Rect r){
            foreach(var e in Extents)if(e.Overlaps(r))return ObservedStatus.IntersectsExtent;
            return Complete?ObservedStatus.VerifiedNoExtent:ObservedStatus.Unknown;
        }
    }
    public static class SelectionPlanner
    {
        // Explicit deselection only: extents are informational, never auto-prune.
        public static Plan Filter(Plan source,IEnumerable<string> excluded){
            var skip=new HashSet<string>(excluded??new string[0],StringComparer.Ordinal);
            var actual=new HashSet<string>(source.Sheets.Where(s=>!s.Index).Select(s=>s.ID),StringComparer.Ordinal);
            if(skip.Any(id=>!actual.Contains(id)))throw new ArgumentException("Khu bị loại không còn thuộc phương án.");
            var selected=source.Sheets.Where(s=>s.Index||!skip.Contains(s.ID)).ToList();
            if(!selected.Any(s=>!s.Index))throw new ArgumentException("Chọn ít nhất một khu.");
            return new Plan(source.Bounds,source.PaperWidth,source.PaperHeight,source.Columns,source.Rows,selected,source.Settings);
        }
    }
}