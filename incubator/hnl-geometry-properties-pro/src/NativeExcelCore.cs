using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
namespace HNL.HGP {
    public static class NativeExcelCore {
        static readonly Regex AcadUnicode=new Regex(@"\\U\+([0-9A-Fa-f]{4})",RegexOptions.CultureInvariant);
        public static string SafeText(string value){
            string text=AcadUnicode.Replace(value??"",m=>((char)int.Parse(m.Groups[1].Value,NumberStyles.HexNumber,CultureInfo.InvariantCulture)).ToString());
            string trim=text.TrimStart(' ','\t','\r','\n');if(trim.Length==0)return text;
            if("=+-@".IndexOf(trim[0])>=0){double n;if(!double.TryParse(trim.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out n)||double.IsNaN(n)||double.IsInfinity(n))return "'"+text;}
            return text;
        }
        public static object[,] Build(IEnumerable<string[,]> tables){
            var a=tables.ToArray();if(a.Length==0)throw new ArgumentException(HgpText.T("Chưa chọn bảng.","No table selected."));int rows=0,cols=0;
            foreach(var table in a){checked{rows+=table.GetLength(0)+2;}cols=Math.Max(cols,table.GetLength(1));}rows-=2;
            if(rows<=0||cols<=0||rows>1048576||cols>16384||(long)rows*cols>2000000)throw new ArgumentException(HgpText.T("Dữ liệu Excel quá lớn; chia bảng để xuất.","Excel data is too large; split tables for export."));
            var output=new object[rows,cols];int offset=0;foreach(var table in a){for(int r=0;r<table.GetLength(0);r++)for(int c=0;c<table.GetLength(1);c++)output[r+offset,c]=SafeText(table[r,c]);offset+=table.GetLength(0)+2;}return output;
        }
    }
}
