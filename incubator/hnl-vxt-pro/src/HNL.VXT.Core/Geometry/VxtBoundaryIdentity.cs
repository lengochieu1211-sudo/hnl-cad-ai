using System;
using System.Collections.Generic;
using System.Linq;

namespace HNL.VXT.Core.Geometry
{
    /// <summary>Compare actual sampled loops, independent of starting vertex and winding.
    /// Bounds and area alone are not identity (opposite notches may have equal area).</summary>
    public static class VxtBoundaryIdentity
    {
        public const double CoordinateTolerance = 0.001;

        public static bool Equivalent(Boundary2 a, Boundary2 b, double tolerance = CoordinateTolerance)
        {
            if (a == null || b == null || tolerance <= 0 || !VxtGridWorkloadGuard.Finite(tolerance)) return false;
            var ab = a.GetBounds(); var bb = b.GetBounds();
            if (!Near(ab.Min,bb.Min,tolerance) || !Near(ab.Max,bb.Max,tolerance)) return false;
            var av = Normalize(a.Vertices,tolerance);
            var bv = Normalize(b.Vertices,tolerance);
            if (av.Count < 3 || av.Count != bv.Count) return false;
            for (var start = 0; start < bv.Count; start++)
            {
                if (!Near(av[0],bv[start],tolerance)) continue;
                if (Matches(av,bv,start,1,tolerance) || Matches(av,bv,start,-1,tolerance)) return true;
            }
            return false;
        }

        public static bool ContainsDuplicate(IReadOnlyList<Boundary2> loops)
        {
            if (loops == null) return false;
            for (var i = 0; i < loops.Count; i++)
                for (var j = 0; j < i; j++)
                    if (Equivalent(loops[i],loops[j])) return true;
            return false;
        }

        public static bool SameSet(IReadOnlyList<Boundary2> saved, IReadOnlyList<Boundary2> current)
        {
            if (saved == null || current == null || saved.Count != current.Count) return false;
            var used = new bool[current.Count];
            foreach (var old in saved)
            {
                var found = false;
                for (var j = 0; j < current.Count; j++)
                {
                    if (used[j] || !Equivalent(old,current[j])) continue;
                    used[j]=true; found=true; break;
                }
                if (!found) return false;
            }
            return true;
        }

        private static bool Matches(IReadOnlyList<Point2> a,IReadOnlyList<Point2> b,int start,int step,double tol)
        {
            for (var i = 0; i < a.Count; i++)
            {
                var k = (start + i*step + b.Count) % b.Count;
                if (!Near(a[i],b[k],tol)) return false;
            }
            return true;
        }

        private static List<Point2> Normalize(IReadOnlyList<Point2> vertices,double tol)
        {
            var list = new List<Point2>();
            foreach (var p in vertices)
                if (list.Count==0 || !Near(list[list.Count-1],p,tol)) list.Add(p);
            if (list.Count>1 && Near(list[0],list[list.Count-1],tol)) list.RemoveAt(list.Count-1);
            var changed=true;
            while(changed && list.Count>3)
            {
                changed=false;
                for(var i=0;i<list.Count;i++)
                {
                    var a=list[(i+list.Count-1)%list.Count];
                    var b=list[i];var c=list[(i+1)%list.Count];
                    var dx=c.X-a.X;var dy=c.Y-a.Y;
                    var len2=dx*dx+dy*dy;
                    if(len2<=tol*tol || !VxtGridWorkloadGuard.Finite(len2)) continue;
                    var projection=((b.X-a.X)*dx+(b.Y-a.Y)*dy)/len2;
                    if(projection<0 || projection>1) continue;
                    var near=new Point2(a.X+projection*dx,a.Y+projection*dy);
                    if(!Near(near,b,tol)) continue;
                    list.RemoveAt(i);changed=true;break;
                }
            }
            return list;
        }

        private static bool Near(Point2 a,Point2 b,double tol)
            => Math.Abs(a.X-b.X)<=tol && Math.Abs(a.Y-b.Y)<=tol && a.DistanceTo(b)<=tol;
    }
}
