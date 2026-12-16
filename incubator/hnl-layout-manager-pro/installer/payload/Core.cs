using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace HnlLayout {
    internal sealed class Sheet {
        public string Path, Name, Device, Media, Style, Handle, Rotation;
        public int Tab, Vp = -1;
        public bool Display, Checked = true;
        public string Validation;
        public string Key => Path + "\n" + Name;
        public string Warning => !string.IsNullOrEmpty(Validation) ? Validation : string.IsNullOrWhiteSpace(Device) || Device.Equals("None", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(Media) || Media.Equals("None", StringComparison.OrdinalIgnoreCase) ? "Thiếu cấu hình in" : !Device.EndsWith(".pc3", StringComparison.OrdinalIgnoreCase) || Device.IndexOf("PDF", StringComparison.OrdinalIgnoreCase) < 0 ? "Không phải PDF PC3" : "Cần xác minh khi in";
    }
    internal static class Core {
        internal static readonly StringComparer Cmp = StringComparer.OrdinalIgnoreCase;
        internal static List<Sheet> Merge(IEnumerable<Sheet> old, IEnumerable<Sheet> fresh) {
            var all = fresh.ToDictionary(x => x.Key, Cmp); var result = new List<Sheet>();
            foreach (var s in old) if (all.TryGetValue(s.Key, out var n)) { n.Checked = s.Checked; result.Add(n); all.Remove(s.Key); }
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
        internal static bool SameSetup(Sheet a, Sheet b) => Cmp.Equals(a.Handle,b.Handle) && Cmp.Equals(a.Device,b.Device) && Cmp.Equals(a.Media,b.Media) && Cmp.Equals(a.Style,b.Style) && Cmp.Equals(a.Rotation,b.Rotation);
        internal static void SaveProject(string path, IEnumerable<Sheet> rows) {
            var xml = new XDocument(new XElement("HnlLayoutProject", new XAttribute("version","1"), rows.Select(s => new XElement("Sheet", new XAttribute("dwg",s.Path), new XAttribute("layout",s.Name), new XAttribute("checked",s.Checked)))));
            using (var f = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) xml.Save(f);
        }
        private static string AbsoluteDwg(string path) { if(string.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)) throw new InvalidDataException("DWG phải dùng đường dẫn tuyệt đối."); return Path.GetFullPath(path); }
        internal static List<Sheet> ReadProject(string path) {
            using (var r = XmlReader.Create(path,new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4000000 })) {
                var root = XDocument.Load(r).Root;
                if (root == null || root.Name != "HnlLayoutProject" || (string)root.Attribute("version") != "1") throw new InvalidDataException("Hồ sơ không đúng định dạng.");
                var rows = root.Elements("Sheet").Select(x => new Sheet { Path = AbsoluteDwg((string)x.Attribute("dwg")), Name = (string)x.Attribute("layout"), Checked = (bool)x.Attribute("checked") }).ToList();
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
        internal static bool PdfHeader(string path) {
            using(var f = File.OpenRead(path)) { var b = new byte[5]; return f.Length > 5 && f.Read(b,0,5)==5 && System.Text.Encoding.ASCII.GetString(b)=="%PDF-"; }
        }
    }
}
