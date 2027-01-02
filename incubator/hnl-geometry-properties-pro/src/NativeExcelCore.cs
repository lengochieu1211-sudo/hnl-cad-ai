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
        public sealed class ShapeBudget {
            int rows,cols;public int Rows{get{return rows;}}public int Columns{get{return cols;}}
            public void Add(int nr,int nc){if(nr<=0||nc<=0)throw new ArgumentException(HgpText.T("Bảng không có ô.","Table has no cells."));long next=(long)rows+nr+(rows==0?0:2);int width=Math.Max(cols,nc);if(next>1048576||width>16384||next*width>2000000)throw new ArgumentException(HgpText.T("Dữ liệu Excel quá lớn; chia bảng để xuất.","Excel data is too large; split tables for export."));rows=(int)next;cols=width;}
        }
        public static string Address(int row,int col){if(row<1||row>1048576||col<1||col>16384)throw new ArgumentOutOfRangeException("Excel address");string letters="";while(col>0){col--;letters=(char)('A'+col%26)+letters;col/=26;}return letters+row.ToString(CultureInfo.InvariantCulture);}
        public static object[,] SliceRows(object[,] matrix,int offset,int count){if(offset<0||count<1||offset+count>matrix.GetLength(0))throw new ArgumentOutOfRangeException("Excel row slice");var x=new object[count,matrix.GetLength(1)];for(int r=0;r<count;r++)for(int c=0;c<x.GetLength(1);c++)x[r,c]=matrix[offset+r,c];return x;}
        public static bool IsFieldCode(string value){return !string.IsNullOrEmpty(value)&&value.IndexOf("%<",StringComparison.Ordinal)>=0&&value.IndexOf(">%",StringComparison.Ordinal)>=0;}
        public static object[,] Build(IEnumerable<string[,]> tables){
            var a=tables.ToArray();if(a.Length==0)throw new ArgumentException(HgpText.T("Chưa chọn bảng.","No table selected."));var budget=new ShapeBudget();foreach(var table in a)budget.Add(table.GetLength(0),table.GetLength(1));
            var output=new object[budget.Rows,budget.Columns];int offset=0;foreach(var table in a){for(int r=0;r<table.GetLength(0);r++)for(int c=0;c<table.GetLength(1);c++)output[r+offset,c]=SafeText(table[r,c]);offset+=table.GetLength(0)+2;}return output;
        }
    }
}
