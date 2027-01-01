using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HnlLayout {
    // A single one-shot palette command. Bound to document identity, saved path, command and token.
    internal sealed class LegacyCommandGate {
        private object document;
        private string path,command,ticket;
        private DateTime deadline;
        internal bool Pending => document!=null;
        internal bool Started {get;private set;}
        internal bool IsFor(object doc)=>Pending&&ReferenceEquals(document,doc);
        internal string Arm(object doc,string docPath,string name,DateTime now){
            if(Pending||doc==null||string.IsNullOrWhiteSpace(name))throw new InvalidOperationException("Đã có thao tác CAD chờ.");
            document=doc;path=docPath;command=name;ticket=Guid.NewGuid().ToString("N");deadline=now.AddSeconds(30);Started=false;return ticket;
        }
        internal bool Expired(object doc,string docPath,DateTime now)=>Pending&&!Started&&(!IsFor(doc)||!Core.Cmp.Equals(path,docPath)||now>deadline);
        internal bool TryStart(object doc,string docPath,string name,string supplied,DateTime now){
            if(!Pending||Started||Expired(doc,docPath,now)||!string.Equals(command,name,StringComparison.Ordinal)||!string.Equals(ticket,supplied,StringComparison.Ordinal))return false;
            Started=true;return true;
        }
        internal bool Complete(object doc,string name){if(!IsFor(doc)||!Started||!string.Equals(command,name,StringComparison.Ordinal))return false;Clear();return true;}
        internal void Clear(){document=null;path=null;command=null;ticket=null;Started=false;}
    }
    internal sealed class Sheet {
        public string Path, Name, Device, Media, Style, Handle, Rotation;
        public int Tab, Vp = -1;
        public bool Display, Checked = true;
        public string Validation, Fingerprint, PlotSignature;
        public bool Missing, Legacy, Hidden;
        public string Key => Path + "\n" + Name;
        public string Warning => Missing ? "Layout mất hoặc đã thay đổi – đối chiếu" : !string.IsNullOrEmpty(Validation) ? Validation : string.IsNullOrWhiteSpace(Device) || Device.Equals("None", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(Media) || Media.Equals("None", StringComparison.OrdinalIgnoreCase) ? "Thiếu cấu hình in" : !Device.EndsWith(".pc3", StringComparison.OrdinalIgnoreCase) || Device.IndexOf("PDF", StringComparison.OrdinalIgnoreCase) < 0 ? "Không phải PDF PC3" : "Cần xác minh khi in";
    }
    // Job-local choices; empty members preserve native Page Setup.
    internal sealed class PdfOptions {
        internal string Device="",Media="",Style="",Rotation="",Name="Bo_ho_so";
        internal bool ObjectColors,Separate,ConfirmEach;
        internal int Ordering;
        internal bool Overrides=>!string.IsNullOrEmpty(Device)||!string.IsNullOrEmpty(Media)||!string.IsNullOrEmpty(Style)||ObjectColors||!string.IsNullOrEmpty(Rotation);
        internal List<Sheet> Order(IEnumerable<Sheet> rows){
            var list=rows.ToList();
            if(Ordering==1)return list.GroupBy(x=>x.Path,Core.Cmp).SelectMany(g=>g.OrderBy(x=>x.Tab)).ToList();
            if(Ordering==2)list.Reverse();
            return list;
        }
        internal string Stem(Sheet sheet,int i){
            var stem=Core.FilePart(Name??"");
            if(string.IsNullOrWhiteSpace(Name)||stem!=Name.Trim()||stem.Length>60||Name=="."||Name==".."||
                Regex.IsMatch(stem,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])($|\.)",RegexOptions.IgnoreCase))
                throw new InvalidDataException("Tên PDF phải là tên file hợp lệ, tối đa 60 ký tự.");
            return Separate?Core.FilePart(stem)+"-"+Core.Title(sheet,i):stem;
        }
    }
    internal static class Core {
        internal static readonly StringComparer Cmp = StringComparer.OrdinalIgnoreCase;
        // Build only an explicit import argument list for the fixed companion EXE.
        // Existing absolute PDF names end in .pdf (no trailing slash/quote ambiguity).
        // Never truncate: oversized jobs are imported manually instead.
        internal static string PdfManagerArguments(IEnumerable<string> files){
            var args=new StringBuilder("--import");
            int count=0;
            foreach(var path in files){
                if(string.IsNullOrEmpty(path)||!Path.IsPathRooted(path)||path.Any(c=>c=='"'||char.IsControl(c))||
                    !string.Equals(Path.GetExtension(path),".pdf",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))
                    throw new InvalidDataException("PDF đã xuất không còn hợp lệ; hãy nhập thủ công.");
                var full=Path.GetFullPath(path);
                if(!Cmp.Equals(path,full))throw new InvalidDataException("Đường dẫn PDF chưa được chuẩn hóa.");
                if(++count>2000||args.Length+full.Length+3>28000)throw new InvalidDataException("Danh sách PDF quá dài; mở PDF Manager và nhập thủ công.");
                args.Append(" \"").Append(full).Append("\"");
            }
            if(count==0)throw new InvalidDataException("Không có PDF đã xuất.");
            return args.ToString();
        }
        internal static List<Sheet> Merge(IEnumerable<Sheet> old, IEnumerable<Sheet> fresh) {
            var all = fresh.ToDictionary(x => x.Key, Cmp); var result = new List<Sheet>();
            foreach (var s in old) {
                if (all.TryGetValue(s.Key, out var n) && SameIdentity(s,n)) { n.Checked = s.Checked; n.Hidden=s.Hidden; result.Add(n); all.Remove(s.Key); }
                else { s.Missing = true; result.Add(s); all.Remove(s.Key); }
            }
            foreach (var s in fresh) if (all.Remove(s.Key)) { s.Checked = !old.Any(); result.Add(s); }
            return result;
        }
        internal static string FilePart(string value) {
            var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*".ToCharArray()).ToHashSetCompat();
            var s = new string(value.Select(c => c < 32 || bad.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
            if (s.Length > 80) s = s.Substring(0,80).TrimEnd(' ','.');
            return s.Length == 0 ? "Sheet" : s;
        }
        private static HashSet<char> ToHashSetCompat(this IEnumerable<char> c) => new HashSet<char>(c);
        internal static string Title(Sheet s, int i) => (i+1).ToString("D3") + "-" + FilePart(Path.GetFileNameWithoutExtension(s.Path)) + "-" + FilePart(s.Name);
        internal static string HiddenGroupKey(Sheet s) {
            Guid g;
            if(s==null||string.IsNullOrWhiteSpace(s.Path)||!Path.IsPathRooted(s.Path)||!Guid.TryParse(s.Fingerprint,out g)||g==Guid.Empty||
                string.IsNullOrWhiteSpace(s.Handle)||!Regex.IsMatch(s.Handle,@"^[0-9a-fA-F]{1,16}$"))return null;
            var identity=Path.GetFullPath(s.Path).ToUpperInvariant()+"\n"+g.ToString("D");
            using(var hash=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","").ToLowerInvariant();
        }
        internal static HashSet<string> HiddenHandles(IEnumerable<string> handles) {
            var valid=new HashSet<string>(Cmp);
            if(handles==null)return valid;
            foreach(var h in handles){if(valid.Count>=10000)throw new InvalidDataException("Danh sách ẩn vượt giới hạn.");if(!string.IsNullOrWhiteSpace(h)&&Regex.IsMatch(h,@"^[0-9a-fA-F]{1,16}$"))valid.Add(h);}
            return valid;
        }
        internal static bool SameIdentity(Sheet a, Sheet b) => Cmp.Equals(a.Handle,b.Handle) && Cmp.Equals(a.Fingerprint,b.Fingerprint);
        internal static bool SameSetup(Sheet a, Sheet b) => SameIdentity(a,b) && Cmp.Equals(a.PlotSignature,b.PlotSignature) && Cmp.Equals(a.Device,b.Device) && Cmp.Equals(a.Media,b.Media) && Cmp.Equals(a.Style,b.Style) && Cmp.Equals(a.Rotation,b.Rotation);
        internal static void SaveProject(string path, IEnumerable<Sheet> rows) {
            var list=rows.ToList(); if(list.Count==0||list.Count>10000||list.Any(s=>s.Missing||string.IsNullOrEmpty(s.Handle)||string.IsNullOrEmpty(s.Fingerprint))) throw new InvalidDataException("Hồ sơ phải có 1–10.000 Layout đã xác minh danh tính.");
            var xml = new XDocument(new XElement("HnlLayoutProject", new XAttribute("version","3"), list.Select(s => new XElement("Sheet", new XAttribute("dwg",s.Path), new XAttribute("layout",s.Name), new XAttribute("checked",s.Checked), new XAttribute("handle",s.Handle), new XAttribute("fingerprint",s.Fingerprint),new XAttribute("hidden",s.Hidden)))));
            using (var f = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) xml.Save(f);
        }
        private static string AbsoluteDwg(string path) { if(string.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)) throw new InvalidDataException("DWG phải dùng đường dẫn tuyệt đối."); return Path.GetFullPath(path); }
        internal static List<Sheet> ReadProject(string path) {
            using (var r = XmlReader.Create(path,new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4000000 })) {
                var root = XDocument.Load(r).Root;
                if (root == null || root.Name != "HnlLayoutProject" || ((string)root.Attribute("version") != "1" && (string)root.Attribute("version") != "2" && (string)root.Attribute("version") != "3")) throw new InvalidDataException("Hồ sơ không đúng định dạng.");
                bool legacy=(string)root.Attribute("version")=="1";bool withHidden=(string)root.Attribute("version")=="3";
                var rows = root.Elements("Sheet").Select(x => new Sheet { Path = AbsoluteDwg((string)x.Attribute("dwg")), Name = (string)x.Attribute("layout"), Checked = (bool)x.Attribute("checked"), Handle=(string)x.Attribute("handle"), Fingerprint=(string)x.Attribute("fingerprint"), Legacy=legacy, Hidden=withHidden&&(bool)x.Attribute("hidden") }).ToList();
                if(!legacy&&rows.Any(x=>string.IsNullOrWhiteSpace(x.Handle)||string.IsNullOrWhiteSpace(x.Fingerprint)))throw new InvalidDataException("Thiếu danh tính Layout.");
                if (rows.Count == 0 || rows.Count > 10000 || rows.Any(x=>string.IsNullOrWhiteSpace(x.Name) || !Cmp.Equals(Path.GetExtension(x.Path),".dwg")) || rows.Select(x=>x.Key).Distinct(Cmp).Count()!=rows.Count) throw new InvalidDataException("Danh sách sheet không hợp lệ.");
                return rows;
            }
        }
        // Preserve original DSD bytes (including legacy ANSI paths) and BOM. Only edit a whole config line.
        internal static byte[] DisableDsdPrompt(byte[] data) {
            var enc = data.Length>=2 && data[0]==255 && data[1]==254 ? System.Text.Encoding.Unicode :
                      data.Length>=2 && data[0]==254 && data[1]==255 ? System.Text.Encoding.BigEndianUnicode : System.Text.Encoding.ASCII;
            var yes=enc.GetBytes("PromptForDwfName=TRUE"); var no=enc.GetBytes("PromptForDwfName=FALSE");
            var lf=enc.GetBytes("\n"); var cr=enc.GetBytes("\r");
            int bom=enc.CodePage!=20127?2:data.Length>=3&&data[0]==239&&data[1]==187&&data[2]==191?3:0;
            int step=enc.CodePage==20127?1:2, found=-1, length=0, count=0;
            for(int i=bom;i<data.Length;i+=step) {
                if(i!=bom&&!BytesAt(data,i-lf.Length,lf)&&!BytesAt(data,i-cr.Length,cr))continue;
                int n=BytesAt(data,i,yes)?yes.Length:BytesAt(data,i,no)?no.Length:0;
                if(n==0)continue;
                int end=i+n;
                if(end!=data.Length&&!BytesAt(data,end,cr)&&!BytesAt(data,end,lf))continue;
                found=i;length=n;count++;
            }
            if(count!=1)throw new InvalidDataException("DSD không có đúng một tùy chọn tên PDF; dùng Publish gốc để kiểm tra.");
            if(length==no.Length)return data;
            var result=new byte[data.Length-length+no.Length];
            Buffer.BlockCopy(data,0,result,0,found);Buffer.BlockCopy(no,0,result,found,no.Length);
            Buffer.BlockCopy(data,found+length,result,found+no.Length,data.Length-found-length);return result;
        }
        private static bool BytesAt(byte[] data,int index,byte[] token) {
            if(index<0||index>data.Length-token.Length)return false;
            for(int i=0;i<token.Length;i++)if(data[index+i]!=token[i])return false;return true;
        }
        // Conservative read-only verifier for classic xref-table PDFs. Unsupported formats are never called verified.
        internal static Tuple<double,double> ExpectedMediaPoints(string media,string rotation){
            var m=Regex.Match(media??"",@"\((\d+(?:\.\d+)?)_x_(\d+(?:\.\d+)?)_(MM|Inches)\)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(!m.Success)return null;
            double w=double.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),h=double.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
            if(w<=0||h<=0||w>100000||h>100000)return null;
            double factor=Cmp.Equals(m.Groups[3].Value,"MM")?72.0/25.4:72.0;
            if(rotation=="Degrees090"||rotation=="Degrees270"){double t=w;w=h;h=t;}
            else if(rotation!="Degrees000"&&rotation!="Degrees180")return null;
            return Tuple.Create(w*factor,h*factor);
        }
        private static Tuple<double,double> MediaBox(string dict,Tuple<double,double> inherited){
            if(!Regex.IsMatch(dict,@"/MediaBox\b"))return inherited;if(Regex.Matches(dict,@"/MediaBox\b").Count!=1)return null;
            var m=Regex.Match(dict,@"/MediaBox\s*\[\s*([+-]?\d+(?:\.\d+)?)\s+([+-]?\d+(?:\.\d+)?)\s+([+-]?\d+(?:\.\d+)?)\s+([+-]?\d+(?:\.\d+)?)\s*\]");
            if(!m.Success)return null;
            var n=Enumerable.Range(1,4).Select(i=>double.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture)).ToArray();
            if(n.Any(x=>double.IsNaN(x)||double.IsInfinity(x))||n[2]<=n[0]||n[3]<=n[1])return null;
            return Tuple.Create(n[2]-n[0],n[3]-n[1]);
        }
        internal static bool SamePdfSize(Tuple<double,double> actual,Tuple<double,double> expected)=>actual!=null&&expected!=null&&Math.Abs(actual.Item1-expected.Item1)<=2&&Math.Abs(actual.Item2-expected.Item2)<=2;
        internal static int VerifiedPdfPages(string path,ICollection<Tuple<double,double>> boxes=null) {
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(f.Length<20||f.Length>128L*1024*1024)throw new InvalidDataException("PDF ngoài giới hạn kiểm chứng.");
                var bytes=new byte[(int)f.Length]; int n=0;while(n<bytes.Length){int k=f.Read(bytes,n,bytes.Length-n);if(k==0)throw new EndOfStreamException();n+=k;}
                string s=Encoding.GetEncoding(28591).GetString(bytes);
                if(!Regex.IsMatch(s,@"^%PDF-[0-9]\.[0-9]"))throw new InvalidDataException("PDF header sai.");
                var tail=Regex.Match(s,@"startxref\s+(\d+)\s+%%EOF[\x00\x09\x0A\x0C\x0D\x20]*\z",RegexOptions.CultureInvariant);
                int pos;if(!tail.Success||!int.TryParse(tail.Groups[1].Value,out pos)||pos<0||pos>=s.Length||!s.Substring(pos).StartsWith("xref",StringComparison.Ordinal))throw new InvalidDataException("Không xác minh xref/EOF PDF (có thể là định dạng xref stream).");
                var xref=new Dictionary<string,int>(StringComparer.Ordinal);
                int cursor=pos+4;
                Func<string> line=()=>{if(cursor>=s.Length)throw new InvalidDataException("xref thiếu dữ liệu.");int e=s.IndexOf('\n',cursor);if(e<0)throw new InvalidDataException("xref thiếu dòng.");string l=s.Substring(cursor,e-cursor).Trim();cursor=e+1;return l;};
                string h=line();if(h.Length==0)h=line();
                while(h!="trailer"){
                    var m=Regex.Match(h,@"^(\d+)\s+(\d+)$");int start,count;if(!m.Success||!int.TryParse(m.Groups[1].Value,out start)||!int.TryParse(m.Groups[2].Value,out count)||count<0||count>1000000||start>int.MaxValue-count)throw new InvalidDataException("xref subsection sai.");
                    for(int i=0;i<count;i++){var entry=Regex.Match(line(),@"^(\d{10})\s+(\d{5})\s+([nf])$");int off,gen;if(!entry.Success||!int.TryParse(entry.Groups[1].Value,out off)||!int.TryParse(entry.Groups[2].Value,out gen))throw new InvalidDataException("xref entry sai.");if(entry.Groups[3].Value=="n"){if(off<=0||off>=pos)throw new InvalidDataException("xref offset sai.");xref.Add((start+i).ToString(CultureInfo.InvariantCulture)+" "+gen.ToString(CultureInfo.InvariantCulture),off);}}
                    h=line();if(h.Length==0)h=line();
                }
                string trailer=s.Substring(cursor,tail.Index-cursor);
                if(Regex.IsMatch(trailer,@"/(?:Prev|XRefStm|Encrypt)\b"))throw new InvalidDataException("PDF incremental/hybrid/mã hóa chưa được xác minh.");
                Func<string,string,string> reference=(dict,name)=>{var m=Regex.Match(dict,@"/"+name+@"\s+(\d+)\s+(\d+)\s+R\b");if(!m.Success)throw new InvalidDataException("PDF thiếu /"+name);return int.Parse(m.Groups[1].Value).ToString(CultureInfo.InvariantCulture)+" "+int.Parse(m.Groups[2].Value).ToString(CultureInfo.InvariantCulture);};
                Func<string,string> getObject=key=>{int off;if(!xref.TryGetValue(key,out off))throw new InvalidDataException("PDF thiếu đối tượng.");var prefix=Regex.Match(s.Substring(off,Math.Min(100,pos-off)),@"^(\d+)\s+(\d+)\s+obj\b");if(!prefix.Success||int.Parse(prefix.Groups[1].Value)+" "+int.Parse(prefix.Groups[2].Value)!=key)throw new InvalidDataException("xref không khớp đối tượng.");int begin=off+prefix.Length,end=s.IndexOf("endobj",begin,StringComparison.Ordinal);if(end<0||end>pos||end-begin>1048576)throw new InvalidDataException("PDF object không đủ dữ liệu.");string obj=s.Substring(begin,end-begin);if(!obj.TrimStart().StartsWith("<<",StringComparison.Ordinal)||Regex.IsMatch(obj,@"\bstream\b"))throw new InvalidDataException("Page tree object không hỗ trợ.");return obj;};
                var root=getObject(reference(trailer,"Root")); if(!Regex.IsMatch(root,@"/Type\s*/Catalog\b"))throw new InvalidDataException("PDF Catalog sai.");
                var seen=new HashSet<string>(StringComparer.Ordinal); Func<string,int,Tuple<double,double>,int,int> walk=null;
                walk=(key,depth,inherited,rotation)=>{if(depth>128||!seen.Add(key)||seen.Count>1000000)throw new InvalidDataException("Page tree lặp/quá lớn.");string obj=getObject(key);var box=MediaBox(obj,inherited);var rotate=Regex.Match(obj,@"/Rotate\s+([+-]?\d+)\b(?!\s+\d+\s+R\b)");
                    if(Regex.IsMatch(obj,@"/Rotate\b")&&(Regex.Matches(obj,@"/Rotate\b").Count!=1||!rotate.Success||!int.TryParse(rotate.Groups[1].Value,out rotation)||rotation%90!=0))rotation=int.MinValue;
                    if(Regex.IsMatch(obj,@"/Type\s*/Page\b")){
                        if(boxes!=null){if(box==null||rotation==int.MinValue||Regex.IsMatch(obj,@"/UserUnit\b"))boxes.Add(null);
                            else boxes.Add(Math.Abs(rotation%180)==90?Tuple.Create(box.Item2,box.Item1):box);}
                        return 1;
                    }if(!Regex.IsMatch(obj,@"/Type\s*/Pages\b"))throw new InvalidDataException("PDF thiếu Pages.");var kids=Regex.Match(obj,@"/Kids\s*\[([^\]]*)\]");var count=Regex.Match(obj,@"/Count\s+(\d+)\b");int expected;if(!kids.Success||!count.Success||!int.TryParse(count.Groups[1].Value,out expected))throw new InvalidDataException("Page tree thiếu Kids/Count.");string rest=kids.Groups[1].Value;var refs=Regex.Matches(rest,@"(\d+)\s+(\d+)\s+R\b");if(Regex.Replace(rest,@"(\d+)\s+(\d+)\s+R\b","").Trim().Length!=0)throw new InvalidDataException("Kids không hợp lệ.");int total=0;foreach(Match r in refs){total=checked(total+walk(int.Parse(r.Groups[1].Value)+" "+int.Parse(r.Groups[2].Value),depth+1,box,rotation));}if(total!=expected)throw new InvalidDataException("Count không khớp Page tree.");return total;};
                return walk(reference(root,"Pages"),0,null,0);
            }
        }
        // Spreadsheet-facing CSV: UTF-8 BOM, quoted fields, formula-safe text and atomic create-only output.
        internal static string CsvCell(string value) {
            value=(value??"").Replace("\0","");
            int i=0;while(i<value.Length&&(char.IsWhiteSpace(value[i])||char.IsControl(value[i])||char.GetUnicodeCategory(value[i])==UnicodeCategory.Format))i++;
            bool dangerous=(i<value.Length&&"=+-@".IndexOf(value[i])>=0)||(value.Length>0&&("\t\r\n".IndexOf(value[0])>=0));
            if(dangerous)value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        internal static string CsvRow(IEnumerable<string> cells,char separator) {
            if(separator!=','&&separator!=';')throw new ArgumentException("Dấu phân cách CSV phải là phẩy hoặc chấm phẩy.");
            if(cells==null)throw new ArgumentNullException("cells");
            return string.Join(separator.ToString(),cells.Select(CsvCell));
        }
        internal static void SaveCsvNew(string destination,IEnumerable<string[]> rows,char separator) {
            if(rows==null)throw new ArgumentNullException("rows");
            if(separator!=','&&separator!=';')throw new ArgumentException("Dấu phân cách CSV không hợp lệ.");
            var full=Path.GetFullPath(destination);
            if(!Cmp.Equals(Path.GetExtension(full),".csv"))throw new IOException("Chỉ xuất tập tin .csv.");
            var parent=Path.GetDirectoryName(full);
            if(!Directory.Exists(parent))throw new DirectoryNotFoundException("Thư mục đích không tồn tại.");
            if(File.Exists(full)||Directory.Exists(full))throw new IOException("Tên tập tin đã tồn tại; chọn tên mới.");
            var tmp=Path.Combine(parent,".hnl-index-"+Guid.NewGuid().ToString("N")+".tmp");
            bool created=false;
            try {
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created=true;
                    using(var w=new StreamWriter(f,new UTF8Encoding(true))) {
                        w.NewLine="\r\n";
                        foreach(var row in rows)w.WriteLine(CsvRow(row,separator));
                    }
                }
                File.Move(tmp,full); // no overwrite even if another process created destination after preflight
                created=false;
            } finally { if(created&&File.Exists(tmp))File.Delete(tmp); }
        }
        internal static bool PdfHeader(string path) {
            using(var f = File.OpenRead(path)) { var b = new byte[5]; return f.Length > 5 && f.Read(b,0,5)==5 && System.Text.Encoding.ASCII.GetString(b)=="%PDF-"; }
        }
    }
    // APSSM planning only. A CSV is an operator-supplied inventory, never proof of complete/native DST state.
    // No COM, DST parser, file replacement or write-back is reachable from this implementation.
    // Native resource operations accept only tightly bounded, local data. No Lisp execution.
    internal sealed class LayerDraft {
        internal string Name,Linetype;
        internal short Color;
    }
    internal static class ResourceTools {
        internal static List<LayerDraft> Layers(string input) {
            if(input==null||input.Length>262144)throw new InvalidDataException("Danh sách Layer quá lớn.");
            var list=new List<LayerDraft>();var seen=new HashSet<string>(Core.Cmp);
            foreach(string raw in input.Replace("\r\n","\n").Split('\n')){
                if(string.IsNullOrWhiteSpace(raw))continue;
                var c=raw.Split('\t');
                if(list.Count==0&&c.Length>=2&&Core.Cmp.Equals(c[0].Trim(),"Name")&&Core.Cmp.Equals(c[1].Trim(),"ACI"))continue;
                short aci;string name=c[0].Trim(),line=c.Length==3?c[2].Trim():"Continuous";
                if(c.Length<2||c.Length>3||!SymbolName(name)||!SymbolName(line)||!short.TryParse(c[1].Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out aci)||aci<1||aci>255||!seen.Add(name)||list.Count>=1000)
                    throw new InvalidDataException("Dòng Layer không hợp lệ hoặc trùng: "+name+" · Tên [tab] ACI 1–255 [tab] kiểu nét.");
                if(Core.Cmp.Equals(name,"0")||Core.Cmp.Equals(name,"Defpoints"))throw new InvalidDataException("Không tạo Layer hệ thống.");
                list.Add(new LayerDraft{Name=name,Color=aci,Linetype=line});
            }
            if(list.Count==0)throw new InvalidDataException("Chưa có Layer.");return list;
        }
        internal static bool SymbolName(string s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=255&&!s.Any(char.IsControl)&&s.IndexOfAny(new[]{'<','>','/','\\','"',';',':','?','*','|',',','='})<0;
        // Parse decimal object references, never instantiate an ObjectId from unchecked pointer.
        // Bound input and count, mark incomplete instead of reporting orphan/repair when unsupported.
        internal static string[] FieldRefs(string code) {
            if(string.IsNullOrEmpty(code))return new string[0];
            if(code.Length>131072)throw new InvalidDataException("Field quá dài.");
            var tokens=Regex.Matches(code,@"\\_ObjId\s+(-?\d+)\s*(?=>%)");
            if(tokens.Count>1024)throw new InvalidDataException("Field có quá nhiều tham chiếu.");
            return tokens.Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
        }
        internal static string FieldSum(IEnumerable<string> refs,string property) {
            var ids=refs.ToArray();
            if(ids.Length==0||ids.Length>100||ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length||ids.Any(x=>!Regex.IsMatch(x,@"^-?\d{1,20}$"))||(property!="Area"&&property!="Length"))
                throw new InvalidDataException("Không thể lập Field tổng cho lựa chọn này.");
            var terms=ids.Select(x=>@"%<\AcObjProp Object(%<\_ObjId "+x+">%)."+property+">%").ToArray();
            return @"%<\AcExpr ("+string.Join(" + ",terms)+@") \f ""%lu2%pr2"">%";
        }
        // Never flatten MTEXT, replace inline controls, or modify a field-bearing text object.
        internal static bool PlainText(string s)=>s!=null&&s.Length<=16000&&!s.Contains("%<")&&!s.Contains(">%")&&!s.Contains("%%")&&!s.Contains("\\")&&!s.Contains("{")&&!s.Contains("}")&&!s.Any(char.IsControl);
        internal static string ReplacePlain(string text,string find,string replacement) {
            if(!PlainText(text)||!PlainText(find)||!PlainText(replacement)||find.Length==0)throw new InvalidDataException("Chỉ hỗ trợ chữ thuần; giữ nguyên field/định dạng.");
            var next=text.Replace(find,replacement);if(!PlainText(next))throw new InvalidDataException("Kết quả chữ không hợp lệ.");return next;
        }
    }
    internal sealed class SheetSetItem {
        internal string Id,Subset,Number,Title,Dwg,Layout;
        internal Dictionary<string,string> Custom=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal SheetSetItem Copy(){var item=(SheetSetItem)MemberwiseClone();item.Custom=new Dictionary<string,string>(Custom,StringComparer.OrdinalIgnoreCase);return item;}
    }
    internal sealed class SheetSetPlan {
        internal readonly List<SheetSetItem> Before,After;
        internal readonly string DstPath,DstSha,CsvSha;
        private SheetSetPlan(string path,string dstSha,string csvSha,List<SheetSetItem> all){
            DstPath=path;DstSha=dstSha;CsvSha=csvSha;Before=all;After=all.Select(x=>x.Copy()).ToList();
        }
        internal static string FileHash(string path){
            using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var hash=System.Security.Cryptography.SHA256.Create()){if(fs.Length>256L*1024*1024)throw new InvalidDataException("Tập tin ngoài giới hạn kiểm tra 256 MB.");return BitConverter.ToString(hash.ComputeHash(fs)).Replace("-","").ToLowerInvariant();}
        }
        internal static List<string[]> Csv(string text){
            var rows=new List<string[]>();var cells=new List<string>();var cell=new StringBuilder();bool quoted=false,closed=false;
            Action endCell=()=>{cells.Add(cell.ToString());cell.Clear();closed=false;if(cells.Count>128)throw new InvalidDataException("CSV quá nhiều cột.");};
            Action endRow=()=>{endCell();rows.Add(cells.ToArray());cells.Clear();if(rows.Count>10001)throw new InvalidDataException("CSV quá 10.000 sheet.");};
            for(int i=0;i<text.Length;i++){
                char c=text[i];if(quoted){if(c=='"'){if(i+1<text.Length&&text[i+1]=='"'){cell.Append('"');i++;}else{quoted=false;closed=true;}}else cell.Append(c);}
                else if(c==',')endCell();
                else if(c=='\r'||c=='\n'){if(c=='\r'&&i+1<text.Length&&text[i+1]=='\n')i++;endRow();}
                else if(c=='"'){if(cell.Length!=0||closed)throw new InvalidDataException("Dấu nháy CSV không hợp lệ.");quoted=true;}
                else{if(closed)throw new InvalidDataException("CSV có dữ liệu sau dấu nháy.");cell.Append(c);}
                if(cell.Length>32768)throw new InvalidDataException("Ô CSV quá dài.");
            }
            if(quoted)throw new InvalidDataException("CSV thiếu dấu nháy đóng.");
            if(cell.Length>0||cells.Count>0||closed)endRow();
            return rows;
        }
        internal static SheetSetPlan Read(string dst,string csv){
            dst=Path.GetFullPath(dst);
            if(!string.Equals(Path.GetExtension(dst),".dst",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Chọn file DST.");
            if(string.Equals(dst,Path.GetFullPath(csv),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("CSV không thể là DST.");
            string dh=FileHash(dst);byte[] bytes;
            using(var fs=new FileStream(csv,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(fs.Length>16*1024*1024)throw new InvalidDataException("CSV quá 16 MB.");bytes=new byte[(int)fs.Length];int n=0;while(n<bytes.Length){int got=fs.Read(bytes,n,bytes.Length-n);if(got==0)throw new EndOfStreamException();n+=got;}
            }
            string ch;using(var hash=System.Security.Cryptography.SHA256.Create())ch=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            string data=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');
            var rows=Csv(data);string[] required={"Id","Subset","Number","Title","DWG","Layout"};
            if(rows.Count<2||rows[0].Length<6||!rows[0].Take(6).SequenceEqual(required,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("CSV cần Id,Subset,Number,Title,DWG,Layout và các cột Custom:tên (nếu có).");
            var custom=rows[0].Skip(6).Select(x=>x.Trim()).ToArray();
            if(custom.Any(x=>!x.StartsWith("Custom:",StringComparison.OrdinalIgnoreCase)||string.IsNullOrWhiteSpace(x.Substring(7)))||custom.Select(x=>x.Substring(7).Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=custom.Length)throw new InvalidDataException("Cột Custom không hợp lệ hoặc trùng.");
            var list=new List<SheetSetItem>();var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in rows.Skip(1)){
                if(row.Length!=rows[0].Length||string.IsNullOrWhiteSpace(row[0])||!ids.Add(row[0].Trim())||string.IsNullOrWhiteSpace(row[4])||string.IsNullOrWhiteSpace(row[5]))throw new InvalidDataException("Dòng thiếu ID/DWG/Layout, sai số cột hoặc ID trùng.");
                foreach(var value in row)XmlConvert.VerifyXmlChars(value);
                var item=new SheetSetItem{Id=row[0].Trim(),Subset=row[1],Number=row[2],Title=row[3],Dwg=row[4],Layout=row[5]};
                for(int i=0;i<custom.Length;i++)item.Custom.Add(custom[i].Substring(7).Trim(),row[i+6]);list.Add(item);
            }
            if(FileHash(dst)!=dh)throw new InvalidDataException("DST thay đổi khi đọc CSV.");
            return new SheetSetPlan(dst,dh,ch,list);
        }
        internal void Batch(IEnumerable<string> selected,bool renumber,string prefix,int start,int step,int pad,string suffix,bool title,string find,string replace,string tpre,string tsuf){
            var ids=new HashSet<string>(selected,StringComparer.OrdinalIgnoreCase);if(ids.Count==0||ids.Any(id=>!After.Any(x=>StringComparer.OrdinalIgnoreCase.Equals(x.Id,id))))throw new InvalidDataException("Chọn ít nhất một Sheet hiện có.");
            if(renumber&&(start<0||step<1||pad<1||pad>12))throw new InvalidDataException("Số bắt đầu/bước nhảy/số chữ số không hợp lệ.");
            var order=After.Where(x=>ids.Contains(x.Id)).ToList();var changes=order.Select(x=>x.Copy()).ToList();long current=start;
            foreach(var x in changes){if(renumber){x.Number=prefix+current.ToString("D"+pad,CultureInfo.InvariantCulture)+suffix;current=checked(current+step);}if(title)x.Title=tpre+(string.IsNullOrEmpty(find)?x.Title:x.Title.Replace(find,replace))+tsuf;}
            for(int i=0;i<order.Count;i++){order[i].Number=changes[i].Number;order[i].Title=changes[i].Title;}
        }
        internal List<string> Issues(){
            var issues=new List<string>();
            if(Before.Count!=After.Count)issues.Add("Số sheet thay đổi.");
            else for(int i=0;i<Before.Count;i++){
                var b=Before[i];var a=After[i];
                if(b.Id!=a.Id||b.Subset!=a.Subset||b.Dwg!=a.Dwg||b.Layout!=a.Layout||!b.Custom.Keys.OrderBy(k=>k,StringComparer.OrdinalIgnoreCase).SequenceEqual(a.Custom.Keys.OrderBy(k=>k,StringComparer.OrdinalIgnoreCase),StringComparer.OrdinalIgnoreCase))issues.Add("Danh tính/đường dẫn/định nghĩa thuộc tính bị thay đổi: "+a.Id);
            }
            foreach(var g in After.GroupBy(x=>(x.Number??"").Trim(),StringComparer.OrdinalIgnoreCase))if(g.Key.Length==0||g.Count()>1)issues.Add(g.Key.Length==0?"Number trống: "+g.Count():"Number trùng: "+g.Key);
            var links=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(var x in After){
                if(string.IsNullOrWhiteSpace(x.Title))issues.Add("Title trống: "+x.Id);
                try{
                    string full=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(DstPath),x.Dwg));string key=full+"\u001f"+x.Layout.Trim();
                    int count;links.TryGetValue(key,out count);links[key]=count+1;
                    if(!string.Equals(Path.GetExtension(full),".dwg",StringComparison.OrdinalIgnoreCase)||!File.Exists(full))issues.Add("Không tìm thấy DWG hợp lệ: "+x.Id);
                }catch(System.Exception){issues.Add("Đường dẫn DWG không hợp lệ: "+x.Id);}
                foreach(string value in new[]{x.Id,x.Subset,x.Dwg,x.Layout,x.Number,x.Title}.Concat(x.Custom.Keys).Concat(x.Custom.Values))
                    try{if(value==null||value.Length>32768)throw new InvalidDataException();XmlConvert.VerifyXmlChars(value);}catch(System.Exception){issues.Add("Giá trị không hợp lệ: "+x.Id);}
            }
            foreach(var g in links.Where(p=>p.Value>1))issues.Add("Trùng liên kết DWG/Layout: "+g.Key.Replace("\u001f"," / "));
            try{if(FileHash(DstPath)!=DstSha)issues.Add("DST đã thay đổi; phải tạo lại bản xem trước.");}catch(System.Exception){issues.Add("Không xác minh được DST.");}
            return issues;
        }
        internal void Export(string path) {
            if(!string.Equals(Path.GetExtension(path),".xml",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Bản xem trước cần đuôi XML.");
            var issues=Issues();if(issues.Count>0)throw new InvalidDataException("Chưa thể xuất: "+string.Join("; ",issues.Take(5).ToArray()));
            var root=new XElement("HnlSheetSetPlan",new XAttribute("version","1"),new XAttribute("mode","PreviewOnly"),new XAttribute("nativeVerified",false),new XAttribute("dst",DstPath),new XAttribute("dstSha256",DstSha),new XAttribute("csvSha256",CsvSha));
            for(int i=0;i<After.Count;i++){
                var b=Before[i];var a=After[i];var row=new XElement("Sheet",new XAttribute("id",a.Id),new XElement("Subset",a.Subset),new XElement("DWG",a.Dwg),new XElement("Layout",a.Layout),new XElement("NumberBefore",b.Number),new XElement("NumberAfter",a.Number),new XElement("TitleBefore",b.Title),new XElement("TitleAfter",a.Title));
                foreach(var prop in a.Custom)row.Add(new XElement("Custom",new XAttribute("name",prop.Key),new XElement("Before",b.Custom[prop.Key]),new XElement("After",prop.Value)));
                root.Add(row);
            }
            // Atomic staging then create-only final rename. Never overwrite an existing file.
            string final=Path.GetFullPath(path), temp=final+"."+Guid.NewGuid().ToString("N")+".tmp";
            bool ownTemp=false;try{using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){ownTemp=true;new XDocument(root).Save(stream);stream.Flush(true);}if(FileHash(DstPath)!=DstSha)throw new InvalidDataException("DST thay đổi trước khi xuất.");File.Move(temp,final);ownTemp=false;}
            finally{if(ownTemp&&File.Exists(temp))File.Delete(temp);}
        }
    }
}
