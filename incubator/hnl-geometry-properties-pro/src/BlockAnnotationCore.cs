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
