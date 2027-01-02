using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
namespace HNL.HGP {
    public struct TagRect {
        public readonly double Left,Bottom,Right,Top;
        public TagRect(double l,double b,double r,double t){if(new[]{l,b,r,t}.Any(x=>double.IsNaN(x)||double.IsInfinity(x))||r<l||t<b)throw new ArgumentException(HgpText.T("Khung ký hiệu không hợp lệ.","Invalid annotation frame."));Left=l;Bottom=b;Right=r;Top=t;}
        public TagRect Move(double x,double y){return new TagRect(Left+x,Bottom+y,Right+x,Top+y);}
        public bool Clear(TagRect other,double gap){return Right+gap<=other.Left||other.Right+gap<=Left||Top+gap<=other.Bottom||other.Top+gap<=Bottom;}
    }
    public sealed class TagPosition {
        public readonly double X,Y;public readonly TagRect Rect;
        public TagPosition(double x,double y,TagRect rect){X=x;Y=y;Rect=rect;}
    }
    public static class TagPlacement {
        public static TagPosition Place(TagRect rect,IEnumerable<TagRect> occupied,double height){
            if(double.IsNaN(height)||double.IsInfinity(height)||height<=0)throw new ArgumentException(HgpText.T("Chiều cao ký hiệu không hợp lệ.","Invalid annotation height."));var items=occupied.ToArray();double margin=Math.Max(0.85*height,0.01),sx=rect.Right-rect.Left+margin,sy=rect.Top-rect.Bottom+margin;
            Func<TagRect,bool> clear=r=>items.All(x=>r.Clear(x,margin));
            if(clear(rect))return new TagPosition(0,0,rect);
            for(int radius=1;radius<=32;radius++){int x=radius,y=0;for(int j=0;j<8*radius;j++){double dx=x*sx,dy=y*sy;var trial=rect.Move(dx,dy);if(clear(trial))return new TagPosition(dx,dy,trial);
                    if(x==radius&&y<radius)y++;else if(y==radius&&x> -radius)x--;else if(x== -radius&&y> -radius)y--;else x++;}}
            double right=Math.Max(rect.Right,items.Max(x=>x.Right)),offset=right-rect.Left+margin;var fallback=rect.Move(offset,0);
            // Floating-point cancellation near large CAD coordinates must not silently overlap.
            if(!clear(fallback)){offset+=Math.Max(margin,Math.Abs(right)*1e-12);fallback=rect.Move(offset,0);}
            if(!clear(fallback))throw new InvalidOperationException(HgpText.T("Không xác minh được vị trí không chồng lấn.","Unable to verify non-overlapping position."));return new TagPosition(offset,0,fallback);
        }
    }
    // Per-export append-only grid. Queries are conservative; final decisions still
    // use exact TagRect.Clear with identical margin and candidate order. Oversized
    // or extreme CAD coordinates fall back to full scanning, never a missed collision.
    public sealed class TagPlacementIndex {
        readonly List<TagRect> all=new List<TagRect>();readonly List<int> oversized=new List<int>();
        readonly Dictionary<Tuple<long,long>,List<int>> cells=new Dictionary<Tuple<long,long>,List<int>>();
        readonly Dictionary<TagRect,int> rejectedPrefix=new Dictionary<TagRect,int>();readonly double height,margin,cell;
        double rightmost=double.NegativeInfinity;public long Checks{get;private set;}public int Count{get{return all.Count;}}
        public TagPlacementIndex(double h){if(double.IsNaN(h)||double.IsInfinity(h)||h<=0)throw new ArgumentException(HgpText.T("Chiều cao ký hiệu không hợp lệ.","Invalid annotation height."));height=h;margin=Math.Max(.85*h,.01);cell=Math.Max(16*h,.01);}
        bool Range(TagRect r,double gap,out long x0,out long x1,out long y0,out long y1){
            x0=x1=y0=y1=0;double max=Math.Max(Math.Max(Math.Abs(r.Left),Math.Abs(r.Right)),Math.Max(Math.Abs(r.Bottom),Math.Abs(r.Top)));
            double pad=gap+Math.Max(cell*1e-9,max*1e-12);double a=(r.Left-pad)/cell,b=(r.Right+pad)/cell,c=(r.Bottom-pad)/cell,d=(r.Top+pad)/cell;
            if(new[]{a,b,c,d}.Any(v=>double.IsNaN(v)||double.IsInfinity(v)||Math.Abs(v)>1e12))return false;
            x0=(long)Math.Floor(a);x1=(long)Math.Floor(b);y0=(long)Math.Floor(c);y1=(long)Math.Floor(d);
            return x1>=x0&&y1>=y0&&x1-x0<4096&&y1-y0<4096&&(x1-x0+1)*(y1-y0+1)<=4096;
        }
        public void Add(TagRect r){int id=all.Count;all.Add(r);rightmost=Math.Max(rightmost,r.Right);long x0,x1,y0,y1;
            if(!Range(r,0,out x0,out x1,out y0,out y1)){oversized.Add(id);return;}for(long x=x0;x<=x1;x++)for(long y=y0;y<=y1;y++){var k=Tuple.Create(x,y);List<int> bucket;if(!cells.TryGetValue(k,out bucket)){bucket=new List<int>();cells.Add(k,bucket);}bucket.Add(id);}}
        bool Test(TagRect r,int id,double gap){Checks++;return r.Clear(all[id],gap);}
        public bool Clear(TagRect r,double gap){long x0,x1,y0,y1;if(!Range(r,Math.Max(gap,0),out x0,out x1,out y0,out y1)){for(int i=0;i<all.Count;i++)if(!Test(r,i,gap))return false;return true;}
            foreach(int id in oversized)if(!Test(r,id,gap))return false;var seen=new HashSet<int>();for(long x=x0;x<=x1;x++)for(long y=y0;y<=y1;y++){List<int> bucket;if(cells.TryGetValue(Tuple.Create(x,y),out bucket))foreach(int id in bucket)if(seen.Add(id)&&!Test(r,id,gap))return false;}return true;}
        public TagPosition Place(TagRect rect){
            int prefix=0;rejectedPrefix.TryGetValue(rect,out prefix);int candidate=0;
            if(prefix==0&&Clear(rect,margin))return new TagPosition(0,0,rect);
            double sx=rect.Right-rect.Left+margin,sy=rect.Top-rect.Bottom+margin;
            for(int radius=1;radius<=32;radius++){int x=radius,y=0;for(int j=0;j<8*radius;j++){candidate++;if(candidate>=prefix){double dx=x*sx,dy=y*sy;var trial=rect.Move(dx,dy);if(Clear(trial,margin)){if(rejectedPrefix.Count<10000||rejectedPrefix.ContainsKey(rect))rejectedPrefix[rect]=candidate;return new TagPosition(dx,dy,trial);}}
                if(x==radius&&y<radius)y++;else if(y==radius&&x> -radius)x--;else if(x== -radius&&y> -radius)y--;else x++;}}
            if(rejectedPrefix.Count<10000||rejectedPrefix.ContainsKey(rect))rejectedPrefix[rect]=candidate+1;
            double right=Math.Max(rect.Right,rightmost),offset=right-rect.Left+margin;var fallback=rect.Move(offset,0);
            if(!Clear(fallback,margin)){offset+=Math.Max(margin,Math.Abs(right)*1e-12);fallback=rect.Move(offset,0);}
            if(!Clear(fallback,margin))throw new InvalidOperationException(HgpText.T("Không xác minh được vị trí không chồng lấn.","Unable to verify non-overlapping position."));
            return new TagPosition(offset,0,fallback);
        }
    }
    public sealed class TktTextMeasureCache {
        readonly Func<string,double> width;readonly Func<string,double,double> height;readonly Dictionary<string,double> widths=new Dictionary<string,double>(StringComparer.Ordinal);
        readonly Dictionary<Tuple<string,double>,double> heights=new Dictionary<Tuple<string,double>,double>();
        public int WidthCalls{get;private set;}public int HeightCalls{get;private set;}public int WidthHits{get;private set;}public int HeightHits{get;private set;}
        public TktTextMeasureCache(Func<string,double> w,Func<string,double,double> h){width=w;height=h;}
        public double Width(string text){text=text??"";double v;if(widths.TryGetValue(text,out v)){WidthHits++;return v;}WidthCalls++;v=width(text);if(widths.Count<50000)widths[text]=v;return v;}
        public double Height(string text,double available){text=text??"";var key=Tuple.Create(text,available);double v;if(heights.TryGetValue(key,out v)){HeightHits++;return v;}HeightCalls++;v=height(text,available);if(heights.Count<50000)heights[key]=v;return v;}
    }
    public static class BlockAnnotation {
        static readonly string[] Ids={"STT","TEN","DT","CD","TT"};
        static readonly string[] Headers={"STT","TÊN","DIỆN TÍCH","CHIỀU DÀI","THỂ TÍCH"};
        static readonly string[] Tags={"STT","TEN","DIENTICH","CHIEUDAI","THETICH"};
        static readonly string[] Rules={"*STT*,*SỐ TT*","*TEN*,*TÊN*","*DT*,*DIENTICH*","*CD*,*CHIEUDAI*","*TT*,*THETICH*"};
        public static TktColumn[] Defaults(){return Ids.Select((id,i)=>new TktColumn(id,Headers[i],tag:Tags[i])).ToArray();}
        static bool Match(string value,string pattern){return Regex.IsMatch(value,"^"+Regex.Escape(pattern).Replace("\\*",".*")+"$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);}
        public static TktColumn[] Sample(IEnumerable<FormulaAttribute> attributes){
            var order=new List<string>();var values=new Dictionary<string,TktColumn>();int idx=0;
            foreach(var attr in attributes){int n=Array.FindIndex(Rules,x=>x.Split(',').Any(p=>Match(attr.Tag,p)));string id=n>=0?Ids[n]:idx<5?"CUST"+(++idx).ToString(CultureInfo.InvariantCulture):null;if(id==null)continue;
                if(!values.ContainsKey(id))order.Add(id);values[id]=new TktColumn(id,n>=0?Headers[n]:attr.Tag,n>=0?"":attr.Text,false,attr.Tag);}
            return order.OrderBy(id=>id=="STT"?0:1).Select(id=>values[id]).ToArray();
        }
        public static TktColumn[] Validate(IEnumerable<TktColumn> columns,IEnumerable<FormulaAttribute> sample=null){
            var a=columns.ToArray();if(!a.Any(c=>c.Id!="LAYER")||a.Length>11||a.Any(c=>!TktTable.ColumnIds.Contains(c.Id)||string.IsNullOrWhiteSpace(c.Header)||c.Formula)||a.Select(c=>c.Id).Distinct().Count()!=a.Length)throw new ArgumentException(HgpText.T("Cột ký hiệu không hợp lệ.","Invalid annotation column."));
            var tags=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var sampleTags=sample==null?null:new HashSet<string>(sample.Select(s=>s.Tag),StringComparer.OrdinalIgnoreCase);
            var result=new List<TktColumn>();foreach(var c in a){if(c.Id=="LAYER"){result.Add(c);continue;}int n=Array.IndexOf(Ids,c.Id);string tag=sample==null&&n>=0?Tags[n]:c.Tag;
                // A table STT is a sequence, never a required sample attribute.
                // Link/write an optional existing STT ATT only when the mapping exists.
                if(c.Id=="STT"&&sampleTags!=null&&(string.IsNullOrWhiteSpace(tag)||!sampleTags.Contains(tag))){
                    result.Add(new TktColumn(c.Id,c.Header,c.Custom,false,""));continue;
                }
                if(string.IsNullOrWhiteSpace(tag)||tag.Any(ch=>char.IsWhiteSpace(ch)||ch=='!')||!tags.Add(tag)||sampleTags!=null&&!sampleTags.Contains(tag))throw new ArgumentException(HgpText.T("TAG thiếu, trùng, không hợp lệ hoặc không có trong Block mẫu: ","Missing, duplicate, invalid or absent TAG in sample block: ")+tag);
                result.Add(new TktColumn(c.Id,c.Header,c.Custom,false,tag));}
            return result.ToArray();
        }
        public static TktColumn[] TableColumns(IEnumerable<TktColumn> columns){return columns.Select(c=>new TktColumn(c.Id,c.Header,c.Custom)).ToArray();}
    }
}
