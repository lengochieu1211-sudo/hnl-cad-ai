using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
namespace HNL.HGP {
    // One documented regeneration at transaction-table completion; no second GenerateLayout.
    public static class TktTableRegeneration {
        public static void Apply(Action<bool> suppress,Action edit,Action<bool> beforeRestore,Action afterRestore){
            suppress(true);bool complete=false;
            try{edit();complete=true;}finally{try{beforeRestore(complete);}finally{suppress(false);}}
            afterRestore();
        }
    }
    public sealed class FormulaAttribute {
        public readonly string Tag,Text;public readonly ulong ObjectId;
        public FormulaAttribute(string tag,string text,ulong id){Tag=(tag??"").Trim();Text=text??"";ObjectId=id;}
    }
    public sealed class FormulaResult {
        public readonly double Value;public readonly string Field;
        internal FormulaResult(double value,string field){Value=value;Field=field;}
    }
    public static class TktFormula {
        static bool Number(string text,out double n){text=(text??"").Trim().Replace(',','.');return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!double.IsNaN(n)&&!double.IsInfinity(n);}
        public static FormulaResult Compute(string expression,IEnumerable<FormulaAttribute> attrs,bool link,bool syntaxOnly=false){
            var p=new Parser(expression,attrs,link,syntaxOnly);double v=p.Expression(0);p.Space();if(p.Pos!=p.Text.Length)throw new FormatException(HgpText.T("Ký tự dư trong công thức.","Extra characters in formula."));
            return new FormulaResult(v,link?"%<\\AcExpr "+p.Code+" \\f \"%lu2%pr4\">%":null);
        }
        sealed class Parser {
            internal readonly string Text;internal int Pos;internal readonly StringBuilder Code=new StringBuilder();readonly Dictionary<string,FormulaAttribute> attrs;readonly bool link,syntaxOnly;int tokens;
            internal Parser(string text,IEnumerable<FormulaAttribute> list,bool link,bool syntaxOnly){Text=text??"";if(Text.Trim().Length==0||Text.Length>4096)throw new FormatException(HgpText.T("Công thức trống hoặc quá dài.","Formula is empty or too long."));attrs=new Dictionary<string,FormulaAttribute>(StringComparer.OrdinalIgnoreCase);foreach(var item in list){if(item.Tag.Length>0&&!attrs.ContainsKey(item.Tag))attrs.Add(item.Tag,item);}this.link=link;this.syntaxOnly=syntaxOnly;}
            internal void Space(){while(Pos<Text.Length&&(Text[Pos]==' '||Text[Pos]=='\t')){Pos++;Code.Append(' ');}}
            char Peek(){Space();return Pos<Text.Length?Text[Pos]:'\0';}
            bool Take(char c){if(Peek()!=c)return false;Pos++;Code.Append(c);return true;}
            static double Finite(double x){if(double.IsNaN(x)||double.IsInfinity(x))throw new ArithmeticException(HgpText.T("Kết quả ngoài phạm vi.","Result out of range."));return x;}
            internal double Expression(int depth){double v=Term(depth);while(true){if(Take('+'))v=Finite(v+Term(depth));else if(Take('-'))v=Finite(v-Term(depth));else return v;}}
            double Term(int depth){double v=Factor(depth);while(true){if(Take('*'))v=Finite(v*Factor(depth));else if(Take('/')){double r=Factor(depth);if(Math.Abs(r)<=1e-12){if(!syntaxOnly)throw new DivideByZeroException(HgpText.T("Chia cho 0.","Division by zero."));v=0;}else v=Finite(v/r);}else return v;}}
            double Factor(int depth){if(depth>64||++tokens>2048)throw new FormatException(HgpText.T("Công thức quá phức tạp.","Formula is too complex."));if(Take('+'))return Factor(depth+1);if(Take('-'))return -Factor(depth+1);
                if(Take('(')){double n=Expression(depth+1);if(!Take(')'))throw new FormatException(HgpText.T("Thiếu ngoặc đóng.","Missing closing parenthesis."));return n;}
                if(Peek()=='['){int start=++Pos;while(Pos<Text.Length&&Text[Pos]!=']')Pos++;if(Pos==Text.Length)throw new FormatException(HgpText.T("Thiếu dấu ] trong TAG.","Missing closing bracket in TAG."));string tag=Text.Substring(start,Pos-start).Trim();Pos++;FormulaAttribute a;if(!attrs.TryGetValue(tag,out a))throw new FormatException(HgpText.T("Không tìm thấy TAG [","TAG not found [")+tag+"].");double n;if(!Number(a.Text,out n))throw new FormatException("TAG ["+tag+HgpText.T("] không phải số.","] is not numeric."));if(link){if(a.ObjectId==0)throw new FormatException(HgpText.T("TAG chưa có ObjectId.","TAG has no ObjectId."));Code.Append("%<\\AcObjProp Object(%<\\_ObjId ").Append(a.ObjectId.ToString(CultureInfo.InvariantCulture)).Append(">%).TextString>%");}return n;}
                int s=Pos;while(Pos<Text.Length&&((Text[Pos]>='0'&&Text[Pos]<='9')||Text[Pos]=='.'||Text[Pos]==','))Pos++;if(s==Pos)throw new FormatException(HgpText.T("Thiếu toán hạng hoặc ký tự không hợp lệ.","Missing operand or invalid character."));string literal=Text.Substring(s,Pos-s);double x;if(!Number(literal,out x))throw new FormatException(HgpText.T("Số không hợp lệ.","Invalid number."));Code.Append(literal.Replace(',','.'));return x;
            }
        }
    }
    public sealed class TktSortRow {
        public readonly string Key,Layer;public readonly double X,Y;public readonly object[] Values;
        public TktSortRow(string key,string layer,double x,double y,object[] values){if(double.IsNaN(x)||double.IsNaN(y)||double.IsInfinity(x)||double.IsInfinity(y))throw new ArgumentException("Invalid coordinates.");Key=key;Layer=layer??"";X=x;Y=y;Values=values;}
    }
    public static class TktResourceNames {
        public static string Next(string prefix,Func<string,bool> exists){if(string.IsNullOrWhiteSpace(prefix)||exists==null)throw new ArgumentException(HgpText.T("Tiền tố tài nguyên không hợp lệ.","Invalid resource prefix."));for(int i=1;i<=1000000;i++){string name=prefix+i.ToString(CultureInfo.InvariantCulture);if(!exists(name))return name;}throw new InvalidOperationException(HgpText.T("Không tìm được tên tài nguyên trống.","No unused resource name found."));}
        public static string BlockPrefix(IEnumerable<string> ids){var a=ids.Where(x=>x!="LAYER").ToArray();if(a.Length==0||a.Any(x=>!TktTable.ColumnIds.Contains(x))||a.Distinct().Count()!=a.Length)throw new ArgumentException(HgpText.T("Cột ký hiệu không hợp lệ.","Invalid annotation column."));return "AP_BLK_V101_"+string.Concat(a)+"_";}
    }
    public sealed class TktSortKey {public readonly int Index;public readonly bool Descending;public TktSortKey(int i,bool down){Index=i;Descending=down;}}
    public static class TktSort {
        static bool Digit(char c){return c>='0'&&c<='9';}
        public static int Natural(string a,string b){
            a=(a??"").ToUpperInvariant();b=(b??"").ToUpperInvariant();int i=0,j=0;
            while(i<a.Length&&j<b.Length){if(Digit(a[i])&&Digit(b[j])){int s=i,t=j;while(i<a.Length&&Digit(a[i]))i++;while(j<b.Length&&Digit(b[j]))j++;string x=a.Substring(s,i-s),y=b.Substring(t,j-t),u=x.TrimStart('0'),v=y.TrimStart('0');int c=u.Length.CompareTo(v.Length);if(c==0)c=string.CompareOrdinal(u,v);if(c==0)c=x.Length.CompareTo(y.Length);if(c!=0)return c;}
                else{int c=a[i++].CompareTo(b[j++]);if(c!=0)return c;}}
            return (a.Length-i).CompareTo(b.Length-j);
        }
        static bool Numeric(object v,out double n){n=0;if(v is double||v is int||v is long||v is float||v is decimal){n=Convert.ToDouble(v,CultureInfo.InvariantCulture);return !double.IsNaN(n)&&!double.IsInfinity(n);}string s=v as string;return s!=null&&double.TryParse(s.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!double.IsNaN(n)&&!double.IsInfinity(n);}
        public static int Compare(object a,object b){double n,m;bool an=Numeric(a,out n),bn=Numeric(b,out m);if(an&&bn)return n.CompareTo(m);if(an!=bn)return an?-1:1;return Natural(Convert.ToString(a,CultureInfo.InvariantCulture),Convert.ToString(b,CultureInfo.InvariantCulture));}
        public static TktSortRow[] Sort(IEnumerable<TktSortRow> rows,IEnumerable<TktSortKey> keys,bool groupLayer){
            var a=rows.ToArray();var k=keys.Take(4).ToArray();if(k.Length>3)throw new ArgumentException(HgpText.T("Tối đa 3 cấp sắp xếp.","Maximum 3 sort levels."));
            if(k.Length==0)return Nearest(a,groupLayer);
            if(k.Any(x=>x.Index<0||a.Any(r=>r.Values==null||x.Index>=r.Values.Length)))throw new ArgumentException("Sort key unavailable.");
            var indexed=a.Select((r,i)=>Tuple.Create(r,i)).ToList();
            indexed.Sort((x,y)=>{int cmp=groupLayer?Compare(x.Item1.Layer,y.Item1.Layer):0;if(cmp!=0)return cmp;foreach(var key in k){cmp=Compare(x.Item1.Values[key.Index],y.Item1.Values[key.Index]);if(cmp!=0)return key.Descending?-Math.Sign(cmp):Math.Sign(cmp);}return x.Item2.CompareTo(y.Item2);});
            return indexed.Select(x=>x.Item1).ToArray();
        }
        public static TktSortRow[] NearestBaseline(TktSortRow[] a,bool grouped){
            if(a.Length>10000)throw new ArgumentException(HgpText.T("Tập quá lớn cho gần nhất; chọn khóa sắp xếp.","Selection is too large for nearest sort; choose sort keys."));
            var indexed=a.Select((r,i)=>Tuple.Create(r,i));var result=new List<TktSortRow>();
            foreach(var group in indexed.GroupBy(x=>grouped?x.Item1.Layer:"ALL",StringComparer.Ordinal).OrderBy(x=>x.Key,StringComparer.Ordinal)){
                var list=group.OrderByDescending(x=>x.Item1.Y).ThenBy(x=>x.Item1.X).ThenBy(x=>x.Item2).ToList();
                var last=list[0];list.RemoveAt(0);result.Add(last.Item1);
                while(list.Count>0){int next=0;double best=double.PositiveInfinity;for(int j=0;j<list.Count;j++){double dx=list[j].Item1.X-last.Item1.X,dy=list[j].Item1.Y-last.Item1.Y;double d=dx*dx+dy*dy;if(d<best){best=d;next=j;}}last=list[next];list.RemoveAt(next);result.Add(last.Item1);}
            }
            return result.ToArray();
        }
        // KD-tree exact nearest-neighbor order, not approximate: rank is the original
        // Y-desc/X-asc/input order; ties retain that order. Bounds never discard equal
        // distances unless the subtree cannot improve the tie rank. Non-finite positions
        // use the previous algorithm unchanged.
        sealed class NearNode {
            internal readonly TktSortRow Row;internal readonly int Rank;internal NearNode Left,Right,Parent;
            internal readonly double MinX,MinY,MaxX,MaxY;internal bool Live=true;internal int MinRank;
            internal NearNode(TktSortRow row,int rank,NearNode left,NearNode right){Row=row;Rank=rank;Left=left;Right=right;if(left!=null)left.Parent=this;if(right!=null)right.Parent=this;
                MinX=Math.Min(row.X,Math.Min(left==null?row.X:left.MinX,right==null?row.X:right.MinX));MaxX=Math.Max(row.X,Math.Max(left==null?row.X:left.MaxX,right==null?row.X:right.MaxX));
                MinY=Math.Min(row.Y,Math.Min(left==null?row.Y:left.MinY,right==null?row.Y:right.MinY));MaxY=Math.Max(row.Y,Math.Max(left==null?row.Y:left.MaxY,right==null?row.Y:right.MaxY));Refresh();}
            internal void Refresh(){MinRank=Math.Min(Live?Rank:int.MaxValue,Math.Min(Left==null?int.MaxValue:Left.MinRank,Right==null?int.MaxValue:Right.MinRank));}
            internal void Remove(){Live=false;for(var p=this;p!=null;p=p.Parent)p.Refresh();}
            internal double Bound(TktSortRow q){double dx=q.X<MinX?MinX-q.X:q.X>MaxX?q.X-MaxX:0,dy=q.Y<MinY?MinY-q.Y:q.Y>MaxY?q.Y-MaxY:0;return dx*dx+dy*dy;}
        }
        sealed class NearComparer:IComparer<int>{readonly TktSortRow[] rows;readonly bool x;internal NearComparer(TktSortRow[] a,bool axis){rows=a;x=axis;}public int Compare(int a,int b){int c=(x?rows[a].X:rows[a].Y).CompareTo(x?rows[b].X:rows[b].Y);return c!=0?c:a.CompareTo(b);}}
        static NearNode BuildNear(TktSortRow[] rows,int[] ranks,int lo,int len,int depth,NearNode[] byRank){
            if(len==0)return null;bool x=(depth&1)==0;Array.Sort(ranks,lo,len,new NearComparer(rows,x));
            int mid=lo+len/2,rank=ranks[mid];var left=BuildNear(rows,ranks,lo,mid-lo,depth+1,byRank);var right=BuildNear(rows,ranks,mid+1,lo+len-mid-1,depth+1,byRank);return byRank[rank]=new NearNode(rows[rank],rank,left,right);
        }
        static void SearchNear(NearNode node,TktSortRow q,ref NearNode best,ref double distance){
            if(node==null||node.MinRank==int.MaxValue)return;double bound=node.Bound(q);int rank=best==null?int.MaxValue:best.Rank;
            if(bound>distance||bound==distance&&node.MinRank>=rank)return;
            if(node.Live){double dx=node.Row.X-q.X,dy=node.Row.Y-q.Y,d=dx*dx+dy*dy;if(d<distance||d==distance&&(best==null||node.Rank<best.Rank)){best=node;distance=d;}}
            var a=node.Left;var b=node.Right;if(a==null||(b!=null&&(b.Bound(q)<a.Bound(q)||b.Bound(q)==a.Bound(q)&&b.MinRank<a.MinRank))){a=node.Right;b=node.Left;}
            SearchNear(a,q,ref best,ref distance);SearchNear(b,q,ref best,ref distance);
        }
        static TktSortRow[] Nearest(TktSortRow[] a,bool grouped){
            if(a.Length>10000)throw new ArgumentException(HgpText.T("Tập quá lớn cho gần nhất; chọn khóa sắp xếp.","Selection is too large for nearest sort; choose sort keys."));
            if(a.Any(r=>double.IsNaN(r.X)||double.IsNaN(r.Y)||double.IsInfinity(r.X)||double.IsInfinity(r.Y)))return NearestBaseline(a,grouped);
            var result=new List<TktSortRow>(a.Length);var indexed=a.Select((r,i)=>Tuple.Create(r,i));
            foreach(var group in indexed.GroupBy(x=>grouped?x.Item1.Layer:"ALL",StringComparer.Ordinal).OrderBy(x=>x.Key,StringComparer.Ordinal)){
                var rows=group.OrderByDescending(x=>x.Item1.Y).ThenBy(x=>x.Item1.X).ThenBy(x=>x.Item2).Select(x=>x.Item1).ToArray();
                var byRank=new NearNode[rows.Length];var root=BuildNear(rows,Enumerable.Range(0,rows.Length).ToArray(),0,rows.Length,0,byRank);var last=byRank[0];last.Remove();result.Add(last.Row);
                for(int i=1;i<rows.Length;i++){NearNode next=null;double best=double.PositiveInfinity;SearchNear(root,last.Row,ref next,ref best);if(next==null)throw new InvalidOperationException("Nearest index exhausted.");next.Remove();result.Add(next.Row);last=next;}
            }return result.ToArray();
        }

    }

    // Keep the measured HGP source independent of AutoCAD's transient PICKFIRST.
    public static class TktSessionPolicy {
        static T[] Unique<T>(IEnumerable<T> source){var seen=new HashSet<T>();return source.Where(seen.Add).ToArray();}
        public static T[] Initial<T>(IEnumerable<T> measuredSource,Func<IEnumerable<T>> readPickFirst){
            // Null = direct CAD command; explicitly empty = HGP supplied no measured objects.
            return Unique(measuredSource??readPickFirst());
        }
        public static T[] ChangeSelection<T>(IEnumerable<T> current,IEnumerable<T> picked,int action,bool accepted){
            var previous=Unique(current);if(!accepted)return previous;var incoming=Unique(picked);
            if(action==2)return incoming;
            if(action==1)return Unique(previous.Concat(incoming));
            if(action<0){var removed=new HashSet<T>(incoming);return previous.Where(x=>!removed.Contains(x)).ToArray();}
            throw new ArgumentException("Invalid TKT selection action.");
        }
        public static void WithHighlight<T>(IEnumerable<T> source,Action<T[]> mark,Action<T[]> clear,Action show){
            var ids=Unique(source);
            try{mark(ids);show();}finally{clear(ids);}
        }
    }
    public sealed class TktSource {
        public readonly ulong ObjectId;public readonly string Key,Name,Layer,LengthProperty,BlockName;
        public readonly bool IsText,HasCenter;public readonly double X,Y;public readonly double? Area,Length,Volume,SortLength;public readonly FormulaAttribute[] Attributes;
        public TktSource(ulong id,string key,string name,string layer,double x,double y,double? area,double? length,double? volume,string lengthProperty,IEnumerable<FormulaAttribute> attrs,string blockName=null,bool isText=false,bool hasCenter=true,double? sortLength=null){IsText=isText;HasCenter=hasCenter;BlockName=blockName;ObjectId=id;Key=key;Name=name??"";Layer=layer??"";X=x;Y=y;Area=area;Length=length;Volume=volume;SortLength=sortLength??length;LengthProperty=lengthProperty;Attributes=attrs.ToArray();}
    }
    public static class TktSnapshot {
        public static bool Same(IEnumerable<TktSource> a,IEnumerable<TktSource> b){var x=a.ToArray();var y=b.ToArray();if(x.Length!=y.Length)return false;return x.Zip(y,(u,v)=>u.ObjectId==v.ObjectId&&u.Key==v.Key&&u.Name==v.Name&&u.Layer==v.Layer&&u.BlockName==v.BlockName&&u.LengthProperty==v.LengthProperty&&u.IsText==v.IsText&&u.HasCenter==v.HasCenter&&u.X==v.X&&u.Y==v.Y&&u.Area==v.Area&&u.Length==v.Length&&u.SortLength==v.SortLength&&u.Volume==v.Volume&&u.Attributes.Length==v.Attributes.Length&&u.Attributes.Zip(v.Attributes,(m,n)=>m.ObjectId==n.ObjectId&&m.Tag==n.Tag&&m.Text==n.Text).All(t=>t)).All(t=>t);}
    }
    public sealed class TktColumn {
        public readonly string Id,Header,Custom,Tag;public readonly bool Formula;
        public TktColumn(string id,string header,string custom="",bool formula=false,string tag=""){Id=id;Header=header;Custom=custom??"";Formula=formula;Tag=tag??"";}
    }
    public sealed class TktCell {
        public readonly string Text,Field;public readonly bool FormulaError;public TktCell(string text,string field=null,bool formulaError=false){Text=text??"";Field=field;FormulaError=formulaError;}
    }
    public sealed class TktTablePlan {
        public readonly TktColumn[] Columns;public readonly TktCell[][] Rows;public readonly TktCell[] Total;public readonly string Title;public readonly bool HasTotal,LinkNames;public readonly string[] RowKeys,Names;public int FormulaErrors{get{return Rows.SelectMany(row=>row).Count(cell=>cell.FormulaError);}}
        public TktTablePlan(TktColumn[] cols,TktCell[][] rows,TktCell[] total,string title="BẢNG THỐNG KÊ",bool hasTotal=true,string[] rowKeys=null,string[] names=null,bool linkNames=false){Columns=cols;Rows=rows;Total=total;Title=title;HasTotal=hasTotal;RowKeys=rowKeys;Names=names;LinkNames=linkNames;}
    }
    public static class TktTable {
        public static readonly string[] ColumnIds={"STT","TEN","DT","CD","TT","LAYER","CUST1","CUST2","CUST3","CUST4","CUST5"};
        // New/remapped samples start with table STT independently of the ATT order.
        // Saved/configured row order is deliberately not passed through this helper.
        public static string[] DefaultSampleOrder(IEnumerable<TktColumn> mapped){return new[]{"STT"}.Concat(mapped.Select(c=>c.Id)).Concat(ColumnIds).Where(ColumnIds.Contains).Distinct().ToArray();}
        static string Num(double d){if(double.IsNaN(d)||double.IsInfinity(d))throw new ArgumentException(HgpText.T("Kết quả ngoài phạm vi.","Result out of range."));return d.ToString("F4",CultureInfo.InvariantCulture);}
        static string Factor(double d){if(double.IsNaN(d)||double.IsInfinity(d)||d<=0)throw new ArgumentException(HgpText.T("Hệ số không hợp lệ.","Invalid scale factor."));if(d<1e-20||d>1e20)throw new ArgumentException(HgpText.T("Hệ số ngoài giới hạn Field.","Scale factor outside field limits."));return d.ToString("0.####################",CultureInfo.InvariantCulture);}
        static string Ref(ulong id,string prop){if(id==0)throw new ArgumentException(HgpText.T("ObjectId không hợp lệ.","Invalid ObjectId."));return "%<\\AcObjProp Object(%<\\_ObjId "+id.ToString(CultureInfo.InvariantCulture)+">%)."+prop+">%";}
        static TktCell Quantity(TktSource row,string prop,double? value,double scale,bool link){if(!value.HasValue)return new TktCell("");string text=Num(value.Value*scale);if(!link)return new TktCell(text);string fld=Ref(row.ObjectId,prop);return new TktCell(text,fld.Substring(0,fld.Length-2)+" \\f \"%lu2%ct8["+Factor(scale)+"]\">%");}
        static FormulaAttribute Find(TktSource r,string tag){return r.Attributes.FirstOrDefault(a=>string.Equals(a.Tag,tag.Trim(),StringComparison.OrdinalIgnoreCase));}
        static TktCell Custom(TktSource r,TktColumn c,bool link){if(c.Formula){var v=TktFormula.Compute(c.Custom,r.Attributes,link);return new TktCell(Num(v.Value),v.Field);}if(c.Tag.Length==0)return new TktCell(c.Custom);var a=Find(r,c.Tag);return a==null?new TktCell(""):new TktCell(a.Text,link?Ref(a.ObjectId,"TextString"):null);}
        public static TktTablePlan Build(IEnumerable<TktSource> source,IEnumerable<TktColumn> columns,double k,int start,string prefix,string suffix,bool groupLayer,IEnumerable<TktSortKey> keys,bool linked,IEnumerable<TktColumn> fullColumns=null,bool layerPrefix=false){
            if(start<1||double.IsNaN(k)||double.IsInfinity(k)||k<=0)throw new ArgumentException(HgpText.T("Hệ số và số bắt đầu phải dương.","Scale factor and starting number must be positive."));
            var cols=columns.ToArray();if(cols.Length==0||cols.Length>11||cols.Any(c=>!ColumnIds.Contains(c.Id)||string.IsNullOrWhiteSpace(c.Header))||cols.Select(c=>c.Id).Distinct().Count()!=cols.Length)throw new ArgumentException(HgpText.T("Cột không hợp lệ hoặc trùng.","Invalid or duplicate columns."));
            var src=source.GroupBy(r=>r.Key,StringComparer.Ordinal).Select(g=>g.First()).ToArray();if(src.Length==0)throw new ArgumentException(HgpText.T("Chưa chọn đối tượng.","No objects selected."));
            if(src.Length>10000||linked&&src.Length*cols.Length>15000)throw new ArgumentException(HgpText.T("Quá nhiều ô Field; chia phạm vi để tránh treo CAD.","Too many field cells. Divide the scope to avoid CAD freezing."));
            double sk=k*k,vk=k*k*k;Factor(k);Factor(sk);Factor(vk);
            var indexed=src.ToDictionary(r=>r.Key,StringComparer.Ordinal);var allCols=(fullColumns??cols).ToArray();
            var sortKeys=keys.ToArray();var needed=new HashSet<int>(sortKeys.Select(s=>s.Index));
            var sort=TktSort.Sort(src.Select(r=>{var vals=new List<object>{r.Name,r.Area??0,r.SortLength??0,r.Volume??0};for(int c=0;c<5;c++){var col=allCols.FirstOrDefault(x=>x.Id=="CUST"+(c+1));object v="";if(col!=null&&needed.Contains(c+4)){if(col.Formula)v=TktFormula.Compute(col.Custom,r.Attributes,false).Value;else v=Custom(r,col,false).Text;}vals.Add(v);}vals.Add(r.X);vals.Add(r.Y);vals.Add(r.Layer);return new TktSortRow(r.Key,r.Layer,r.X,r.Y,vals.ToArray());}),sortKeys,groupLayer||cols.Any(c=>c.Id=="LAYER"));
            var result=new List<TktCell[]>();var names=new List<string>();var totals=cols.Select(_=>new QuantityAccumulator()).ToArray();
            for(int i=0;i<sort.Length;i++){var r=indexed[sort[i].Key];var cells=new List<TktCell>();string number=checked(start+i).ToString(CultureInfo.InvariantCulture);string name=r.IsText?r.Name:(prefix??"")+(layerPrefix?r.Layer+"-":"")+number+(suffix??"");names.Add(name);
                for(int j=0;j<cols.Length;j++){var c=cols[j];switch(c.Id){
                    case "STT":cells.Add(new TktCell(number));break;
                    case "TEN":cells.Add(new TktCell(name,linked&&r.IsText?Ref(r.ObjectId,"TextString"):null));break;
                    case "LAYER":cells.Add(new TktCell(r.Layer));break;
                    case "DT":cells.Add(Quantity(r,"Area",r.Area,sk,linked));totals[j].Add((r.Area??0)*sk);break;
                    case "CD":cells.Add(Quantity(r,r.LengthProperty,r.Length,k,linked));totals[j].Add((r.Length??0)*k);break;
                    case "TT":cells.Add(Quantity(r,"Volume",r.Volume,vk,linked));totals[j].Add((r.Volume??0)*vk);break;
                    default:cells.Add(Custom(r,c,linked));break;
                }}result.Add(cells.ToArray());}
            var total=new TktCell[cols.Length];
            for(int j=0;j<cols.Length;j++){var c=cols[j];double factor=c.Id=="DT"?sk:c.Id=="CD"?k:c.Id=="TT"?vk:0;
                // Original TKT table total is a range field; cell values are raw geometry with display conversion.
                if(factor>0){string value=Num(totals[j].Value);string field=null;if(linked){string letter=((char)('A'+j)).ToString();field="%<\\AcExpr (Sum("+letter+"3:"+letter+(result.Count+2).ToString(CultureInfo.InvariantCulture)+")) \\f \"%lu2%ct8["+Factor(factor)+"]\">%";}total[j]=new TktCell(value,field);}
                else total[j]=new TktCell(c.Id=="TEN"?"TỔNG CỘNG":"");}
            return new TktTablePlan(cols,result.ToArray(),total,hasTotal:cols.Any(c=>c.Id=="DT"||c.Id=="CD"||c.Id=="TT"),rowKeys:sort.Select(x=>x.Key).ToArray(),names:names.ToArray(),linkNames:linked);
        }
    }
}
