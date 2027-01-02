using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
namespace HNL.HGP {
    public static class TktBlockTable {
        static readonly string[] Base={"STT","TEN","DT","CD","TT"};
        static readonly string[] Standard={"STT","TÊN","DIỆN TÍCH","CHIỀU DÀI","THỂ TÍCH"};
        static readonly string[] Rules={"STT,STT_*,SO_THU_TU,SOTHUTU,INDEX,INDEX_*","TEN,TEN_*,*_TEN,NAME,NAME_*,*_NAME,ITEM,ITEM_*,HANGMUC,HANG_MUC","DT,DIENTICH,DIEN_TICH,*DIENTICH*,*DIEN_TICH*,AREA,AREA_*,*_AREA","CD,CHIEUDAI,CHIEU_DAI,*CHIEUDAI*,*CHIEU_DAI*,LENGTH,LENGTH_*,*_LENGTH","TT,THETICH,THE_TICH,*THETICH*,*THE_TICH*,VOLUME,VOLUME_*,*_VOLUME"};
        // Original BTBL ssget INSERT 66=1: attribute-bearing sources only.
        public static TktSource[] AttributedRows(IEnumerable<TktSource> rows){return rows.Where(r=>r!=null&&!string.IsNullOrWhiteSpace(r.BlockName)&&r.Attributes.Length>0).GroupBy(r=>r.Key,StringComparer.Ordinal).Select(g=>g.First()).ToArray();}
        public static bool TryRescan(IEnumerable<TktSource> candidate,out TktSource[] accepted){accepted=AttributedRows(candidate);return accepted.Length>0;}
        static bool Match(string text,string pattern){return Regex.IsMatch(text,"^"+Regex.Escape(pattern).Replace("\\*",".*")+"$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);}
        public static TktColumn[] Sample(TktSource sample){if(sample==null||string.IsNullOrWhiteSpace(sample.BlockName)||sample.Attributes.Length==0)throw new ArgumentException(HgpText.T("Chọn Block mẫu có Attribute.","Select sample block with attributes."));var order=new List<string>();var values=new Dictionary<string,TktColumn>();int ci=0;
            foreach(var a in sample.Attributes){if(a.Tag.Length==0)continue;int n=Array.FindIndex(Rules,x=>x.Split(',').Any(p=>Match(a.Tag,p)));string id=n>=0?Base[n]:ci<5?"CUST"+(++ci).ToString(CultureInfo.InvariantCulture):null;if(id==null)continue;if(!values.ContainsKey(id))order.Add(id);values[id]=new TktColumn(id,n>=0?Standard[n]:a.Tag,tag:a.Tag);}
            return order.OrderBy(id=>id=="STT"?0:1).Select(id=>values[id]).ToArray();}
        static FormulaAttribute Attr(TktSource row,string tag){return row.Attributes.FirstOrDefault(a=>string.Equals(a.Tag,(tag??"").Trim(),StringComparison.OrdinalIgnoreCase));}
        static bool Number(string txt,out double d){return double.TryParse((txt??"").Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out d)&&!double.IsNaN(d)&&!double.IsInfinity(d);}
        static string Ref(FormulaAttribute a){if(a.ObjectId==0)throw new ArgumentException(HgpText.T("TAG không có ObjectId.","TAG has no ObjectId."));return "%<\\AcObjProp Object(%<\\_ObjId "+a.ObjectId.ToString(CultureInfo.InvariantCulture)+">%).TextString>%";}
        static bool Quantity(string id){return id=="DT"||id=="CD"||id=="TT";}
        static TktCell Cell(TktSource row,TktColumn col,int stt,bool linked){
            if(col.Id=="LAYER")return new TktCell(row.Layer);
            if(col.Formula){try{var v=TktFormula.Compute(col.Custom,row.Attributes,linked);return new TktCell(v.Value.ToString("F4",CultureInfo.InvariantCulture),v.Field);}catch(ArgumentException){return new TktCell("#ERR",formulaError:true);}catch(FormatException){return new TktCell("#ERR",formulaError:true);}catch(ArithmeticException){return new TktCell("#ERR",formulaError:true);}}
            if(col.Id=="STT"&&string.IsNullOrWhiteSpace(col.Tag))return new TktCell(stt.ToString(CultureInfo.InvariantCulture));
            var a=Attr(row,col.Tag);if(col.Id=="STT"&&(a==null||string.IsNullOrWhiteSpace(a.Text)))return new TktCell(stt.ToString(CultureInfo.InvariantCulture));
            if(a==null)return new TktCell("");
            if(Quantity(col.Id))return new TktCell(a.Text,linked&&!string.IsNullOrWhiteSpace(a.Text)?"%<\\AcExpr "+Ref(a)+" \\f \"%lu2\">%":null);
            return new TktCell(a.Text,linked?Ref(a):null);
        }
        // Sorting uses the original raw formula value, not rounded preview text.
        // A failed formula sorts as empty, as in V101, while its cell still shows #ERR.
        static object SortValue(TktSource row,TktColumn col,int start){
            if(col==null)return "";
            if(!col.Formula)return Cell(row,col,start,false).Text;
            try{return TktFormula.Compute(col.Custom,row.Attributes,false).Value;}
            catch(ArgumentException){return "";}catch(FormatException){return "";}catch(ArithmeticException){return "";}
        }
        static int[] SortIndices(IEnumerable<TktSortKey> keys){return keys.Select(x=>x.Index).Where(k=>k>=0&&k<9).Distinct().ToArray();}
        public static object[] SortValues(IEnumerable<TktSortKey> keys,Func<int,object> value){return SortValues(SortIndices(keys),value);}
        static object[] SortValues(int[] indices,Func<int,object> value){var values=Enumerable.Repeat<object>("",9).ToArray();foreach(int k in indices)values[k]=value(k);return values;}
        public static TktTablePlan Build(IEnumerable<TktSource> source,TktSource sample,bool exact,IEnumerable<TktColumn> columns,int start,IEnumerable<TktSortKey> keys,bool linked,IEnumerable<TktColumn> fullColumns=null,bool groupLayer=false){
            if(sample==null||sample.Attributes.Length==0||string.IsNullOrWhiteSpace(sample.BlockName))throw new ArgumentException(HgpText.T("Block mẫu thiếu Attribute.","Sample block lacks attributes."));
            var cols=columns.ToArray();if(start<=0||cols.Length<1||cols.Length>11||cols.Any(c=>!TktTable.ColumnIds.Contains(c.Id)||string.IsNullOrWhiteSpace(c.Header))||cols.Select(c=>c.Id).Distinct().Count()!=cols.Length)throw new ArgumentException(HgpText.T("Cột hoặc STT không hợp lệ.","Invalid column or sequence number."));
            var tags=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var c in cols){if(c.Id=="LAYER")continue;if(c.Formula){if(!c.Id.StartsWith("CUST",StringComparison.Ordinal))throw new ArgumentException(HgpText.T("Công thức chỉ dùng cột tùy chỉnh.","Formulas are allowed only in custom columns."));TktFormula.Compute(c.Custom,sample.Attributes.Select(a=>new FormulaAttribute(a.Tag,"1",a.ObjectId)),false,true);}else if(c.Id=="STT"&&string.IsNullOrWhiteSpace(c.Tag)){continue;}else if(string.IsNullOrWhiteSpace(c.Tag)||!tags.Add(c.Tag.Trim()))throw new ArgumentException(HgpText.T("TAG thiếu hoặc trùng giữa cột.","Missing or duplicate TAG across columns."));}
            var src=AttributedRows(source).Where(r=>!exact||string.Equals(sample.BlockName,r.BlockName,StringComparison.OrdinalIgnoreCase)).ToArray();if(src.Length==0||src.Length>10000||linked&&src.Length*cols.Length>15000)throw new ArgumentException(HgpText.T("Không có Block phù hợp hoặc số lượng quá lớn.","No matching block or too many blocks."));
            var map=src.ToDictionary(r=>r.Key,StringComparer.Ordinal);var sk=keys.ToArray();var sortIndices=SortIndices(sk);
            var sortColumns=(fullColumns??cols).ToArray();var sortIds=new[]{"TEN","DT","CD","TT","CUST1","CUST2","CUST3","CUST4","CUST5"};var columnByKey=sortIds.Select(id=>sortColumns.FirstOrDefault(x=>x.Id==id)).ToArray();
            var sorted=TktSort.Sort(src.Select(r=>new TktSortRow(r.Key,r.Layer,r.X,r.Y,SortValues(sortIndices,k=>SortValue(r,columnByKey[k],start)))),sk,groupLayer||cols.Any(c=>c.Id=="LAYER"));
            var rows=sorted.Select((r,i)=>cols.Select(c=>Cell(map[r.Key],c,checked(start+i),linked)).ToArray()).ToArray();
            var total=new TktCell[cols.Length];bool hasTotal=cols.Any(c=>Quantity(c.Id));
            for(int c=0;c<cols.Length;c++){
                if(!Quantity(cols[c].Id)){total[c]=new TktCell(cols[c].Id=="TEN"?"TỔNG CỘNG":"");continue;}
                var totalAmount=new QuantityAccumulator();foreach(var row in rows){double n;if(Number(row[c].Text,out n))totalAmount.Add(n);}double sum=totalAmount.Value;
                string letter=((char)('A'+c)).ToString();string code=linked?"%<\\AcExpr (Sum("+letter+"3:"+letter+(rows.Length+2).ToString(CultureInfo.InvariantCulture)+")) \\f \"%lu2\">%":null;total[c]=new TktCell(sum.ToString("F4",CultureInfo.InvariantCulture),code);
            }
            return new TktTablePlan(cols,rows,total,"BẢNG TỔNG HỢP TỪ BLOCK",hasTotal);
        }
    }
}
