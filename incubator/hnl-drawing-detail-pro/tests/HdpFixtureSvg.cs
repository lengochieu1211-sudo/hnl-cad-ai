using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HNL.HDP;
static class HdpFixtureSvg
{
    static string N(double n){return n.ToString("0.###",CultureInfo.InvariantCulture);}
    static void Line(StringBuilder s,double x,double y,double xx,double yy,string c,double width=1.1,string dash=""){
        s.Append("<line x1='"+N(x)+"' y1='"+N(y)+"' x2='"+N(xx)+"' y2='"+N(yy)+"' stroke='"+c+"' stroke-width='"+N(width)+"'"+(dash.Length>0?" stroke-dasharray='"+dash+"'":"")+"/>");
    }
    static void Rect(StringBuilder s,double x,double y,double w,double h,string c,string fill="none",double sw=1){
        s.Append("<rect x='"+N(x)+"' y='"+N(y)+"' width='"+N(w)+"' height='"+N(h)+"' stroke='"+c+"' fill='"+fill+"' stroke-width='"+N(sw)+"'/>");
    }
    static void T(StringBuilder s,double x,double y,string t,int size=16,string color="#172d46"){
        s.Append("<text x='"+N(x)+"' y='"+N(y)+"' font-family='Arial, sans-serif' font-size='"+size+"' fill='"+color+"'>"+System.Security.SecurityElement.Escape(t)+"</text>");
    }
    static StringBuilder Start(string head,string sub){
        var s=new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='1040' height='740' viewBox='0 0 1040 740'><rect width='1040' height='740' fill='#f5f8fb'/>");
        T(s,35,42,head,26);T(s,35,67,sub,15,"#52667a");return s;
    }
    static void Finish(StringBuilder s,string dest,string name){s.Append("</svg>");File.WriteAllText(Path.Combine(dest,name),s.ToString(),new UTF8Encoding(false));}
    static void Tick(StringBuilder s,double x,double y){Line(s,x-5,y+5,x+5,y-5,"#52667a",1.6);}
    static void DimX(StringBuilder s,double x,double xx,double y,string t){Line(s,x,y,xx,y,"#52667a",0.8);Tick(s,x,y);Tick(s,xx,y);T(s,(x+xx)/2-28,y-8,t,13);}
    static void DimY(StringBuilder s,double x,double y,double yy,string t){Line(s,x,y,x,yy,"#52667a",0.8);Tick(s,x,y);Tick(s,x,yy);T(s,x-8,(y+yy)/2,t,13);}
    static void Geometry(StringBuilder s,IEnumerable<TraceSegment> source,Func<double,double> X,Func<double,double> Y){
        foreach(var g in source)Line(s,X(g.A.X),Y(g.A.Y),X(g.B.X),Y(g.B.Y),"#213a50",2.3);
    }
    static void Page(StringBuilder s,Plan p,Sheet sheet,double x,double y,double scale,string name,string info){
        Rect(s,x,y,p.PaperWidth*scale,p.PaperHeight*scale,"#a2b2c3","white",1.3);
        var L=x+10*scale;var R=x+(p.PaperWidth-10)*scale;var B=y+(p.PaperHeight-10)*scale;var strip=y+(p.PaperHeight-45)*scale;
        Rect(s,L,y+10*scale,R-L,B-y-10*scale,"#52667a");Rect(s,L,strip,R-L,B-strip,"#52667a");
        Line(s,R-98*scale,strip,R-98*scale,B,"#52667a");T(s,L+10,strip+22,name,18);T(s,L+10,strip+47,info,13);T(s,R-96*scale,strip+20,sheet.Name,17);T(s,R-96*scale,strip+45,"1:"+sheet.Denominator+" | A"+p.Settings.Paper,15);
    }
    static void Patterns(StringBuilder s){s.Append("<defs><pattern id='wall' width='8' height='8' patternUnits='userSpaceOnUse'><rect width='8' height='8' fill='#d4b49e'/><path d='M0 8L8 0' stroke='#946248' stroke-width='1'/></pattern><pattern id='concrete' width='14' height='12' patternUnits='userSpaceOnUse'><rect width='14' height='12' fill='#d2dbe0'/><path d='M2 3l3 -1 1 4 -4 -1Z M9 9l3 -2 -1 4Z' stroke='#657987' fill='none' stroke-width='0.8'/></pattern><pattern id='plaster' width='6' height='6' patternUnits='userSpaceOnUse'><rect width='6' height='6' fill='#f3e9bc'/><path d='M0 0L6 6' stroke='#aa9859' stroke-width='0.8'/></pattern><pattern id='board' width='5' height='5' patternUnits='userSpaceOnUse'><rect width='5' height='5' fill='#d6e7f5'/><path d='M0 2L5 2' stroke='#6684a0' stroke-width='0.8'/></pattern></defs>");}
    static string MaterialFill(MaterialKind k){switch(k){case MaterialKind.WallCore:return "url(#wall)";case MaterialKind.Concrete:return "url(#concrete)";case MaterialKind.WallPlaster:case MaterialKind.CeilingPlaster:return "url(#plaster)";case MaterialKind.CeilingBoard:return "url(#board)";case MaterialKind.AirCavity:return "none";case MaterialKind.FloorScreed:return "#dfc9a3";default:return "#b8d1b8";}}
    static void ArchitectureSvg(SectionResult section,string dest){var model=section.Architecture;var p=section.PaperPlan;var sh=p.Sheets[0];var s=Start("04 · Mặt cắt cấu tạo đầy đủ A–A","FIXTURE GIẢ LẬP · thông số lớp mẫu đã xác nhận trong kiểm thử; không phải CAD host");Patterns(s);double px=95,py=90,scale=2.03;Page(s,p,sh,px,py,scale,"MẶT CẮT CẤU TẠO A–A","Các lớp và lỗ mở do người dùng cung cấp");Func<double,double>X=x=>px+sh.PaperX(x)*scale,Y=y=>py+(p.PaperHeight-sh.PaperY(y))*scale;foreach(var band in model.Bands){var r=band.Bounds;Rect(s,X(r.L),Y(r.T),r.Width/ sh.Denominator*scale,r.Height/sh.Denominator*scale,"#394b5a",MaterialFill(band.Kind),0.65);}foreach(var gap in model.OpeningGaps){T(s,X(gap.L)+3,Y(gap.T)+15,"Lỗ mở 2100",12,"#007fa7");}T(s,125,125,model.Legend[0],15);T(s,125,148,model.Legend[1],15);T(s,125,171,model.Legend[2],15);DimX(s,X(0),X(model.TraceLengthMm),Y(p.Bounds.B)+23,"36000 mm");DimY(s,X(p.Bounds.L)-18,Y(model.CeilingMm),Y(model.FloorMm),"3800");Finish(s,dest,"HDP-fixture-architecture.svg");
        var d=Start("05 · Chi tiết lớp tại vách 27000","PHÓNG TO FIXTURE · cấu tạo từ chính các MaterialBand, không đoán chiều dày");Patterns(d);double l=26500,rr=27500,b=-250,t=4300,fac=0.125;Func<double,double> DX=x=>145+(x-l)*fac,DY=y=>100+(t-y)*fac;foreach(var band in model.Bands){var r=band.Bounds;double ll=Math.Max(l,r.L),r1=Math.Min(rr,r.R),bb=Math.Max(b,r.B),tt=Math.Min(t,r.T);if(ll<r1&&bb<tt)Rect(d,DX(ll),DY(tt),(r1-ll)*fac,(tt-bb)*fac,"#394b5a",MaterialFill(band.Kind),1.0);}double mid=DX(27000);Line(d,mid,DY(-200),mid,DY(4200),"#607c97",0.8,"4 5");DimX(d,DX(26935),DX(27065),DY(1200),"130");DimY(d,110,DY(3800),DY(0),"3800");T(d,380,145,"TRẦN TREO / BÊ TÔNG TRẦN",20);T(d,380,175,"Bê tông 150 · khoang 250 · tấm 12.5 mm",15);T(d,380,330,"TƯỜNG / TÔ HAI MẶT",20);T(d,380,360,"Lõi 100 · tô trái 15 · tô phải 15 mm",15);T(d,380,565,"SÀN / HOÀN THIỆN",20);T(d,380,595,"Hoàn thiện 10 · láng 30 · bê tông 150 mm",15);T(d,380,655,"Giá trị mẫu có xác nhận; không phải kết cấu thiết kế.",14,"#52667a");Finish(d,dest,"HDP-fixture-architecture-detail.svg");}
    public static int Save(string dest)
    {
        var lines=new List<TraceSegment>();Action<double,double,double,double,string> add=(a,b,c,d,id)=>lines.Add(new TraceSegment(new P2(a,b),new P2(c,d),id));
        add(0,0,36000,0,"W1");add(36000,0,36000,16000,"W2");add(36000,16000,0,16000,"W3");add(0,16000,0,0,"W4");
        add(9000,0,9000,16000,"W5");add(18000,0,18000,3000,"W6a");add(18000,5000,18000,16000,"W6b");add(27000,0,27000,16000,"W7");add(0,8000,36000,8000,"W8");
        foreach(double x in new[]{9000.0,18000,27000})foreach(double y in new[]{8000.0,12000}){
            add(x-250,y-250,x+250,y-250,"COL");add(x+250,y-250,x+250,y+250,"COL");add(x+250,y+250,x-250,y+250,"COL");add(x-250,y+250,x-250,y-250,"COL");
        }
        var p=Planner.Build(new HNL.HDP.Rect(0,0,36000,16000),new Options{MillimetersPerUnit=1,Code="MF",Title="Mặt bằng fixture 36 × 16m",Denominator=50,OverlapMm=500},null);
        if(p.Columns!=2||p.Rows!=2)throw new Exception("Fixture expected 4 tiles");
        var overall=Start("01 · Mặt bằng tổng / chỉ mục","FIXTURE GIẢ LẬP · xuất từ Planner · không phải ảnh AutoCAD host");
        double ox=65,oy=485,f=0.025;Func<double,double> X=x=>ox+x*f,Y=y=>oy-y*f;
        foreach(var tile in p.Sheets.Where(q=>!q.Index)){Rect(overall,X(tile.Source.L),Y(tile.Source.T),tile.Source.Width*f,tile.Source.Height*f,"#008aaf",tile.Row%2==0?"#e6f4fc":"#eef5fa",1.4);T(overall,X(tile.Source.L)+10,Y(tile.Source.T)+25,tile.ID+"  |  "+tile.Name,16,"#076e95");}
        foreach(double x in new[]{0.0,9000,18000,27000,36000})Line(overall,X(x),Y(0),X(x),Y(16000),"#b1bfcd",0.6,"5 5");
        foreach(double y in new[]{0.0,8000,16000})Line(overall,X(0),Y(y),X(36000),Y(y),"#b1bfcd",0.6,"5 5");
        Geometry(overall,lines,X,Y);Line(overall,X(0),Y(4000),X(36000),Y(4000),"#d33f49",2.1,"9 6");T(overall,X(0)+6,Y(4000)-9,"A",18,"#d33f49");T(overall,X(36000)-15,Y(4000)-9,"A",18,"#d33f49");DimX(overall,X(0),X(36000),520,"36000 mm");DimY(overall,49,Y(16000),Y(0),"16000");
        T(overall,65,574,"4 khu · A3 ngang 1:50 · chồng lấn 500 mm",19);T(overall,65,602,"Lưới/tường/cột và khe cửa là dữ liệu fixture tổng hợp. Trục A–A cắt các nét thật của fixture.",15);
        Finish(overall,dest,"HDP-fixture-overall.svg");
        var zone=p.Sheets[1];var detail=Start("02 · Layout khu "+zone.ID,"FIXTURE GIẢ LẬP · phép chiếu viewport từ Sheet (chưa chạy trong AutoCAD)");
        double px=95,py=90,ps=2.03;Page(detail,p,zone,px,py,ps,"MẶT BẰNG CHI TIẾT","Viewport 1:"+zone.Denominator+" · nguồn không bị xóa/cắt");
        Func<double,double> DX=x=>px+zone.PaperX(x)*ps,DY=y=>py+(p.PaperHeight-zone.PaperY(y))*ps;
        var v=zone.PaperViewport;double vx=px+v.L*ps,vy=py+(p.PaperHeight-v.T)*ps;
        detail.Append("<defs><clipPath id='crop'><rect x='"+N(vx)+"' y='"+N(vy)+"' width='"+N(v.Width*ps)+"' height='"+N(v.Height*ps)+"'/></clipPath></defs><g clip-path='url(#crop)'>");
        Geometry(detail,lines,DX,DY);detail.Append("</g>");Rect(detail,vx,vy,v.Width*ps,v.Height*ps,"#008aaf","none",1.1);
        DimX(detail,vx,vx+v.Width*ps,vy+v.Height*ps+14,N(zone.Source.Width)+" mm");DimY(detail,vx-14,vy,vy+v.Height*ps,N(zone.Source.Height));
        Finish(detail,dest,"HDP-fixture-zone.svg");
        var sec=SectionPlanner.Build(new P2(0,4000),new P2(36000,4000),new P2(0,5000),lines,0,1,0,3800,100,3,"MC","Mặt cắt sơ đồ A–A","",true,null);
        if(sec.Marks.Count!=4||!sec.Marks.Any(m=>Math.Abs(m.Xmm-27000)<1e-6)||sec.Marks.Any(m=>Math.Abs(m.Xmm-18000)<1e-6))throw new Exception("Fixture door gap intersection mismatch");
        var sh=sec.PaperPlan.Sheets[0];var z=Start("03 · Mặt cắt sơ đồ A–A","FIXTURE GIẢ LẬP · giao tuyến từ SectionPlanner · cao độ nhập tay · không suy diễn cấu kiện");
        Page(z,sec.PaperPlan,sh,px,py,ps,"MẶT CẮT SƠ ĐỒ A–A","Line giao tuyến + mức sàn/trần đã xác nhận");
        Func<double,double> SX=x=>px+sh.PaperX(x)*ps,SY=y=>py+(sec.PaperPlan.PaperHeight-sh.PaperY(y))*ps;
        double top=SY(sec.CeilingMm),bottom=SY(sec.FloorMm);Line(z,SX(0),top,SX(sec.LengthMm),top,"#008aaf",2);Line(z,SX(0),bottom,SX(sec.LengthMm),bottom,"#008aaf",2);
        foreach(var mark in sec.Marks){Line(z,SX(mark.Xmm),top,SX(mark.Xmm),bottom,"#213a50",2,mark.Touch?"5 4":"");T(z,SX(mark.Xmm)-13,top-9,N(mark.Xmm),12);}
        T(z,SX(0),top-29,"TRẦN +3800 mm",15);T(z,SX(0),bottom+21,"SÀN ±0 mm",15);DimX(z,SX(0),SX(sec.LengthMm),bottom+44,"36000 mm");DimY(z,SX(0)-17,top,bottom,"3800");
        T(z,px+25,py+55,"4 giao tuyến; khe cửa tại 18000 mm không có nét cắt",15,"#52667a");
        Finish(z,dest,"HDP-fixture-section.svg");
        var options=new ArchOptions{Confirmed=true,AllowUncertain=true};options.Openings.Add(new ExplicitOpening(9000,0,2100));
        var architecture=ArchPlanner.Build(sec,options,null);ArchitectureSvg(architecture,dest);return 4;
    }
}