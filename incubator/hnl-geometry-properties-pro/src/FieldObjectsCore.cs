using System;
using System.Collections.Generic;
using System.Linq;
namespace HNL.HGP {
    public struct OutlinePoint {
        public readonly double X,Y;
        public OutlinePoint(double x,double y){if(double.IsNaN(x)||double.IsInfinity(x)||double.IsNaN(y)||double.IsInfinity(y))throw new ArgumentException("Nonfinite outline coordinate.");X=x;Y=y;}
    }
    public sealed class OutlineBox {
        public readonly double MinX,MinY,MaxX,MaxY;
        public OutlineBox(double minX,double minY,double maxX,double maxY){if(minX>maxX||minY>maxY)throw new ArgumentException("Invalid outline bounds.");new OutlinePoint(minX,minY);new OutlinePoint(maxX,maxY);MinX=minX;MinY=minY;MaxX=maxX;MaxY=maxY;}
        public static OutlineBox Bounds(IEnumerable<OutlinePoint> points){var a=points.ToArray();if(a.Length==0)throw new ArgumentException("Empty outline.");return new OutlineBox(a.Min(p=>p.X),a.Min(p=>p.Y),a.Max(p=>p.X),a.Max(p=>p.Y));}
        public OutlinePoint Center{get{return new OutlinePoint(MinX/2+MaxX/2,MinY/2+MaxY/2);}}
        public OutlineBox Expand(double margin){if(margin<=0||double.IsInfinity(margin)||double.IsNaN(margin))throw new ArgumentException("Invalid outline margin.");return new OutlineBox(MinX-margin,MinY-margin,MaxX+margin,MaxY+margin);}
        public OutlinePoint[] Corners(){return new[]{new OutlinePoint(MinX,MinY),new OutlinePoint(MaxX,MinY),new OutlinePoint(MaxX,MaxY),new OutlinePoint(MinX,MaxY)};}
        public bool Overlaps(OutlineBox b){return MinX<=b.MaxX&&MaxX>=b.MinX&&MinY<=b.MaxY&&MaxY>=b.MinY;}
    }
    public sealed class OutlineSegment {
        public readonly OutlinePoint Start,End;public readonly short Color;
        public OutlineSegment(OutlinePoint a,OutlinePoint b,short color){Start=a;End=b;Color=color;}
    }
    public static class OutlineCleanup {
        public static bool Release<T>(IList<T> owned,Func<T,bool> erase,Action<T> dispose){
            for(int i=owned.Count-1;i>=0;i--){T item=owned[i];bool erased=false;for(int attempt=0;attempt<2&&!erased;attempt++)try{erased=erase(item);}catch{}if(erased){owned.RemoveAt(i);dispose(item);}}return owned.Count==0;
        }
    }
    public sealed class OutlineBudget { readonly int cap; int used; public OutlineBudget(int cap){if(cap<=0)throw new ArgumentOutOfRangeException("cap");this.cap=cap;} public bool TryTake(){if(used>=cap)return false;used++;return true;} }
    public static class FieldOutline {
        public static double Margin(double viewHeight){if(double.IsNaN(viewHeight)||double.IsInfinity(viewHeight)||viewHeight<=0)throw new ArgumentException("Invalid view height.");return viewHeight/50.0;}
        static OutlinePoint Boundary(OutlineBox box,OutlinePoint toward){
            var c=box.Center;double dx=toward.X-c.X,dy=toward.Y-c.Y;
            double tx=dx==0?double.PositiveInfinity:(dx>0?box.MaxX-c.X:c.X-box.MinX)/Math.Abs(dx);
            double ty=dy==0?double.PositiveInfinity:(dy>0?box.MaxY-c.Y:c.Y-box.MinY)/Math.Abs(dy);
            double t=Math.Min(tx,ty);return new OutlinePoint(c.X+dx*t,c.Y+dy*t);
        }
        public static OutlineSegment Connect(OutlineBox source,OutlineBox target){if(source.Overlaps(target))return null;var a=Boundary(source,target.Center);var b=Boundary(target,source.Center);return new OutlineSegment(a,b,2);}
        static IEnumerable<OutlineSegment> BoxLines(OutlineBox box,short color){var c=box.Corners();for(int i=0;i<4;i++)yield return new OutlineSegment(c[i],c[(i+1)%4],color);}
        public static OutlineSegment[] Build(OutlineBox source,IEnumerable<OutlineBox> references,double viewHeight){
            double m=Margin(viewHeight);var src=source.Expand(m);var result=new List<OutlineSegment>(BoxLines(src,3));foreach(var b in references){var target=b.Expand(m);result.AddRange(BoxLines(target,1));var line=Connect(src,target);if(line!=null)result.Add(line);}return result.ToArray();
        }
    }
}
