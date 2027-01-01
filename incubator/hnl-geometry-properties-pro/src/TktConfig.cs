using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
namespace HNL.HGP {
    public sealed class TktConfig {
        static readonly HashSet<string> Allowed=new HashSet<string>(new[]{"*GEOMSCALEFACTOR*","*OBJTEXTHEIGHT*","*TBLTEXTHEIGHT*","*TEXTSTYLEIDX*","*GRPLAYER*","*LAYASPREFIX*","*LAYASCOLUMN*","*ISEXPANDED*","*USEBLOCKATT*","*LINKDATATOTBL*","*PREFIXSTR*","*SUFFIXSTR*","*STARTNUM*","*TBLSHOWSTT*","*TBLSHOWTEN*","*TBLSHOWDT*","*TBLSHOWCD*","*TBLSHOWTT*","*TBLHDRSTT*","*TBLHDRTEN*","*TBLHDRDT*","*TBLHDRCD*","*TBLHDRTT*","*TBLCUSTCOLCOUNT*","*TBLDISABLEDCUSTOM*","*TBLCUSTLBLLIST*","*TBLCUSTVALLIST*","*TBLROWORDER*","*TBLSELECTEDORDERIDX*","*BLKSHOWSTT*","*BLKSHOWTEN*","*BLKSHOWDT*","*BLKSHOWCD*","*BLKSHOWTT*","*BLKHDRSTT*","*BLKHDRTEN*","*BLKHDRDT*","*BLKHDRCD*","*BLKHDRTT*","*BLKTAGSTT*","*BLKTAGTEN*","*BLKTAGDT*","*BLKTAGCD*","*BLKTAGTT*","*BLKCUSTCOLCOUNT*","*BLKDISABLEDCUSTOM*","*BLKCUSTLBLLIST*","*BLKCUSTTAGLIST*","*BLKCUSTVALLIST*","*BLKROWORDER*","*BLKSELECTEDORDERIDX*","*USEEXACTBLOCK*","*BLKTEMPLATENAME*","*BTSHOWSTT*","*BTSHOWTEN*","*BTSHOWDT*","*BTSHOWCD*","*BTSHOWTT*","*BTHDRSTT*","*BTHDRTEN*","*BTHDRDT*","*BTHDRCD*","*BTHDRTT*","*BTTAGSTT*","*BTTAGTEN*","*BTTAGDT*","*BTTAGCD*","*BTTAGTT*","*BTCUSTCOLCOUNT*","*BTCUSTLBLLIST*","*BTCUSTTAGLIST*","*BTCUSTMODELIST*","*BTCUSTEXPRLIST*","*BTDISABLEDCUSTOM*","*BTROWORDER*","*BTSELECTEDORDERIDX*","*BTSTARTNUM*","*BTTEMPLATENAME*","*BTUSEEXACTBLOCK*","*SORTK1*","*SORTO1*","*SORTK2*","*SORTO2*","*SORTK3*","*SORTO3*","*BTSORTK1*","*BTSORTO1*","*BTSORTK2*","*BTSORTO2*","*BTSORTK3*","*BTSORTO3*"},StringComparer.OrdinalIgnoreCase);
        static readonly Regex Line=new Regex(@"^\s*\(setq\s+(\*[A-Za-z0-9_]+\*)\s+(.+)\)\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex Unicode=new Regex(@"\\U\+([0-9A-Fa-f]{4})",RegexOptions.CultureInvariant);
        readonly Dictionary<string,string> raw=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,object> values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
        public int Count{get{return raw.Count;}}public bool Contains(string key){return raw.ContainsKey(key);}public bool Flag(string key,bool fallback=false){object v;return values.TryGetValue(key,out v)?v is bool&&(bool)v:fallback;}
        public static TktConfig Parse(TextReader reader){var result=new TktConfig();string line;int n=0;while((line=reader.ReadLine())!=null){if(++n>10000||line.Length>65536)throw new FormatException("Cấu hình quá lớn.");line=line.Trim();if(line.Length==0||line.StartsWith(";",StringComparison.Ordinal))continue;var m=Line.Match(line);if(!m.Success)throw new FormatException("Dòng "+n+" không phải dữ liệu SETQ hợp lệ.");if(result.Contains(m.Groups[1].Value))throw new FormatException("Khóa trùng tại dòng "+n+": "+m.Groups[1].Value);result.Assign(m.Groups[1].Value,m.Groups[2].Value);}
            if(result.Count==0)throw new FormatException("TXT không có cấu hình.");return result;}
        public string String(string key,string fallback=""){object v;return values.TryGetValue(key,out v)&&v is string?(string)v:fallback;}
        public string[] List(string key,string[] fallback){object v;return values.TryGetValue(key,out v)&&v is string[]?(string[])v:fallback;}
        public double Number(string key,double fallback){object v;return values.TryGetValue(key,out v)&&v is double?(double)v:fallback;}
        public void SetFlag(string key,bool val){Assign(key,val?"T":"nil");}
        public void Set(string key,string val){Assign(key,Quote(val??""));}
        public void Set(string key,double val){Assign(key,val.ToString("G17",CultureInfo.InvariantCulture));}
        public void Set(string key,string[] val){Assign(key,"'("+string.Join(" ",val.Select(Quote))+")");}
        public void Write(TextWriter writer){writer.WriteLine("; HGP C# TEST — dữ liệu cấu hình TKT, không thực thi");foreach(var item in raw.OrderBy(x=>x.Key,StringComparer.Ordinal))writer.WriteLine("(setq "+item.Key+" "+item.Value+")");}
        public TktConfig Clone(){var copy=new TktConfig();foreach(var pair in raw)copy.Assign(pair.Key,pair.Value);return copy;}
        public TktConfig Merge(TktConfig incoming){var copy=Clone();foreach(var pair in incoming.raw)copy.Assign(pair.Key,pair.Value);foreach(var mode in new[]{"TBL","BLK","BT"}){string key="*"+mode+"CUSTLBLLIST*";if(!copy.Contains(key))continue;var names=copy.List(key,new string[0]).ToArray();if(names.Length==5){bool changed=false;if(names[0]=="GHI CHU"){names[0]="GHI CHÚ";changed=true;}if(names[1]=="VAT LIEU"){names[1]="VẬT LIỆU";changed=true;}if(changed)copy.Set(key,names);}}return copy;}
        public static TktConfig Defaults(){var c=new TktConfig();c.Set("*GEOMSCALEFACTOR*",.001);c.Set("*OBJTEXTHEIGHT*",2.5);c.Set("*TBLTEXTHEIGHT*",2.5);c.Set("*TEXTSTYLEIDX*","0");foreach(var key in new[]{"*GRPLAYER*","*LAYASPREFIX*","*LAYASCOLUMN*","*USEBLOCKATT*"})c.Set(key,"0");c.SetFlag("*ISEXPANDED*",false);c.Set("*LINKDATATOTBL*","1");c.Set("*PREFIXSTR*","");c.Set("*SUFFIXSTR*","");c.Set("*STARTNUM*",1);
            var ids=new[]{"STT","TEN","DT","CD","TT"};var hdr=new[]{"STT","TÊN","DIỆN TÍCH","CHIỀU DÀI","THỂ TÍCH"};var tag=new[]{"STT","TEN","DIENTICH","CHIEUDAI","THETICH"};var custom=new[]{"CUST1","CUST2","CUST3","CUST4","CUST5"};var labels=new[]{"GHI CHÚ","VẬT LIỆU","CUST3","CUST4","CUST5"};var blank=new[]{"","","","",""};
            foreach(var mode in new[]{"TBL","BLK","BT"}){for(int i=0;i<ids.Length;i++){c.Set("*"+mode+"SHOW"+ids[i]+"*","1");c.Set("*"+mode+"HDR"+ids[i]+"*",hdr[i]);if(mode!="TBL")c.Set("*"+mode+"TAG"+ids[i]+"*",tag[i]);}c.Set("*"+mode+"CUSTCOLCOUNT*",0);c.Set("*"+mode+"DISABLEDCUSTOM*",new string[0]);c.Set("*"+mode+"CUSTLBLLIST*",labels);if(mode!="BT")c.Set("*"+mode+"CUSTVALLIST*",blank);if(mode!="TBL")c.Set("*"+mode+"CUSTTAGLIST*",custom);c.Set("*"+mode+"ROWORDER*",ids.Concat(custom).ToArray());c.Set("*"+mode+"SELECTEDORDERIDX*","0");}
            c.Set("*USEEXACTBLOCK*","0");c.Set("*BLKTEMPLATENAME*","");c.Set("*BTCUSTMODELIST*",new[]{"0","0","0","0","0"});c.Set("*BTCUSTEXPRLIST*",custom);c.Set("*BTSTARTNUM*",1);c.Set("*BTTEMPLATENAME*","");c.Set("*BTUSEEXACTBLOCK*","1");foreach(var p in new[]{"","BT"})for(int i=1;i<=3;i++){c.Set("*"+p+"SORTK"+i+"*","0");c.Set("*"+p+"SORTO"+i+"*","0");}
            if(c.Count!=Allowed.Count)throw new InvalidOperationException("Thiếu khóa cấu hình V101 mặc định.");return c;
        }
        void Assign(string sym,string literal){sym=sym.ToUpperInvariant();if(!Allowed.Contains(sym))throw new FormatException("Khóa cấu hình không được phép: "+sym);object value=ParseValue(literal);if((sym.Contains("CUSTCOLCOUNT")||sym=="*STARTNUM*"||sym=="*BTSTARTNUM*")&&!Regex.IsMatch(literal.Trim(),@"^[+-]?[0-9]+$",RegexOptions.CultureInvariant))throw new FormatException("Cần số nguyên: "+sym);Validate(sym,value);raw[sym]=literal;values[sym]=value;}
        static string Decode(string s){return Unicode.Replace(s,m=>((char)int.Parse(m.Groups[1].Value,NumberStyles.HexNumber,CultureInfo.InvariantCulture)).ToString());}
        static string Quote(string value){var sb=new StringBuilder("\"");foreach(char c in value){if(c=='\\'||c=='\"')sb.Append('\\').Append(c);else if(c=='\r'||c=='\n'||c=='\t')sb.Append(c=='\r'?"\\r":c=='\n'?"\\n":"\\t");else sb.Append(c);}return sb.Append('"').ToString();}
        sealed class Scanner {internal string s;internal int i;internal Scanner(string text){s=text;}internal void Ws(){while(i<s.Length&&char.IsWhiteSpace(s[i]))i++;}internal bool Take(char c){Ws();if(i>=s.Length||s[i]!=c)return false;i++;return true;}internal string Quoted(){Ws();if(i>=s.Length||s[i++]!='"')throw new FormatException("Cần chuỗi.");var b=new StringBuilder();while(i<s.Length){char c=s[i++];if(c=='"')return Decode(b.ToString());if(c=='\\'){if(i>=s.Length)throw new FormatException("Escape lỗi.");char e=s[i++];if(e=='"'||e=='\\')b.Append(e);else if(e=='n')b.Append('\n');else if(e=='r')b.Append('\r');else if(e=='t')b.Append('\t');else b.Append('\\').Append(e);}else b.Append(c);}throw new FormatException("Thiếu dấu ngoặc kép.");}}
        static object ParseValue(string value){var p=new Scanner(value);p.Ws();object result;if(p.i>=value.Length)throw new FormatException("Thiếu giá trị.");if(value[p.i]=='"')result=p.Quoted();else if(value[p.i]=='\''||value.Substring(p.i).StartsWith("(quote",StringComparison.OrdinalIgnoreCase)){
                bool wrapper=value[p.i]!='\'';if(wrapper){p.i+=6;}else p.i++;if(!p.Take('('))throw new FormatException("Danh sách quote không hợp lệ.");var list=new List<string>();while(!p.Take(')')){if(p.i>=value.Length)throw new FormatException("Thiếu dấu ) danh sách.");list.Add(p.Quoted());if(list.Count>50)throw new FormatException("Danh sách quá dài.");}if(wrapper&&!p.Take(')'))throw new FormatException("Thiếu dấu ) quote.");result=list.ToArray();
            }else{string atom=value.Substring(p.i).Trim();p.i=value.Length;if(string.Equals(atom,"nil",StringComparison.OrdinalIgnoreCase))result=null;else if(string.Equals(atom,"T",StringComparison.OrdinalIgnoreCase))result=true;else{double n;if(!double.TryParse(atom,NumberStyles.Float,CultureInfo.InvariantCulture,out n)||double.IsNaN(n)||double.IsInfinity(n))throw new FormatException("Giá trị không hợp lệ; không thực thi biểu thức.");result=n;}}
            p.Ws();if(p.i!=value.Length)throw new FormatException("Giá trị dư.");return result;}
        static void Validate(string key,object value){
            var str=value as string;var list=value as string[];double num=value is double?(double)value:double.NaN;
            if(key=="*ISEXPANDED*"){if(value==null||value is bool&&(bool)value)return;}
            else if(key.Contains("DISABLEDCUSTOM")){if(value==null||list!=null&&list.All(x=>new[]{"CUST1","CUST2","CUST3","CUST4","CUST5"}.Contains(x)))return;}
            else if(key.Contains("ROWORDER")){if(value==null||list!=null&&list.All(x=>TktTable.ColumnIds.Contains(x)))return;}
            else if(key.Contains("CUST")&&key.Contains("LIST")){if(list!=null&&list.Length==5&&(!key.Contains("MODELIST")||list.All(x=>x=="0"||x=="1")))return;}
            else if(key.Contains("CUSTCOLCOUNT")){if(num>=0&&num<=5&&num==Math.Truncate(num))return;}
            else if(key=="*STARTNUM*"||key=="*BTSTARTNUM*"){if(num>0&&num<=int.MaxValue&&num==Math.Truncate(num))return;}
            else if(new[]{"*GEOMSCALEFACTOR*","*OBJTEXTHEIGHT*","*TBLTEXTHEIGHT*"}.Contains(key)){if(num>0)return;}
            else if(key.Contains("SHOW")||key.Contains("USEEXACTBLOCK")||Regex.IsMatch(key,@"SORTO[123]")||new[]{"*GRPLAYER*","*LAYASPREFIX*","*LAYASCOLUMN*","*USEBLOCKATT*","*LINKDATATOTBL*"}.Contains(key)){if(str=="0"||str=="1")return;}
            else if(Regex.IsMatch(key,@"SORTK[123]")){if(str!=null&&str.Length==1&&str[0]>='0'&&str[0]<='9')return;}
            else if(key=="*TEXTSTYLEIDX*"||key.Contains("SELECTEDORDERIDX")){if(!string.IsNullOrEmpty(str)&&str.All(ch=>ch>='0'&&ch<='9'))return;}
            else if(str!=null)return;
            throw new FormatException("Kiểu dữ liệu ngoài phạm vi: "+key);
        }
    }
}
