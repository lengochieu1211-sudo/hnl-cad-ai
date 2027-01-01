using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HNL.HDP
{
    public sealed class Rect
    {
        public readonly double L,B,R,T;
        public Rect(double l,double b,double r,double t)
        {
            L=Math.Min(l,r);B=Math.Min(b,t);R=Math.Max(l,r);T=Math.Max(b,t);
            if(!Finite(l)||!Finite(b)||!Finite(r)||!Finite(t)||Width<=1e-6||Height<=1e-6||
                Width>1e9||Height>1e9||Math.Abs(L)>1e12||Math.Abs(R)>1e12||Math.Abs(B)>1e12||Math.Abs(T)>1e12)
                throw new ArgumentException("Phạm vi không hợp lệ hoặc quá lớn.");
        }
        public double Width {get{return R-L;}}
        public double Height {get{return T-B;}}
        public double X {get{return L+Width/2;}}
        public double Y {get{return B+Height/2;}}
        public static bool Finite(double x){return !double.IsNaN(x)&&!double.IsInfinity(x);}
    }

    public sealed class Options
    {
        public string Code="HDP", Title="Mặt bằng thi công", Note="";
        public bool Section, Index=true, Dimensions=true, Slash=true;
        public int Paper=3, Denominator=50, Columns=0, Rows=0;
        public double MillimetersPerUnit=0, OverlapMm=0, TopReserveMm=20;
    }
    public sealed class Sheet
    {
        public readonly string Name,ID;
        public readonly Rect Source,PaperViewport;
        public readonly double ModelToPaper;
        public readonly int Denominator,Row,Column;
        public readonly bool Index;
        public Sheet(string name,string id,Rect source,Rect viewport,double scale,int den,int row,int col,bool index)
        {Name=name;ID=id;Source=source;PaperViewport=viewport;ModelToPaper=scale;Denominator=den;Row=row;Column=col;Index=index;}
        public double PaperX(double x){return PaperViewport.X+(x-Source.X)*ModelToPaper;}
        public double PaperY(double y){return PaperViewport.Y+(y-Source.Y)*ModelToPaper;}
        public override string ToString(){return Name+"   |   1:"+Denominator+"   |   "+Math.Round(Source.Width*ModelToPaper*Denominator,1).ToString(CultureInfo.InvariantCulture)+" × "+Math.Round(Source.Height*ModelToPaper*Denominator,1).ToString(CultureInfo.InvariantCulture)+" mm";}
    }
    public sealed class Plan
    {
        public readonly Rect Bounds;
        public readonly double PaperWidth,PaperHeight;
        public readonly int Columns,Rows;
        public readonly List<Sheet> Sheets;
        public readonly Options Settings;
        public Plan(Rect bounds,double w,double h,int cols,int rows,List<Sheet> sheets,Options settings)
        {Bounds=bounds;PaperWidth=w;PaperHeight=h;Columns=cols;Rows=rows;Sheets=sheets;Settings=settings;}
    }
    public static class Planner
    {
        static string Name(string raw, HashSet<string> used)
        {
            string candidate=raw; for(int i=2;used.Contains(candidate);i++){if(i>9999)throw new InvalidOperationException("Quá nhiều layout trùng tên.");candidate=raw+"-"+i.ToString("00");}used.Add(candidate);return candidate;
        }
        static int Count(double len,double max,double overlap,int requested)
        {
            if(requested<0||requested>40)throw new ArgumentException("Số hàng/cột từ 0 đến 40.");
            if(overlap>=max)throw new ArgumentException("Phần chồng lấn phải nhỏ hơn kích thước tối đa của một khu.");
            double calculated=Math.Max(1,Math.Ceiling((len-overlap)/(max-overlap)-1e-9));
            if(calculated>40)throw new ArgumentException("Vượt 40 hàng/cột. Tăng tỷ lệ mẫu số hoặc tăng khổ in.");
            int n=requested==0?(int)calculated:requested;
            if(n<calculated)throw new ArgumentException("Số hàng/cột không đủ để giữ đúng tỷ lệ trên khổ in.");
            if(n>1&&overlap>=len)throw new ArgumentException("Chồng lấn lớn hơn phạm vi.");
            return n;
        }
        static Rect Frame(Rect source,double factor,double w,double h,double topReserve)
        {
            double width=source.Width*factor,height=source.Height*factor;
            if(width> w-50+1e-6||height>h-62-topReserve+1e-6||width<5||height<5)
                throw new ArgumentException("Khung nhìn không vừa hoặc quá nhỏ; chọn lại tỷ lệ/phạm vi.");
            double cx=w/2,cy=(62+h-topReserve)/2;
            return new Rect(cx-width/2,cy-height/2,cx+width/2,cy+height/2);
        }
        public static Plan Build(Rect region, Options o, IEnumerable<string> existing)
        {
            if(region==null||o==null)throw new ArgumentNullException();
            if(!Regex.IsMatch(o.Code??"","^[A-Za-z0-9_-]{1,24}$"))
                throw new ArgumentException("Mã bản vẽ: 1–24 ký tự A-Z, 0-9, gạch ngang hoặc gạch dưới.");
            if(string.IsNullOrWhiteSpace(o.Title)||o.Title.Length>56||o.Title.IndexOfAny(new[]{'\n','\r'})>=0)
                throw new ArgumentException("Tên bản vẽ: 1–56 ký tự, một dòng.");
            if(o.Note==null||o.Note.Length>70||o.Note.IndexOfAny(new[]{'\n','\r'})>=0)
                throw new ArgumentException("Ghi chú tối đa 70 ký tự, một dòng.");
            if(!Rect.Finite(o.MillimetersPerUnit)||o.MillimetersPerUnit<0.001||o.MillimetersPerUnit>10000)
                throw new ArgumentException("Chọn đơn vị model đúng với bản vẽ.");
            if(o.Denominator<1||o.Denominator>5000)throw new ArgumentException("Tỷ lệ 1:1 đến 1:5000.");
            if(!Rect.Finite(o.OverlapMm)||o.OverlapMm<0)throw new ArgumentException("Chồng lấn không âm.");
            if(!Rect.Finite(o.TopReserveMm)||o.TopReserveMm<20||o.TopReserveMm>50)throw new ArgumentException("Khoảng trống chú thích không hợp lệ.");
            double w,h; if(o.Paper==3){w=420;h=297;}else if(o.Paper==2){w=594;h=420;}else if(o.Paper==1){w=841;h=594;}else if(o.Paper==0){w=1189;h=841;}else throw new ArgumentException("Chọn A0–A3.");
            double scale=o.MillimetersPerUnit/o.Denominator,maxW=(w-50)/scale,maxH=(h-62-o.TopReserveMm)/scale,ov=o.OverlapMm/o.MillimetersPerUnit;
            int nx=Count(region.Width,maxW,ov,o.Columns),ny=Count(region.Height,maxH,ov,o.Rows);
            if(nx*ny>100)throw new ArgumentException("Giới hạn 100 bản vẽ chi tiết trong một lệnh.");
            double tw=(region.Width+(nx-1)*ov)/nx,th=(region.Height+(ny-1)*ov)/ny,dx=tw-ov,dy=th-ov;
            if(dx<=0||dy<=0)throw new ArgumentException("Lưới chia không hợp lệ.");
            var names=new HashSet<string>(existing??new string[0],StringComparer.OrdinalIgnoreCase);
            var sheets=new List<Sheet>();
            if(o.Index)
            {
                double required=Math.Max(region.Width*o.MillimetersPerUnit/(w-50),region.Height*o.MillimetersPerUnit/(h-62-o.TopReserveMm));
                if(required>10000)throw new ArgumentException("Mặt bằng tổng quá lớn cho bản chỉ mục. Chia nhỏ phạm vi.");
                int need=Math.Max(o.Denominator,(int)Math.Ceiling(required-1e-8)),den=0;
                foreach(int standard in new[]{1,2,5,10,20,25,50,75,100,125,150,200,250,300,400,500,750,1000,1500,2000,2500,5000,7500,10000})
                    if(standard>=need){den=standard;break;}
                if(den==0)throw new ArgumentException("Không có tỷ lệ bản tổng phù hợp.");
                double f=o.MillimetersPerUnit/den;
                string n=Name(o.Code+"-00",names);
                sheets.Add(new Sheet(n,"00",region,Frame(region,f,w,h,o.TopReserveMm),f,den,0,0,true));
            }
            for(int row=0;row<ny;row++)
            for(int col=0;col<nx;col++)
            {
                // Index from top-left. Last edges clamp exactly, with no accumulated drift.
                double l=col==0?region.L:region.L+col*dx;
                double r=col==nx-1?region.R:l+tw;
                double t=row==0?region.T:region.T-row*dy;
                double b=row==ny-1?region.B:t-th;
                var src=new Rect(l,b,r,t); string id=(o.Section?"CT":"K")+(row*nx+col+1).ToString("00");
                sheets.Add(new Sheet(Name(o.Code+"-"+id,names),id,src,Frame(src,scale,w,h,o.TopReserveMm),scale,o.Denominator,row+1,col+1,false));
            }
            var copy=new Options{Code=o.Code,Title=o.Title,Note=o.Note,Section=o.Section,Index=o.Index,Dimensions=o.Dimensions,Slash=o.Slash,Paper=o.Paper,Denominator=o.Denominator,Columns=o.Columns,Rows=o.Rows,MillimetersPerUnit=o.MillimetersPerUnit,OverlapMm=o.OverlapMm,TopReserveMm=o.TopReserveMm};
            return new Plan(region,w,h,nx,ny,sheets,copy);
        }
    }
}
