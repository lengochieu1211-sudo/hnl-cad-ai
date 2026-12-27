using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.Core.Drafting
{
    /// <summary>Orthogonal, clipped sheet layout. Real supports determine possible joint locations.
    /// A bounded candidate search and feasible rectangular offcut packing are deliberately not
    /// advertised as globally optimal or a substitute for the approved manufacturer's assembly.</summary>
    public static class SheetDraftPlanner
    {
        internal const double Tol = 0.1;
        private const int MaximumPieces = 2500;
        private const int MaximumAxis = 256;
        private sealed class WorkLimit : InvalidOperationException
        {
            public WorkLimit():base("Vùng chia tấm vượt ngân sách tính toán TEST; chia vùng hoặc chọn hướng cụ thể để xem trước an toàn."){}
        }
        // One shared budget across the alternatives/layers of a face. Counts
        // deterministic upper bounds on expensive scans, not elapsed time.
        private sealed class WorkBudget
        {
            private long remaining=150000000L;
            public void Spend(long units)
            {
                if(units<0||units>remaining)throw new WorkLimit();
                remaining-=units;
            }
        }
        internal sealed class Domain
        {
            public readonly Point2[] Outer;
            public readonly Point2[][] Holes;
            public readonly double[] X, Y;
            private readonly Box2[] holeBounds;
            private readonly double area;
            public readonly int VertexCount;
            public double Left => X[0]; public double Right => X[X.Length-1];
            public double Bottom => Y[0]; public double Top => Y[Y.Length-1];
            public Domain(Boundary2 outer, IEnumerable<Boundary2> holes)
            {
                Outer=Normalize(outer);
                Holes=(holes??Enumerable.Empty<Boundary2>()).Take(33).Select(Normalize).ToArray();
                if(Holes.Length>32) throw Invalid("Quá nhiều lỗ mở trong TEST.");
                holeBounds=Holes.Select(h=>Box2.FromPoints(h)).ToArray();
                VertexCount=Outer.Length+Holes.Sum(h=>h.Length);
                X=Unique(new[]{Outer}.Concat(Holes).SelectMany(a=>a).Select(p=>p.X));
                Y=Unique(new[]{Outer}.Concat(Holes).SelectMany(a=>a).Select(p=>p.Y));
                if(X.Length>MaximumAxis || Y.Length>MaximumAxis || Right-Left>100000 || Top-Bottom>100000)
                    throw Invalid("Vùng vượt giới hạn hình học TEST.");
                var all = new[]{Outer}.Concat(Holes).ToArray();
                for (var a=0;a<all.Length;a++)
                    for (var b=a+1;b<all.Length;b++)
                    {
                        for(var i=0;i<all[a].Length;i++) for(var j=0;j<all[b].Length;j++)
                            if(EdgesTouch(all[a][i],all[a][(i+1)%all[a].Length],all[b][j],all[b][(j+1)%all[b].Length]))
                                throw Invalid("Biên và lỗ mở giao/chạm nhau.");
                        if(a==0 && !In(Outer,all[b][0].X,all[b][0].Y))
                            throw Invalid("Lỗ mở nằm ngoài biên.");
                        if(a>0 && (In(all[a],all[b][0].X,all[b][0].Y) || In(all[b],all[a][0].X,all[a][0].Y)))
                            throw Invalid("Lỗ mở lồng nhau.");
                    }
                area=Math.Abs(SignedArea(Outer))-Holes.Sum(h=>Math.Abs(SignedArea(h)));
            }
            public bool Contains(double x,double y)
            {
                if(!In(Outer,x,y))return false;
                for(int i=0;i<Holes.Length;i++)
                {
                    var b=holeBounds[i];
                    if(x>=b.MinX&&x<=b.MaxX&&y>=b.MinY&&y<=b.MaxY&&In(Holes[i],x,y))return false;
                }
                return true;
            }
            public double Area()=>area;
        }
        private sealed class Piece
        {
            public readonly List<Point2[]> Loops = new List<Point2[]>();
            public double Area,Xspan,Yspan;
            public bool AlongXp;
            public double StockWidth => AlongXp?Xspan:Yspan;
            public double StockLength => AlongXp?Yspan:Xspan;
        }
        private readonly struct Seam
        {
            public Seam(bool vertical,double pos,double a,double b)
            { Vertical=vertical; Pos=pos; A=Math.Min(a,b); B=Math.Max(a,b); }
            public bool Vertical { get; }
            public double Pos { get; }
            public double A { get; }
            public double B { get; }
        }
        private sealed class Candidate
        {
            public List<Piece> Pieces = new List<Piece>();
            public List<Seam> Seams = new List<Seam>();
            public int Stocks;
            public double Remainder;
            public double Covered => Pieces.Sum(p=>p.Area);
        }
        private readonly struct Free
        {
            public Free(double w,double l){ W=w; L=l; }
            public double W{get;} public double L{get;}
        }

        public static DraftPlan BuildCeiling(Boundary2 localBoundary, IEnumerable<Boundary2> holes,
            IEnumerable<Segment2> xp, IEnumerable<Segment2> backing, DraftSettings settings)
        {
            settings.Validate();
            if(settings.Mode!=DraftMode.ConcealedSheets) throw Invalid("Sai chế độ vẽ tấm.");
            var result=new DraftPlan{Mode=DraftMode.ConcealedSheets};
            AppendLayers(result, localBoundary, holes, xp, backing, settings, settings.CeilingLayers,
                DraftKind.SheetCeiling, settings.SheetDirection);
            if(settings.DrawDimensions)
            {
                var b=localBoundary.GetBounds();
                result.Dimensions.Add(new DraftDim(b.Min,new Point2(b.Max.X,b.Min.Y), new Point2(b.Min.X,b.Min.Y-150)));
                result.Dimensions.Add(new DraftDim(b.Min,new Point2(b.Min.X,b.Max.Y), new Point2(b.Min.X-150,b.Min.Y)));
            }
            if(result.HasUnverifiedCrossSeams)
                result.Notes.Add("Cảnh báo: Mối nối ngang chưa xác minh thanh đỡ. Chỉ là bản chia tấm 2D, không xác nhận cấu tạo.");
            settings.ValidateOutputLayers(result);
            return result;
        }

        internal static void AppendLayers(DraftPlan output,Boundary2 boundary,IEnumerable<Boundary2> holes,
            IEnumerable<Segment2> xp,IEnumerable<Segment2> backing,DraftSettings s,double[] layerThickness,
            DraftKind kind,SheetDirection direction, IEnumerable<double> avoidX=null,List<SeamToken> alternateAgainst=null,IEnumerable<double> openingY=null)
        {
            if(layerThickness.Length==0)return;
            var d=new Domain(boundary,holes);
            var xs=ValidateSupports(xp,true).Where(v=>v.A.X>=d.Left-Tol&&v.A.X<=d.Right+Tol&&
                Math.Max(v.A.Y,v.B.Y)>=d.Bottom-Tol&&Math.Min(v.A.Y,v.B.Y)<=d.Top+Tol).ToList();
            var ys=ValidateSupports(backing,false).Where(v=>v.A.Y>=d.Bottom-Tol&&v.A.Y<=d.Top+Tol&&
                Math.Max(v.A.X,v.B.X)>=d.Left-Tol&&Math.Min(v.A.X,v.B.X)<=d.Right+Tol).ToList();
            if(xs.Count==0)throw Invalid("Không có tim xương đỡ phù hợp.");
            if(d.Area()<=Tol) throw Invalid("Biên không có diện tích.");
            if(s.Mode==DraftMode.ConcealedSheets) ValidateCoverage(d,xs,s.MaxXpGap);
            var prior=new List<Seam>();
            if(alternateAgainst!=null) prior.AddRange(alternateAgainst.Select(t=>new Seam(t.Vertical,t.Pos,t.A,t.B)));
            var allMaterial=new Dictionary<double,List<Piece>>();
            var budget=new WorkBudget();
            for(var layer=0;layer<layerThickness.Length;layer++)
            {
                var candidates=new List<(Candidate plan,SheetPick info)>();
                foreach(var mode in new[]{SheetDirection.Parallel,SheetDirection.Perpendicular,SheetDirection.Mixed})
                {
                    if(direction!=SheetDirection.Mixed && mode!=direction)continue;
                    var info=new SheetPick{Scope=(kind==DraftKind.SheetCeiling?"Trần":kind==DraftKind.SheetA?"Mặt A":"Mặt B")+" · Lớp "+(layer+1)+" ("+layerThickness[layer].ToString("0.###",System.Globalization.CultureInfo.InvariantCulture)+" mm)",Direction=mode==SheetDirection.Parallel?(kind==DraftKind.SheetCeiling?"Song song XP":"Tấm đứng"):mode==SheetDirection.Perpendicular?(kind==DraftKind.SheetCeiling?"Vuông góc XP":"Tấm ngang"):"Phối hợp"};
                    var best=Search(d,xs,ys,s,mode,prior,avoidX,openingY,budget);
                    if(best==null) { info.Error="Không tìm được phương án hợp lệ theo khung/mối nối."; output.Candidates.Add(info); continue; }
                    info.OriginalSheets=best.Stocks;info.Pieces=best.Pieces.Count;info.CoveredArea=best.Covered;info.ReusableArea=best.Remainder;
                    candidates.Add((best,info)); output.Candidates.Add(info);
                }
                var chosen=candidates.OrderBy(c=>c.plan.Stocks)
                    .ThenByDescending(c=>c.plan.Remainder).ThenBy(c=>c.plan.Pieces.Count).FirstOrDefault();
                if(chosen.plan==null)throw Invalid("Lớp "+ (layer+1) + ": Không có phương án chia tấm hợp lệ theo tim xương thực, so le, mảnh tối thiểu và mép đỡ. Không tự sửa khung.");
                chosen.info.Selected=true;
                if(kind==DraftKind.SheetCeiling)
                {
                    // Only actual interior transverse seams in the chosen plan are checked.
                    // Missing optional backing is a draft warning, never a claim of compliant construction.
                    var transverse=chosen.plan.Seams.Where(seam=>!seam.Vertical).ToList();
                    budget.Spend((long)transverse.Count*ys.Count);
                    output.HasUnverifiedCrossSeams |= transverse.Any(seam=>!Covered(seam,ys));
                }
                foreach(var piece in chosen.plan.Pieces) foreach(var loop in piece.Loops)
                    output.Paths.Add(new DraftPath(loop,true,kind,layer));
                output.SheetCount+=chosen.plan.Pieces.Count;
                output.CoveredArea+=chosen.plan.Covered;
                if(!allMaterial.TryGetValue(layerThickness[layer],out var group))
                    allMaterial[layerThickness[layer]]=group=new List<Piece>();
                group.AddRange(chosen.plan.Pieces);
                prior.AddRange(chosen.plan.Seams);
            }
            if(alternateAgainst!=null) foreach(var seam in prior) alternateAgainst.Add(new SeamToken(seam.Vertical,seam.Pos,seam.A,seam.B));
            // Only identical thicknesses within this requested face can share a stock.
            // No phantom reuse between incompatible materials or across unrelated drawings.
            foreach(var group in allMaterial.Values)
            {
                var stock=Pack(group,s,budget);
                output.OriginalSheets+=stock.stocks;
                output.PurchasedArea+=stock.stocks*s.SheetWidth*s.SheetLength;
                output.ReusableRemainder+=stock.remainder;
            }
            if(s.ReuseOffcuts&&layerThickness.GroupBy(v=>v).Any(g=>g.Count()>1))
                output.Notes.Add("Phương án từng lớp tính riêng; tổng tấm nguyên có tái dùng phế cùng mặt/cùng chiều dày, không cộng trực tiếp các số từng lớp.");
            output.Notes.Add("Số tấm là phương án cắt chữ nhật khả thi được thử; không cam kết tối ưu toàn cục. Các mảnh lõm dự toán theo hộp bao, không tự nhận phế hình lõm là tấm tái sử dụng.");
        }
        internal readonly struct SeamToken
        {
            public SeamToken(bool vertical,double pos,double a,double b){Vertical=vertical;Pos=pos;A=a;B=b;}
            public bool Vertical{get;}public double Pos{get;}public double A{get;}public double B{get;}
        }
        private static Candidate Search(Domain d,List<Segment2> xSupport,List<Segment2> ySupport,DraftSettings s,
            SheetDirection mode,List<Seam> prior,IEnumerable<double> avoidX,IEnumerable<double> openingY,WorkBudget budget)
        {
            var xpos=Unique(xSupport.Select(x=>x.A.X).Where(x=>x>d.Left+Tol&&x<d.Right-Tol)
                .Where(x=>avoidX==null||!avoidX.Any(a=>Math.Abs(a-x)<s.MinimumStagger+Tol))
                .Where(x=>!prior.Any(a=>a.Vertical&&Math.Abs(a.Pos-x)<Math.Max(Tol,s.MinimumStagger)+Tol)));
            var ypos=Unique(ySupport.Select(x=>x.A.Y).Where(y=>y>d.Bottom+Tol&&y<d.Top-Tol));
            if(xpos.Length>MaximumAxis || ypos.Length>MaximumAxis)return null;
            Candidate best=null;
            for(var rev=0;rev<2;rev++)
            for(var phase=0;phase<6;phase++)
            for(var first=0;first<3;first++)
            {
                if(s.PreferredStart==1&&rev==1||s.PreferredStart==2&&rev==0)continue;
                try
                {
                    var c=new Candidate();
                    var strips=BuildBands(d.Left,d.Right,xpos,mode,s,rev==1,first);
                    if(strips.Count==0)continue;
                    for(var j=0;j<strips.Count;j++)
                    {
                        var strip=strips[j];
                        var maxY=strip.along?s.SheetLength:s.SheetWidth;
                        var factor=(phase+j)%6;
                        var avoidY=prior.Where(v=>!v.Vertical&&Math.Min(v.B,strip.b)-Math.Max(v.A,strip.a)>Tol)
                            .Select(v=>v.Pos).Concat(c.Seams.Where(v=>!v.Vertical&&Math.Abs(v.B-strip.a)<=Tol).Select(v=>v.Pos))
                            .Concat(openingY??Enumerable.Empty<double>()).ToArray();
                        var rows=BuildRows(d.Bottom,d.Top,ypos,maxY,s,factor,avoidY);
                        if(rows==null)throw Invalid("Không đủ đỡ mối nối ngang.");
                        foreach(var row in rows)
                        {
                            var p=Clip(d,strip.a,strip.b,row.a,row.b,strip.along,c.Seams,s,xSupport,ySupport,budget);
                            c.Pieces.AddRange(p);
                            if(c.Pieces.Count>MaximumPieces)throw Invalid("Quá nhiều mảnh.");
                        }
                    }
                    if(mode==SheetDirection.Mixed && (!c.Pieces.Any(p=>p.AlongXp)||!c.Pieces.Any(p=>!p.AlongXp)))continue;
                    if(Math.Abs(c.Covered-d.Area())>Math.Max(1,d.Area()*1e-8))continue;
                    // Adjacent strip joints must not form four corners or nearly-aligned cross seams.
                    var seamList=UniqueSeams(c.Seams,d,budget);
                    c.Seams=seamList;
                    budget.Spend((long)seamList.Count*prior.Count);
                    if(InsufficientStagger(seamList,prior,s.MinimumStagger))continue;
                    var horizontalCount=seamList.Count(v=>!v.Vertical);
                    budget.Spend((long)horizontalCount*horizontalCount);
                    if(FourCorners(seamList,s.MinimumStagger,budget))continue;
                    var packed=Pack(c.Pieces,s,budget);
                    c.Stocks=packed.stocks;c.Remainder=packed.remainder;
                    if(best==null||c.Stocks<best.Stocks||
                        c.Stocks==best.Stocks&&(c.Remainder>best.Remainder+Tol||
                        Math.Abs(c.Remainder-best.Remainder)<=Tol&&c.Pieces.Count<best.Pieces.Count))best=c;
                }
                catch(WorkLimit){throw;}
                catch(InvalidOperationException) { }
            }
            return best;
        }
        private static List<(double a,double b,bool along)> BuildBands(double min,double max,double[] supports,
            SheetDirection mode,DraftSettings s,bool reverse,int first)
        {
            // Search both boundaries and bounded alternative first cuts to avoid slivers.
            var points=reverse?supports.Select(v=>min+max-v).OrderBy(v=>v).ToArray():supports;
            var result=new List<(double,double,bool)>();var cur=min;var j=0;
            while(cur<max-Tol)
            {
                var along=mode==SheetDirection.Parallel||mode==SheetDirection.Mixed&&(j+first)%2==0;
                var span=along?s.SheetWidth:s.SheetLength;
                double next;
                if(max-cur<=span+Tol)next=max;
                else
                {
                    var choices=points.Where(x=>x>cur+s.MinimumPiece-Tol&&x<=cur+span+Tol&&max-x>=s.MinimumPiece-Tol)
                        .OrderByDescending(x=>x).ToArray();
                    if(choices.Length==0)throw Invalid("Không có tim xương khớp mép tấm.");
                    next=choices[Math.Min(j==0?first:0,choices.Length-1)];
                }
                if(next-cur<s.MinimumPiece-Tol)throw Invalid("Mảnh tấm quá nhỏ.");
                result.Add(reverse?(min+max-next,min+max-cur,along):(cur,next,along));cur=next;j++;
                if(j>MaximumAxis)throw Invalid("Quá nhiều dải tấm.");
            }
            return result.OrderBy(x=>x.Item1).Select(x=>(a:x.Item1,b:x.Item2,along:x.Item3)).ToList();
        }
        private static List<(double a,double b)> BuildRows(double min,double max,double[] supports,double limit,DraftSettings s,int phase,double[] avoid)
        {
            var list=new List<(double,double)>();var cur=min;var j=0;
            while(cur<max-Tol)
            {
                var reach=limit;
                if(j==0&&max-min>limit+Tol&&phase!=0)
                    reach=limit*new[]{1.0,.5,2.0/3,1.0/3,.75,.25}[phase];
                double next;
                if(max-cur<=reach+Tol)next=max;
                else if(s.AllowCrossSeamsWithoutContinuousBacking)
                {
                    next=Math.Min(cur+reach,max-s.MinimumPiece);
                    // Move the seam down to the nearest feasible offset from prior layers and
                    // adjacent strip joints. Never change the structural support.
                    for(var guard=0;guard<=avoid.Length;guard++)
                    {
                        var clashes=avoid.Where(y=>Math.Abs(y-next)<Math.Max(Tol,s.MinimumStagger)+Tol).ToArray();
                        if(clashes.Length==0)break;
                        next=clashes.Min()-Math.Max(Tol,s.MinimumStagger)-2*Tol;
                    }
                    if(avoid.Any(y=>Math.Abs(y-next)<Math.Max(Tol,s.MinimumStagger)+Tol))return null;
                }
                else
                {
                    var viable=supports.Where(v=>v>cur+s.MinimumPiece-Tol&&v<=cur+reach+Tol&&max-v>=s.MinimumPiece-Tol&&
                        !avoid.Any(y=>Math.Abs(y-v)<Math.Max(Tol,s.MinimumStagger)+Tol)).ToArray();
                    if(viable.Length==0)return null;
                    next=viable.Max();
                }
                if(next-cur<s.MinimumPiece-Tol)return null;
                if(max-next>0&&max-next<s.MinimumPiece-Tol)
                {
                    if(!s.AllowCrossSeamsWithoutContinuousBacking)return null;
                    next=max-s.MinimumPiece;
                    if(next-cur<s.MinimumPiece-Tol)return null;
                }
                list.Add((cur,next));cur=next;j++;
                if(j>MaximumAxis)return null;
            }
            return list;
        }
        private static List<Piece> Clip(Domain d,double x0,double x1,double y0,double y1,bool along,
            List<Seam> seams,DraftSettings s,List<Segment2> xs,List<Segment2> ys,WorkBudget budget)
        {
            var x=Unique(d.X.Where(v=>v>x0+Tol&&v<x1-Tol).Concat(new[]{x0,x1}));
            var y=Unique(d.Y.Where(v=>v>y0+Tol&&v<y1-Tol).Concat(new[]{y0,y1}));
            budget.Spend((long)(x.Length-1)*(y.Length-1)*(d.VertexCount+1));
            var remaining=new HashSet<(int,int)>();
            for(var i=0;i<x.Length-1;i++)for(var j=0;j<y.Length-1;j++)
                if(d.Contains((x[i]+x[i+1])/2,(y[j]+y[j+1])/2))remaining.Add((i,j));
            var result=new List<Piece>();
            while(remaining.Count>0)
            {
                var comp=new HashSet<(int,int)>();var queue=new Queue<(int,int)>();
                var root=remaining.First();remaining.Remove(root);queue.Enqueue(root);
                while(queue.Count>0)
                {
                    var cell=queue.Dequeue();comp.Add(cell);
                    foreach(var n in new[]{(cell.Item1-1,cell.Item2),(cell.Item1+1,cell.Item2),(cell.Item1,cell.Item2-1),(cell.Item1,cell.Item2+1)})
                        if(remaining.Remove(n))queue.Enqueue(n);
                }
                var piece=new Piece{AlongXp=along};
                var edges=new Dictionary<(int,int),(int,int)>();
                void Edge((int,int) a,(int,int) b)
                {
                    if(edges.ContainsKey(a))throw Invalid("Mảnh tấm có giao điểm không an toàn.");
                    edges[a]=b;
                    var ax=x[a.Item1];var ay=y[a.Item2];var bx=x[b.Item1];var by=y[b.Item2];
                    var vertical=a.Item1==b.Item1;var mx=(ax+bx)/2;var my=(ay+by)/2;
                    var step=Tol/4;
                    budget.Spend(2L*d.VertexCount);
                    // Shared interior edges (not external perimeter/lỗ rỗng) need approved support.
                    var interior=vertical?d.Contains(mx-step,my)&&d.Contains(mx+step,my):
                        d.Contains(mx,my-step)&&d.Contains(mx,my+step);
                    if(!interior)return;
                    var seam=new Seam(vertical,vertical?ax:ay,vertical?ay:ax,vertical?by:bx);
                    if(vertical||!s.AllowCrossSeamsWithoutContinuousBacking)
                    {
                        var candidateSupports=vertical?xs:ys;
                        budget.Spend(candidateSupports.Count);
                        if(!Covered(seam,candidateSupports))throw Invalid("Mối nối không có xương đỡ.");
                    }
                    seams.Add(seam);
                }
                foreach(var c in comp.OrderBy(v=>v.Item1).ThenBy(v=>v.Item2))
                {
                    int i=c.Item1,j=c.Item2;
                    piece.Area+=(x[i+1]-x[i])*(y[j+1]-y[j]);
                    if(!comp.Contains((i,j-1)))Edge((i,j),(i+1,j));
                    if(!comp.Contains((i+1,j)))Edge((i+1,j),(i+1,j+1));
                    if(!comp.Contains((i,j+1)))Edge((i+1,j+1),(i,j+1));
                    if(!comp.Contains((i-1,j)))Edge((i,j+1),(i,j));
                }
                while(edges.Count>0)
                {
                    var first=edges.Keys.First();var now=first;var loop=new List<Point2>();
                    do
                    {
                        loop.Add(new Point2(x[now.Item1],y[now.Item2]));
                        if(!edges.TryGetValue(now,out var next))throw Invalid("Đường bao mảnh không kín.");
                        edges.Remove(now);now=next;
                    }while(now!=first);
                    if(loop.Count<4)throw Invalid("Mảnh không hợp lệ.");
                    piece.Loops.Add(loop.ToArray());
                }
                piece.Xspan=x[comp.Max(i=>i.Item1)+1]-x[comp.Min(i=>i.Item1)];
                piece.Yspan=y[comp.Max(i=>i.Item2)+1]-y[comp.Min(i=>i.Item2)];
                if(Math.Min(piece.Xspan,piece.Yspan)<s.MinimumPiece-Tol||piece.Area<s.MinimumPiece*s.MinimumPiece-Tol)
                    throw Invalid("Mảnh cắt quá nhỏ.");
                result.Add(piece);
            }
            return result;
        }
        private static bool Covered(Seam seam,List<Segment2> segs)
        {
            var spans=segs.Where(s=>Math.Abs((seam.Vertical?s.A.X:s.A.Y)-seam.Pos)<=Tol)
                .Select(s=> (a:Math.Min(seam.Vertical?s.A.Y:s.A.X,seam.Vertical?s.B.Y:s.B.X),
                    b:Math.Max(seam.Vertical?s.A.Y:s.A.X,seam.Vertical?s.B.Y:s.B.X)))
                .Where(x=>x.b>=seam.A-Tol&&x.a<=seam.B+Tol).OrderBy(x=>x.a);
            var end=seam.A;
            foreach(var span in spans)
            { if(span.a>end+Tol)return false;end=Math.Max(end,span.b);if(end>=seam.B-Tol)return true; }
            return end>=seam.B-Tol;
        }
        private static bool InsufficientStagger(List<Seam> a,List<Seam> b,double min)
            => a.Any(x=>b.Any(y=>x.Vertical==y.Vertical&&Math.Abs(x.Pos-y.Pos)<Math.Max(Tol,min)-Tol/2 &&
                Math.Min(x.B,y.B)-Math.Max(x.A,y.A)>Tol));
        private static bool FourCorners(List<Seam> seams,double min,WorkBudget budget)
        {
            var horizontal=seams.Where(s=>!s.Vertical).ToList();var vertical=seams.Where(s=>s.Vertical).ToList();
            foreach(var h in horizontal)foreach(var k in horizontal)
            {
                if(Math.Abs(h.B-k.A)>Tol||Math.Abs(h.Pos-k.Pos)>=Math.Max(Tol,min)-Tol/2)continue;
                budget.Spend(vertical.Count);
                if(vertical.Any(v=>Math.Abs(v.Pos-h.B)<=Tol&&h.Pos>=v.A-Tol&&h.Pos<=v.B+Tol&&
                    k.Pos>=v.A-Tol&&k.Pos<=v.B+Tol))return true;
            }
            return false;
        }
        private static List<Seam> UniqueSeams(List<Seam> source,Domain d,WorkBudget budget)
        {
            // The previous IEqualityComparer hashed only orientation, forcing
            // every same-direction seam into one list. Preserve insertion-order
            // tolerance semantics using neighboring relative-coordinate cells.
            const double eps=1e-7;
            long Bin(double value,double origin)=>(long)Math.Floor((value-origin)/eps);
            var index=new Dictionary<(bool,long,long,long),List<Seam>>();
            var result=new List<Seam>();
            budget.Spend((long)source.Count*125);
            foreach(var seam in source)
            {
                double posOrigin=seam.Vertical?d.Left:d.Bottom,spanOrigin=seam.Vertical?d.Bottom:d.Left;
                long p=Bin(seam.Pos,posOrigin),a=Bin(seam.A,spanOrigin),b=Bin(seam.B,spanOrigin);
                bool duplicate=false;
                for(long i=p-2;i<=p+2&&!duplicate;i++)
                for(long j=a-2;j<=a+2&&!duplicate;j++)
                for(long k=b-2;k<=b+2&&!duplicate;k++)
                    if(index.TryGetValue((seam.Vertical,i,j,k),out var near))
                        duplicate=near.Any(v=>Math.Abs(v.Pos-seam.Pos)<eps&&Math.Abs(v.A-seam.A)<eps&&Math.Abs(v.B-seam.B)<eps);
                if(duplicate)continue;
                var key=(seam.Vertical,p,a,b);
                if(!index.TryGetValue(key,out var group))index[key]=group=new List<Seam>();
                group.Add(seam);result.Add(seam);
            }
            return result;
        }
        private static (int stocks,double remainder) Pack(IEnumerable<Piece> pieces,DraftSettings s,WorkBudget budget)
        {
            var free=new List<Free>();int stocks=0;double measuredArea=0;
            foreach(var p in pieces.OrderByDescending(x=>x.StockWidth*x.StockLength).ThenByDescending(x=>x.StockLength))
            {
                var w=p.StockWidth;var len=p.StockLength;
                if(new[]{w,len,p.Area}.Any(v=>double.IsNaN(v)||double.IsInfinity(v)||v<=0)||
                    p.Area>w*len+Math.Max(.001,w*len*1e-9))
                    throw Invalid("Diện tích mảnh tấm không bảo toàn.");
                if(w>s.SheetWidth+1e-6||len>s.SheetLength+1e-6)throw Invalid("Mảnh vượt tấm nguyên.");
                measuredArea+=p.Area;
                var index=-1;double best=double.MaxValue;
                if(s.ReuseOffcuts)budget.Spend(free.Count);
                for(var i=0;s.ReuseOffcuts&&i<free.Count;i++)
                    if(free[i].W+1e-6>=w&&free[i].L+1e-6>=len&&free[i].W*free[i].L-w*len<best)
                    {index=i;best=free[i].W*free[i].L-w*len;}
                Free slot;
                if(index<0){stocks++;slot=new Free(s.SheetWidth,s.SheetLength);}
                else{slot=free[index];free.RemoveAt(index);}
                var remW=Math.Max(0,slot.W-w-s.Kerf);var remL=Math.Max(0,slot.L-len-s.Kerf);
                // Guillotine split into non-overlapping rectangles; no imaginary polygon offcut.
                if(remW>=s.MinimumPiece-Tol &&slot.L>=s.MinimumPiece-Tol)free.Add(new Free(remW,slot.L));
                if(w>=s.MinimumPiece-Tol &&remL>=s.MinimumPiece-Tol)free.Add(new Free(w,remL));
            }
            var remainder=free.Sum(f=>f.W*f.L);
            double purchased=stocks*s.SheetWidth*s.SheetLength;
            if(double.IsNaN(remainder)||double.IsInfinity(remainder)||double.IsNaN(measuredArea)||double.IsInfinity(measuredArea)||
                measuredArea+remainder>purchased+Math.Max(1.0,purchased*1e-9))
                throw Invalid("Sổ cắt tấm không bảo toàn diện tích; chưa tạo.");
            return (stocks,remainder);
        }
        private static void ValidateCoverage(Domain d,List<Segment2> supports,double maxGap)
        {
            // Only actual axes intersecting the requested bounding region can
            // contribute. Filter before building the row sweep and cap the same
            // candidate axis limit BEFORE expensive containment checks.
            var relevant=supports.Where(v=>v.A.X>=d.Left-Tol&&v.A.X<=d.Right+Tol&&
                Math.Max(v.A.Y,v.B.Y)>=d.Bottom-Tol&&Math.Min(v.A.Y,v.B.Y)<=d.Top+Tol)
                .OrderBy(v=>v.A.X).ToArray();
            var interior=Unique(relevant.Select(v=>v.A.X).Where(x=>x>d.Left+Tol&&x<d.Right-Tol));
            if(interior.Length>MaximumAxis)
                throw Invalid("Quá nhiều tim XP khác nhau trong vùng TEST; chia vùng trước khi vẽ tấm.");
            var ys=Unique(d.Y.Concat(relevant.SelectMany(v=>new[]{v.A.Y,v.B.Y})
                .Where(y=>y>d.Bottom+Tol&&y<d.Top-Tol)));
            if(ys.Length>MaximumAxis*2)throw Invalid("Quá nhiều đoạn XP rời; chia vùng để kiểm tra.");
            long vertices=d.VertexCount;
            if((long)(ys.Length-1)*(d.X.Length+interior.Length)*vertices>80000000L)
                throw Invalid("Vùng/lỗ mở quá phức tạp để kiểm tra XP an toàn; chia vùng trước khi vẽ tấm.");
            for(var j=0;j<ys.Length-1;j++)
            {
                var y=(ys[j]+ys[j+1])/2;
                // Relevant is pre-sorted by X, so prepare an exact active row
                // once. Membership checks no longer scan every source segment.
                var row=new List<double>();
                foreach(var v in relevant)
                    if(Math.Min(v.A.Y,v.B.Y)<=y+Tol&&Math.Max(v.A.Y,v.B.Y)>=y-Tol)
                        row.Add(v.A.X);
                var active=row.ToArray();
                var all=Unique(d.X.Concat(active.Where(x=>x>d.Left+Tol&&x<d.Right-Tol)));
                bool Supported(double x)
                {
                    int index=Array.BinarySearch(active,x);
                    if(index>=0)return true;
                    index=~index;
                    return index<active.Length&&Math.Abs(active[index]-x)<=Tol||
                           index>0&&Math.Abs(active[index-1]-x)<=Tol;
                }
                double? start=null;
                for(var i=0;i<all.Length-1;i++)
                {
                    var inside=d.Contains((all[i]+all[i+1])/2,y);
                    if(!inside){if(start.HasValue&&all[i]-start.Value>maxGap+Tol)throw Invalid("Khoảng XP thực vượt tối đa.");start=null;continue;}
                    if(!start.HasValue)start=all[i];
                    if(Supported(all[i+1])||i==all.Length-2)
                    {if(all[i+1]-start.Value>maxGap+Tol)throw Invalid("Khoảng XP thực vượt tối đa.");start=all[i+1];}
                }
            }
        }
        private static List<Segment2> ValidateSupports(IEnumerable<Segment2> supports,bool vertical)
        {
            var arr=(supports??Enumerable.Empty<Segment2>()).Take(10001).ToList();
            if(arr.Count>10000)throw Invalid("Quá nhiều xương nguồn.");
            foreach(var s in arr) if(new[]{s.A.X,s.A.Y,s.B.X,s.B.Y,s.Length}.Any(v=>double.IsNaN(v)||double.IsInfinity(v)) || s.Length<=Tol || (vertical?Math.Abs(s.A.X-s.B.X):Math.Abs(s.A.Y-s.B.Y))>Tol)
                throw Invalid("Xương nguồn không cùng phương hoặc không phải đoạn thẳng hợp lệ.");
            return arr;
        }
        private static Point2[] Normalize(Boundary2 b)
        {
            if(b==null)throw Invalid("Thiếu biên kín.");
            var a=b.Vertices.ToList();
            if(a.Count>4&&a.First().DistanceTo(a.Last())<=Tol)a.RemoveAt(a.Count-1);
            if(a.Count<4||a.Count>MaximumAxis)throw Invalid("Chỉ hỗ trợ biên trực giao kín trong TEST.");
            for(var i=0;i<a.Count;i++)
            {
                var p=a[i];var q=a[(i+1)%a.Count];
                if(p.DistanceTo(q)<=Tol||(Math.Abs(p.X-q.X)>Tol&&Math.Abs(p.Y-q.Y)>Tol))
                    throw Invalid("Biên phải trực giao theo hệ XP; biên xiên/đường cong chưa hỗ trợ.");
            }
            // Snap only floating-point noise, not project geometry.
            var x=Unique(a.Select(p=>p.X));var y=Unique(a.Select(p=>p.Y));
            a=a.Select(p=>new Point2(x.OrderBy(v=>Math.Abs(v-p.X)).First(),y.OrderBy(v=>Math.Abs(v-p.Y)).First())).ToList();
            // Tolerance snapping can collapse a tiny diagonal or merge two nearby
            // vertex coordinates. Recheck the resulting ring, not only its raw edges.
            for(var i=0;i<a.Count;i++)
            {
                var prev=a[(i+a.Count-1)%a.Count];var p=a[i];var q=a[(i+1)%a.Count];
                var incoming=p-prev;var outgoing=q-p;
                if(p.DistanceTo(q)<=Tol || outgoing.X!=0&&outgoing.Y!=0)
                    throw Invalid("Biên sau chuẩn hóa có cạnh quá nhỏ/chéo. Kiểm tra lại Polyline.");
                if(Math.Abs(incoming.X*outgoing.Y-incoming.Y*outgoing.X)<=1e-9&&
                    incoming.X*outgoing.X+incoming.Y*outgoing.Y<0)
                    throw Invalid("Polyline có cạnh quay ngược/chồng lấn.");
            }
            for(var i=0;i<a.Count;i++)for(var j=i+2;j<a.Count;j++)
            { if(i==0&&j==a.Count-1)continue;if(EdgesTouch(a[i],a[(i+1)%a.Count],a[j],a[(j+1)%a.Count]))throw Invalid("Polyline tự giao/chạm."); }
            if(Math.Abs(SignedArea(a))<=Tol)throw Invalid("Biên bằng 0.");
            return a.ToArray();
        }
        private static bool EdgesTouch(Point2 a,Point2 b,Point2 c,Point2 d)
            => Math.Max(Math.Min(a.X,b.X),Math.Min(c.X,d.X))<=Math.Min(Math.Max(a.X,b.X),Math.Max(c.X,d.X))+Tol/100 &&
               Math.Max(Math.Min(a.Y,b.Y),Math.Min(c.Y,d.Y))<=Math.Min(Math.Max(a.Y,b.Y),Math.Max(c.Y,d.Y))+Tol/100;
        private static bool In(Point2[] poly,double x,double y)
        { bool inside=false;for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
             if((poly[i].Y>y)!=(poly[j].Y>y)&&x<(poly[j].X-poly[i].X)*(y-poly[i].Y)/(poly[j].Y-poly[i].Y)+poly[i].X)inside=!inside;
          return inside; }
        private static double SignedArea(IReadOnlyList<Point2> p)
        {
            // Local origin prevents catastrophic cancellation when CAD uses a far
            // survey coordinate; no rounding or change to actual ring area.
            var origin=p[0];double sum=0;
            for(int i=0;i<p.Count;i++){var x=p[i]-origin;var q=p[(i+1)%p.Count]-origin;sum+=x.X*q.Y-q.X*x.Y;}
            return sum/2;
        }
        private static double[] Unique(IEnumerable<double> items)
        {
            var result=new List<double>();
            foreach(var v in items.OrderBy(x=>x))
            {
                if(double.IsNaN(v)||double.IsInfinity(v))throw Invalid("Tọa độ không hữu hạn.");
                if(result.Count==0||Math.Abs(result[result.Count-1]-v)>Tol)result.Add(v);
            }
            return result.ToArray();
        }
        private static InvalidOperationException Invalid(string reason)=>new InvalidOperationException(reason);
    }
}
