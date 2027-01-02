using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
namespace HNL.HGP
{
    public static class HgpText {
        static readonly string LanguagePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HNL","GeometryPropertiesPro","language-v1.txt");
        static HgpText(){English=Load(LanguagePath);}
        public static void SavePreference(bool english){Save(LanguagePath,english);Set(english);}
        public static bool English{get;private set;}
        public static string T(string vietnamese,string english){return English?english:vietnamese;}
        public static void Set(bool english){English=english;}
        public static bool Load(string path){try{return File.Exists(path)&&new FileInfo(path).Length<8&&File.ReadAllText(path)=="en";}catch{return false;}}
        public static void Save(string path,bool english){Directory.CreateDirectory(Path.GetDirectoryName(path));var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,english?"en":"vi",new UTF8Encoding(false));if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
    }
    public sealed class MeasureRow
    {
        public readonly string Handle,Kind;
        public readonly double? Area,Length,Volume,FieldLength;public readonly string LengthProperty;
        public readonly bool Included;
        public MeasureRow(string handle,string kind,double? area,double? length,double? volume,bool included,double? fieldLength=null,string lengthProperty=null,bool explicitField=false){Handle=handle;Kind=kind;Area=Valid(area);Length=Valid(length);Volume=Valid(volume);Included=included;FieldLength=explicitField?Valid(fieldLength):Length;LengthProperty=explicitField?lengthProperty:(Length.HasValue?"Length":null);}
        static double? Valid(double? x){return x.HasValue&&!double.IsNaN(x.Value)&&!double.IsInfinity(x.Value)?x:null;}
    }
    public sealed class Totals
    {
        public readonly int Count,WithoutNumbers,Skipped;public readonly double S,L,V;
        public Totals(int n,int without,int skipped,double s,double l,double v){Count=n;WithoutNumbers=without;Skipped=skipped;S=s;L=l;V=v;}
    }
    public sealed class QuantityAccumulator {
        double sum,correction;
        public void Add(double value){if(double.IsNaN(value)||double.IsInfinity(value))throw new ArgumentException(HgpText.T("Kết quả ngoài phạm vi số.","Result is outside numeric range."));double next=sum+value;if(double.IsNaN(next)||double.IsInfinity(next))throw new ArgumentException(HgpText.T("Tổng vượt phạm vi số.","Total exceeds numeric range."));correction+=Math.Abs(sum)>=Math.Abs(value)?(sum-next)+value:(value-next)+sum;sum=next;}
        public double Value{get{double value=sum+correction;if(double.IsInfinity(value)||double.IsNaN(value))throw new ArgumentException(HgpText.T("Tổng vượt phạm vi số.","Total exceeds numeric range."));return value;}}
        public static double Scale(double value,double k,int power){for(int i=0;i<power;i++)value*=k;return value;}
    }
    public static class Geometry
    {
        public static Totals Calculate(IEnumerable<MeasureRow> rows,double k){
            if(double.IsNaN(k)||double.IsInfinity(k)||k<=0)throw new ArgumentException(HgpText.T("Hệ số phải dương.","Scale factor must be positive."));
            var area=new QuantityAccumulator();var len=new QuantityAccumulator();var vol=new QuantityAccumulator();int count=0,none=0,skip=0;
            foreach(var r in rows.GroupBy(x=>x.Handle).Select(x=>x.First())){
                if(!r.Included){skip++;continue;}count++;if(!r.Area.HasValue&&!r.Length.HasValue&&!r.Volume.HasValue)none++;
                area.Add(QuantityAccumulator.Scale(r.Area??0,k,2));len.Add(QuantityAccumulator.Scale(r.Length??0,k,1));vol.Add(QuantityAccumulator.Scale(r.Volume??0,k,3));
            }
            double s=area.Value,l=len.Value,v=vol.Value;
            if(double.IsNaN(s)||double.IsInfinity(s)||double.IsNaN(l)||double.IsInfinity(l)||double.IsNaN(v)||double.IsInfinity(v))throw new ArgumentException(HgpText.T("Kết quả ngoài phạm vi số.","Result is outside numeric range."));
            return new Totals(count,none,skip,s,l,v);
        }
        public static double ParseScale(string value){double k;string s=(value??"").Trim();if(s.Contains(".")&&s.Contains(","))throw new ArgumentException(HgpText.T("Không dùng dấu hàng nghìn.","Do not use thousands separators."));if(!double.TryParse(s.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out k)||double.IsNaN(k)||double.IsInfinity(k)||k<=0)throw new ArgumentException(HgpText.T("Hệ số phải dương.","Scale factor must be positive."));return k;}
        public static string Display(double x){return x.ToString("F4",CultureInfo.InvariantCulture);}
    }
    // These choices are requests for fallback, not registrations in the CAD command stack.
    public sealed class ShortcutChoices {
        readonly HashSet<string> enabled=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool Enabled(string command){return NativeCommands.All.Contains(command,StringComparer.OrdinalIgnoreCase)&&enabled.Contains(command);}
        public void Set(string command,bool on){if(!NativeCommands.All.Contains(command,StringComparer.OrdinalIgnoreCase))return;if(on)enabled.Add(command);else enabled.Remove(command);}
        public void SetAll(bool on){enabled.Clear();if(on)foreach(var command in NativeCommands.All)enabled.Add(command);}
        public string[] Selected{get{return NativeCommands.All.Where(Enabled).ToArray();}}
        public string Encode(){return "HGP-SHORTCUTS-1\n"+string.Join("\n",Selected)+"\n";}
        public static ShortcutChoices Decode(string s){var result=new ShortcutChoices();if(string.IsNullOrEmpty(s)||s.Length>512)return result;var names=s.Replace("\r","").Split('\n');if(names[0]!="HGP-SHORTCUTS-1")return result;foreach(var name in names.Skip(1).Where(x=>x!="")){if(!NativeCommands.All.Contains(name,StringComparer.Ordinal))return new ShortcutChoices();result.Set(name,true);}return result;}
        public static ShortcutChoices Load(string path){try{return File.Exists(path)&&new FileInfo(path).Length<=512?Decode(File.ReadAllText(path)):new ShortcutChoices();}catch{return new ShortcutChoices();}}
        public void Save(string path){var dir=Path.GetDirectoryName(path);Directory.CreateDirectory(dir);string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,Encode(),new UTF8Encoding(false));if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
        public string Fallback(string name,bool active,bool idle,bool confirmed){return active&&idle&&confirmed&&Enabled(name)?"HGP_"+NativeCommands.All.Single(x=>string.Equals(x,name,StringComparison.OrdinalIgnoreCase)):null;}
    }
    public static class NativeCommands { public static readonly string[] All={"TKT","CFM","APFIELD","CFA","CFE","CFL","CFB","CFS","BAS","BASC","HNLATTSEL","HNLSEL","BASD","AF","AFM","LF","LFM","BF","OFT","FIELDOBJECTS"}; }
    public static class NativeRoutePolicy {
        public static string Normalize(string command){return (command??"").Trim().TrimStart('_','.').ToUpperInvariant();}
        public static bool IsRelay(string command){return Normalize(command)=="HGP";}
        public static bool Allowed(HgpAction action,string route){return action==HgpAction.Add||action==HgpAction.Remove||action==HgpAction.Native&&NativeCommands.All.Contains(route,StringComparer.Ordinal);}
        public static bool CanRun(HgpAction action,string route,bool sameDocument,bool sameView,bool alive,bool unexpired){return sameDocument&&sameView&&alive&&unexpired&&Allowed(action,route);}
        public static bool SelectionResult(string command){var name=Normalize(command);return name=="HGP"||new[]{"HGP_","HGP_NATIVE_"}.Any(prefix=>new[]{"BAS","BASC","HNLATTSEL","HNLSEL","CFM","APFIELD","CFE","CFA","CFL","CFB","CFS"}.Any(route=>name==prefix+route));}
    }
#if !HGP_NATIVE_ONLY
    public static class Payload
    {
        public const string OriginalSha="3bfc0008b138aeff573285a133918f60bb977b22a9e1d5feae2db58003a063bf";
        public const string OriginalName="HGP_TKT_V101_ORIGINAL.lsp";
        public const string ExecName="HGP_TKT_V101_EXEC.lsp";
        public const string Entry="HGP_V101_RUN_3BFC0008";
        public const string OldDeclaration="(defun c:TKT (";
        public const string NewDeclaration="(defun HGP_V101_BODY_3BFC0008 (";
        public const string Scope="\r\n;; HGP isolated invocation - no definition of c:TKT.\r\n(defun HGP_V101_RUN_3BFC0008 (scale / hgp:key hgp:pair hgp:vars d_chr d_str d_text *AP_SETTINGSLIST* *AP_SORTCONTEXT* *AP_SORTRETURNSTATE* *BLKCUSTCOLCOUNT* *BLKCUSTLBLLIST* *BLKCUSTTAGLIST* *BLKCUSTVALLIST* *BLKDISABLEDCUSTOM* *BLKHDRCD* *BLKHDRDT* *BLKHDRSTT* *BLKHDRTEN* *BLKHDRTT* *BLKROWORDER* *BLKSELECTEDORDERIDX* *BLKSHOWCD* *BLKSHOWDT* *BLKSHOWSTT* *BLKSHOWTEN* *BLKSHOWTT* *BLKTAGCD* *BLKTAGDT* *BLKTAGSTT* *BLKTAGTEN* *BLKTAGTT* *BLKTEMPLATENAME* *BTAVAILABLEIDX* *BTAVAILABLETAGS* *BTAVAILABLEVALS* *BTCUSTCOLCOUNT* *BTCUSTEXPRLIST* *BTCUSTLBLLIST* *BTCUSTMODELIST* *BTCUSTTAGLIST* *BTDISABLEDCUSTOM* *BTEXPRATTRS* *BTEXPRPOS* *BTEXPRTEXT* *BTFORMULAERROR* *BTHDRCD* *BTHDRDT* *BTHDRSTT* *BTHDRTEN* *BTHDRTT* *BTMAPTARGETIDX* *BTPREVIEWCOLCOUNT* *BTPREVIEWERRORCOUNT* *BTPREVIEWFIRSTERROR* *BTPREVIEWHIDDENROWS* *BTPREVIEWLINES* *BTPREVIEWMAXROWS* *BTPREVIEWPAGE* *BTPREVIEWSUMMARY* *BTROWORDER* *BTSELECTEDORDERIDX* *BTSHOWCD* *BTSHOWDT* *BTSHOWSTT* *BTSHOWTEN* *BTSHOWTT* *BTSORTK1* *BTSORTK2* *BTSORTK3* *BTSORTO1* *BTSORTO2* *BTSORTO3* *BTSTARTNUM* *BTTAGCD* *BTTAGDT* *BTTAGSTT* *BTTAGTEN* *BTTAGTT* *BTTEMPLATENAME* *BTUSEEXACTBLOCK* *CD* *CHIEUDAI* *CHIEU_DAI* *CUST* *CUSTCOLCOUNT* *DIENTICH* *DIEN_TICH* *DISABLEDCUSTOM* *DT* *GEOMSCALEFACTOR* *GRPLAYER* *ISEXPANDED* *LAYASCOLUMN* *LAYASPREFIX* *LINKDATATOTBL* *MODELIST* *OBJTEXTHEIGHT* *PREFIXSTR* *ROWORDER* *SHOW* *SORTK1* *SORTK2* *SORTK3* *SORTO1* *SORTO2* *SORTO3* *STARTNUM* *STT* *SUFFIXSTR* *TBLCUSTCOLCOUNT* *TBLCUSTLBLLIST* *TBLCUSTVALLIST* *TBLDISABLEDCUSTOM* *TBLHDRCD* *TBLHDRDT* *TBLHDRSTT* *TBLHDRTEN* *TBLHDRTT* *TBLROWORDER* *TBLSELECTEDORDERIDX* *TBLSHOWCD* *TBLSHOWDT* *TBLSHOWSTT* *TBLSHOWTEN* *TBLSHOWTT* *TBLTEXTHEIGHT* *TEN* *TEXTSTYLEIDX* *THETICH* *THE_TICH* *TT* *USEBLOCKATT* *USEEXACTBLOCK*)\r\n  (setq hgp:vars '(*AP_SETTINGSLIST* *AP_SORTCONTEXT* *AP_SORTRETURNSTATE* *BLKCUSTCOLCOUNT* *BLKCUSTLBLLIST* *BLKCUSTTAGLIST* *BLKCUSTVALLIST* *BLKDISABLEDCUSTOM* *BLKHDRCD* *BLKHDRDT* *BLKHDRSTT* *BLKHDRTEN* *BLKHDRTT* *BLKROWORDER* *BLKSELECTEDORDERIDX* *BLKSHOWCD* *BLKSHOWDT* *BLKSHOWSTT* *BLKSHOWTEN* *BLKSHOWTT* *BLKTAGCD* *BLKTAGDT* *BLKTAGSTT* *BLKTAGTEN* *BLKTAGTT* *BLKTEMPLATENAME* *BTAVAILABLEIDX* *BTAVAILABLETAGS* *BTAVAILABLEVALS* *BTCUSTCOLCOUNT* *BTCUSTEXPRLIST* *BTCUSTLBLLIST* *BTCUSTMODELIST* *BTCUSTTAGLIST* *BTDISABLEDCUSTOM* *BTEXPRATTRS* *BTEXPRPOS* *BTEXPRTEXT* *BTFORMULAERROR* *BTHDRCD* *BTHDRDT* *BTHDRSTT* *BTHDRTEN* *BTHDRTT* *BTMAPTARGETIDX* *BTPREVIEWCOLCOUNT* *BTPREVIEWERRORCOUNT* *BTPREVIEWFIRSTERROR* *BTPREVIEWHIDDENROWS* *BTPREVIEWLINES* *BTPREVIEWMAXROWS* *BTPREVIEWPAGE* *BTPREVIEWSUMMARY* *BTROWORDER* *BTSELECTEDORDERIDX* *BTSHOWCD* *BTSHOWDT* *BTSHOWSTT* *BTSHOWTEN* *BTSHOWTT* *BTSORTK1* *BTSORTK2* *BTSORTK3* *BTSORTO1* *BTSORTO2* *BTSORTO3* *BTSTARTNUM* *BTTAGCD* *BTTAGDT* *BTTAGSTT* *BTTAGTEN* *BTTAGTT* *BTTEMPLATENAME* *BTUSEEXACTBLOCK* *CD* *CHIEUDAI* *CHIEU_DAI* *CUST* *CUSTCOLCOUNT* *DIENTICH* *DIEN_TICH* *DISABLEDCUSTOM* *DT* *GEOMSCALEFACTOR* *GRPLAYER* *ISEXPANDED* *LAYASCOLUMN* *LAYASPREFIX* *LINKDATATOTBL* *MODELIST* *OBJTEXTHEIGHT* *PREFIXSTR* *ROWORDER* *SHOW* *SORTK1* *SORTK2* *SORTK3* *SORTO1* *SORTO2* *SORTO3* *STARTNUM* *STT* *SUFFIXSTR* *TBLCUSTCOLCOUNT* *TBLCUSTLBLLIST* *TBLCUSTVALLIST* *TBLDISABLEDCUSTOM* *TBLHDRCD* *TBLHDRDT* *TBLHDRSTT* *TBLHDRTEN* *TBLHDRTT* *TBLROWORDER* *TBLSELECTEDORDERIDX* *TBLSHOWCD* *TBLSHOWDT* *TBLSHOWSTT* *TBLSHOWTEN* *TBLSHOWTT* *TBLTEXTHEIGHT* *TEN* *TEXTSTYLEIDX* *THETICH* *THE_TICH* *TT* *USEBLOCKATT* *USEEXACTBLOCK*))\r\n  (if (boundp '*HGP_V101_STATE_3BFC0008*) (foreach hgp:pair *HGP_V101_STATE_3BFC0008* (set (car hgp:pair) (cdr hgp:pair))))\r\n  (setq *GeomScaleFactor* scale *IsExpanded* T)\r\n  (HGP_V101_BODY_3BFC0008)\r\n  (setq *HGP_V101_STATE_3BFC0008* (mapcar '(lambda (hgp:key) (cons hgp:key (eval hgp:key))) hgp:vars))\r\n  (princ))\r\n";
        public static string Sha(byte[] bytes){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        public static byte[] Transform(byte[] source,string expectedSha){
            if(!string.Equals(Sha(source),expectedSha,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException(HgpText.T("LISP gốc sai SHA256. Không thực thi.","Original LISP SHA256 mismatch. Not executed."));
            var utf=new UTF8Encoding(false,true);string t=utf.GetString(source);
            int i=t.IndexOf(OldDeclaration,StringComparison.Ordinal);
            if(i<0||i!=t.LastIndexOf(OldDeclaration,StringComparison.Ordinal))throw new InvalidOperationException(HgpText.T("Điểm vào TKT không đúng bản đã duyệt.","TKT entry point does not match approved version."));
            return utf.GetBytes(t.Substring(0,i)+NewDeclaration+t.Substring(i+OldDeclaration.Length)+Scope);
        }
        public sealed class Module
        {
            public readonly string Key,OriginalSha,ExecSha,Namespace;public readonly string[] Commands;
            public Module(string key,string origin,string exec,string ns,string[] commands){Key=key;OriginalSha=origin;ExecSha=exec;Namespace=ns;Commands=commands;}
            public string OriginalFile{get{return "HGP_"+Key+"_ORIGINAL.lsp";}}
            public string ExecFile{get{return "HGP_"+Key+"_EXEC.lsp";}}
            public string Call(string command){if(!Commands.Contains(command,StringComparer.Ordinal))throw new ArgumentException(HgpText.T("Lệnh không hợp lệ.","Invalid command."));return Key=="TKT_V101"?Namespace:Namespace+":CMD_"+command;}
        }
        public static readonly Module[] Modules={
            new Module("TKT_V101","3bfc0008b138aeff573285a133918f60bb977b22a9e1d5feae2db58003a063bf","13a36629edb4d99965e8c1a3b3a348163db51cc94c2d5449ce9fe3d7ff0a530a","HGP_V101_RUN_3BFC0008",new[]{"TKT"}),
            new Module("FM","ec8275383c29db25e8f47527fcb720df1640cb59a312358ac1e23474b1edb7f5","4a5e38f54f730c956a23e9de652f835071aa201627f1daa43be4250e5546d4a5","HGPFM",new[]{"CFE","CFA","CFL","CFB","CFS","CFM","APFIELD"}),
            new Module("BAS","829dc850da8ca87dd06cf303002ae29f4c93840bf41646e9555341a6fdf31d04","b51007c157a34554ec8f2f660c73f5d389d959ce44c18ccf7ccc68c7a6b42aaf","HGPAS",new[]{"HNLATTSEL","BASD","BAS","HNLSEL"}),
            new Module("LA","56e9788c54b5373aba1ad39b655ce7c9ab35feb30d09a45a9cc99acce790e766","e07044d8c5b908ce06b8c4bcbc5a06e518fd49ca9b0f69306a4567e647b455d4","HGPLA",new[]{"LFM","LF","AFM","AF","BF"}),
            new Module("OFT","10d5bb70000c865496d15e8a740d66ad345b68ab9229334519a3177ae2b6946d","1b403667b4a1d3d60d4e78ba9aaa0a145d24404edb2c3fb1ae453f67aab8d5db","HGPOFT",new[]{"OFT"}),
        };
        public static Module Resolve(string command){return Modules.Single(m=>m.Commands.Contains(command,StringComparer.Ordinal));}
        public static string VerifyInstalled(string resources,string command="TKT"){
            Module m=Resolve(command);var source=Path.Combine(resources,m.OriginalFile);var exec=Path.Combine(resources,m.ExecFile);
            if(!File.Exists(source)||!File.Exists(exec))throw new InvalidOperationException(HgpText.T("Thiếu payload ","Missing payload ")+m.Key+HgpText.T("; cài lại từ ZIP riêng đã xác minh.","; reinstall from verified private ZIP."));
            if(Sha(File.ReadAllBytes(source))!=m.OriginalSha||Sha(File.ReadAllBytes(exec))!=m.ExecSha)throw new InvalidOperationException("Payload "+m.Key+HgpText.T(" sai SHA256. Không thực thi."," SHA256 mismatch. Not executed."));
            return exec;
        }
    }
#endif
}