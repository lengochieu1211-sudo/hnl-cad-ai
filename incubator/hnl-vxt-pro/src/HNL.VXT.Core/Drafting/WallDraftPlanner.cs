using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.Core.Drafting
{
    /// <summary>Drafting-only model. It does not assert load-bearing, fire, acoustics or assembly certification.</summary>
    public readonly struct PlanOpening
    {
        public PlanOpening(int segment,double start,double end){Segment=segment;Start=Math.Min(start,end);End=Math.Max(start,end);}
        public int Segment{get;} public double Start{get;} public double End{get;}
    }
    public static class WallDraftPlanner
    {
        private const double T=0.1;
        private const int MaximumStuds=2000;
        public static DraftPlan BuildPlan(IReadOnlyList<Point2> centerline,DraftSettings settings, IReadOnlyList<PlanOpening> sourceOpenings=null,IReadOnlyList<(double left,double right)> gridReferences=null)
        {
            settings.Validate();
            if(settings.Mode!=DraftMode.WallPlan)throw Invalid("Sai chế độ mặt bằng.");
            if(settings.AutoStudDirection&&settings.DrawStuds)return ChooseDirection(settings,s=>BuildPlan(centerline,s,sourceOpenings,gridReferences));
            if(centerline==null||centerline.Count<2||centerline.Count>64)throw Invalid("Tuyến cần 2–64 điểm.");
            if(centerline.First().DistanceTo(centerline.Last())<T)throw Invalid("Tuyến kín/nhánh T/X chưa hỗ trợ trong TEST.");
            var paths=new List<(Point2 a,Point2 u,Point2 n,double len)>();
            for(int i=0;i<centerline.Count-1;i++)
            {
                var a=centerline[i];var d=centerline[i+1]-a;var len=a.DistanceTo(centerline[i+1]);
                if(double.IsInfinity(len)||double.IsNaN(len)||len<settings.StudFlange+T)
                    throw Invalid("Tuyến không hữu hạn hoặc đoạn quá ngắn.");
                var u=d*(1/len);var n=new Point2(-u.Y,u.X);
                if(paths.Count>0 && Math.Abs(Dot(paths.Last().u,u))>1e-6)
                    throw Invalid("TEST chỉ hỗ trợ tuyến thẳng hoặc gấp khúc vuông góc; bỏ đỉnh thừa cùng phương.");
                paths.Add((a,u,n,len));
            }
            if(settings.FrameRows==2)return BuildDoublePlan(centerline,settings,sourceOpenings,paths);
            double half=Math.Max(settings.StudWidth,settings.TrackWidth)/2;
            var outer=half+Math.Max(settings.FaceA.Sum(),settings.FaceB.Sum());
            for(var i=0;i<paths.Count;i++)for(var j=i+2;j<paths.Count;j++)
                if(SegmentDistance(paths[i].a,centerline[i+1],paths[j].a,centerline[j+1])<=outer*2+T)
                    throw Invalid("Các đoạn không kề giao nhau/quá gần; chưa hỗ trợ nút giao phức tạp.");
            if(sourceOpenings!=null&&sourceOpenings.Count>32)throw Invalid("Quá nhiều lỗ mở trong TEST (tối đa 32).");
            var finishedOpenings=(sourceOpenings??Array.Empty<PlanOpening>()).OrderBy(o=>o.Segment).ThenBy(o=>o.Start).ToList();
            if(finishedOpenings.Any(o=>o.End-o.Start<=T))throw Invalid("Lỗ mở phải có chiều rộng dương.");
            var openings=finishedOpenings.Select(o=>new PlanOpening(o.Segment,o.Start-settings.OpeningSetback,o.End+settings.OpeningSetback)).ToList();
            var jambWidth=settings.StudFlange*(settings.DoubleJamb?2:1);
            for(var i=0;i<openings.Count;i++)
            {
                var o=openings[i];
                if(o.Segment<0||o.Segment>=paths.Count||double.IsNaN(o.Start)||double.IsNaN(o.End)||
                   o.Start<jambWidth+(o.Segment>0?outer+T:T)||o.End>paths[o.Segment].len-jambWidth-(o.Segment<paths.Count-1?outer+T:T)||
                   o.End-o.Start<=T||(i>0&&o.Segment==openings[i-1].Segment&&o.Start-openings[i-1].End<2*jambWidth+T))
                    throw Invalid("Lỗ mở mặt bằng ngoài tuyến, quá gần nút góc hoặc chồng lấn.");
            }
            var plan=new DraftPlan{Mode=DraftMode.WallPlan,OpeningCount=openings.Count,ResolvedStudReverse=settings.Reverse};
            var offsets=new List<(double off,DraftKind kind,int layer)>();
            if(settings.DrawTracks)offsets.AddRange(new[]{(-settings.TrackWidth/2,DraftKind.Track,0),(settings.TrackWidth/2,DraftKind.Track,0)});
            if(settings.DrawSheets)
            {
                // Every board layer has its own contiguous plan edge; no overlapping wall outline.
                var a=half;for(int i=0;i<settings.FaceA.Length;i++){a+=settings.FaceA[i];offsets.Add((a,DraftKind.SheetA,i));}
                var b=-half;for(int i=0;i<settings.FaceB.Length;i++){b-=settings.FaceB[i];offsets.Add((b,DraftKind.SheetB,i));}
            }
            foreach(var item in offsets)
            {
                var pts=new List<Point2>{centerline[0]+paths[0].n*item.off};
                for(int i=1;i<centerline.Count-1;i++)
                    pts.Add(centerline[i]+(paths[i-1].n+paths[i].n)*item.off);
                pts.Add(centerline.Last()+paths.Last().n*item.off);
                // A short return may reverse an offset segment and create intersecting geometry.
                for(var i=0;i<paths.Count;i++)if(Dot(pts[i+1]-pts[i],paths[i].u)<=T)
                    throw Invalid("Nhánh quá ngắn để nối mép chính xác.");
                // Slice continuous offset contour only at explicitly picked openings.
                var chain=new List<Point2>{pts[0]};
                for(var seg=0;seg<paths.Count;seg++)
                {
                    var p=paths[seg];
                    foreach(var o in (item.kind==DraftKind.Track?openings:finishedOpenings).Where(x=>x.Segment==seg))
                    {
                        chain.Add(p.a+p.u*o.Start+p.n*item.off);
                        if(chain.Count>=2)plan.Paths.Add(new DraftPath(chain,false,item.kind,item.layer));
                        chain=new List<Point2>{p.a+p.u*o.End+p.n*item.off};
                    }
                    chain.Add(pts[seg+1]);
                }
                if(chain.Count>=2)plan.Paths.Add(new DraftPath(chain,false,item.kind,item.layer));
                if(item.kind==DraftKind.Track)plan.TrackCount++;
            }
            if(settings.DrawStuds)
            {
                for(var i=0;i<paths.Count;i++)
                {
                    var p=paths[i];
                    // Keep profile footprints outside the shared L-corner zone. That join is visible
                    // as a continuous mitered envelope; no invented manufacturer-specific corner stud.
                    var start=settings.StudFlange/2+(i>0?outer:0);
                    var end=p.len-settings.StudFlange/2-(i<paths.Count-1?outer:0);
                    if(end<start+T)throw Invalid("Đoạn quá ngắn cho xương và nút góc.");
                    var segOpen=openings.Where(o=>o.Segment==i).ToList();
                    void AddProfile(double x,bool jamb)
                    {
                        var center=p.a+p.u*x;
                        var flip=settings.FlipProfile;
                        if(jamb)
                            foreach(var o in segOpen)
                            {
                                var f=settings.StudFlange;
                                // A C web is the -local X face. Keep the jamb web
                                // toward the rough opening so return boards have a
                                // steel fastening face; mirror the optional sister C.
                                if(Math.Abs(x-(o.Start-.5*f))<T){flip=true;break;}
                                if(Math.Abs(x-(o.End+.5*f))<T){flip=false;break;}
                                if(settings.DoubleJamb&&Math.Abs(x-(o.Start-1.5*f))<T){flip=false;break;}
                                if(settings.DoubleJamb&&Math.Abs(x-(o.End+1.5*f))<T){flip=true;break;}
                            }
                        var u=flip?p.u*(-1):p.u;
                        var n=flip?p.n*(-1):p.n;
                        plan.Paths.Add(new DraftPath(CSection(settings).Select(v=>center+u*v.X+n*v.Y),true,jamb?DraftKind.Opening:DraftKind.Stud));
                        if(++plan.StudCount>MaximumStuds)throw Invalid("Quá nhiều xương.");
                    }
                    var positions=new List<(double x,bool jamb)>();
                    foreach(var x in ReferenceGrid(start,end,gridReferences==null?0:gridReferences[i].left,gridReferences==null?p.len:gridReferences[i].right,settings.StudSpacing,settings.StartOffset,settings.Reverse,settings.StudFlange))
                    {
                        var f=settings.StudFlange/2;
                        if(segOpen.Any(o=>x+f>o.Start-jambWidth+T&&x-f<o.End+jambWidth-T))continue;
                        positions.Add((x,false));
                    }
                    foreach(var o in segOpen)
                        for(int j=0;j<(settings.DoubleJamb?2:1);j++)
                        {
                            positions.Add((o.Start-settings.StudFlange*(j+.5),true));
                            positions.Add((o.End+settings.StudFlange*(j+.5),true));
                        }
                    var extra=FillPitchGaps(positions,settings.StudSpacing,settings.StudFlange,
                        (a,b)=>segOpen.Any(o=>a<=o.Start+T&&b>=o.End-T));
                    var ordered=positions.OrderBy(x=>x.x).ToArray();
                    ScoreBays(plan,ordered.Select(x=>x.x),settings.StudSpacing,(a,b)=>segOpen.Any(o=>a<=o.Start+T&&b>=o.End-T));
                    foreach(var at in ordered)AddProfile(at.x,at.jamb);
                    if(settings.DrawDimensions)
                    {
                        // Actual C-to-C placement, including jamb studs and short
                        // residual bays. Never treat the doorway void as a pitch.
                        // First dimension is from the selected segment start edge
                        // to the first interior C; perimeter C is at its half-flange
                        // offset and does not shift the board module. Reverse mirrors
                        // the reference. Follow with actual C-to-C dimensions.
                        var sequence=(settings.Reverse?Enumerable.Reverse(ordered):ordered.AsEnumerable()).Select(x=>x.x).ToList();
                        var edge=settings.Reverse?p.len:0;
                        if(sequence.Count>1 && Math.Abs(sequence[0]-(settings.Reverse?end:start))<T)
                            sequence.RemoveAt(0);
                        sequence.Insert(0,edge);
                        for(int k=1;k<sequence.Count;k++)
                        {
                            var a=sequence[k-1];var b=sequence[k];var span=Math.Abs(b-a);
                            if(span<=T||segOpen.Any(o=>Math.Min(a,b)<=o.Start+T&&Math.Max(a,b)>=o.End-T))continue;
                            var clearance=outer+150+(span<150?130+(k%2)*80:span<250?65:0);
                            plan.Dimensions.Add(new DraftDim(p.a+p.u*a,p.a+p.u*b,p.a+p.u*a+p.n*clearance));
                        }
                    }
                    if(extra>0)plan.Notes.Add("Đoạn "+(i+1)+": thêm "+extra+" C thường giữ bước tối đa sau khi bố trí jamb.");
                }
            }
            // Explicit short dash segments depict only the finished opening, never
            // framing, boards or quantities. Separate output layer; independent of
            // global CAD LTSCALE and available linetype definitions, Preview = Create.
            foreach(var o in finishedOpenings)
            {
                var p=paths[o.Segment];var length=o.End-o.Start;
                var count=(int)Math.Max(2,Math.Min(64,Math.Ceiling(length/100.0)));
                var dash=length/(count+.6*(count-1));var pitch=1.6*dash;
                // Two finished face edges, rather than the selected centerline
                // which may still be visible in the source drawing.
                foreach(var offset in new[]{half+settings.FaceA.Sum(),-half-settings.FaceB.Sum()})
                for(int k=0;k<count;k++)
                {
                    var a=o.Start+k*pitch;
                    var b=k==count-1?o.End:a+dash;
                    plan.Paths.Add(new DraftPath(new[]{p.a+p.u*a+p.n*offset,p.a+p.u*b+p.n*offset},false,DraftKind.OpeningSymbol));
                }
            }
            // Return board at the two vertical jamb faces (plan). Finish
            // line joins both board faces; backing edge is offset to the
            // rough opening only when an explicit setback gives thickness.
            // No additional sheet quantity is inferred from this plan view.
            if(settings.DrawSheets)
                foreach(var o in finishedOpenings)
                {
                    var p=paths[o.Segment];
                    void Return(double x,double lo,double hi)
                    {
                        plan.Paths.Add(new DraftPath(new[]{p.a+p.u*x+p.n*lo,p.a+p.u*x+p.n*hi},false,DraftKind.SheetReturn));
                    }
                    foreach(var side in new[]{(finished:o.Start,rough:o.Start-settings.OpeningSetback),(finished:o.End,rough:o.End+settings.OpeningSetback)})
                    {
                        Return(side.finished,-half-settings.FaceB.Sum(),half+settings.FaceA.Sum());
                        if(settings.OpeningSetback>T)Return(side.rough,-half,half);
                    }
                }
            if(settings.DrawDimensions&&!settings.DrawStuds)
                plan.Notes.Add("Không có C được vẽ để ghi kích thước tim xương.");
            if(paths.Count>1)plan.Notes.Add("Góc vuông: mép vách đã nối miter, xương không đè nhau. Nút liên kết/gia cố đặc thù hãng cần hoàn thiện từ hồ sơ duyệt.");
            plan.Notes.Add("Mặt bằng chỉ ngắt tại lỗ mở do người dùng chọn; không suy diễn cao độ hoặc loại cửa.");
            settings.ValidateOutputLayers(plan);
            return plan;
        }

        // Each physical row is solved by the same guarded single-row planner
        // with its cavity-facing board array empty. Two longitudinal board faces
        // only; no hidden centre skin or shared U between rows.
        private static DraftPlan BuildDoublePlan(IReadOnlyList<Point2> centerline,DraftSettings settings,IReadOnlyList<PlanOpening> sourceOpenings,
            List<(Point2 a,Point2 u,Point2 n,double len)> paths)
        {
            var a=settings.RowSettings(1);var b=settings.RowSettings(2);
            double wa=Math.Max(a.StudWidth,a.TrackWidth),wb=Math.Max(b.StudWidth,b.TrackWidth);
            var half=(wa+settings.FrameGap+wb)/2;
            var shiftA=half-wa/2;var shiftB=-half+wb/2;
            var outer=half+Math.Max(settings.FaceA.Sum(),settings.FaceB.Sum());
            // The complete twin assembly, not just each isolated row, must fit
            // around non-adjacent legs of an orthogonal path.
            for(int i=0;i<paths.Count;i++)for(int j=i+2;j<paths.Count;j++)
                if(SegmentDistance(paths[i].a,centerline[i+1],paths[j].a,centerline[j+1])<=outer*2+T)
                    throw Invalid("Hai hàng khung giao nhau/quá gần ở các đoạn không kề.");
            var openings=(sourceOpenings??Array.Empty<PlanOpening>()).ToArray();
            if(openings.Any(o=>o.Segment<0||o.Segment>=paths.Count||o.Start<0||o.End>paths[o.Segment].len||o.End-o.Start<=T))
                throw Invalid("Lỗ mở không thuộc tuyến vách hai hàng.");
            var result=new DraftPlan{Mode=DraftMode.WallPlan,ResolvedStudReverse=settings.Reverse,OpeningCount=openings.Length};
            void AddRow(DraftSettings row,int id,double shift)
            {
                var offsetPath=new List<Point2>{centerline[0]+paths[0].n*shift};
                for(int i=1;i<centerline.Count-1;i++)offsetPath.Add(centerline[i]+(paths[i-1].n+paths[i].n)*shift);
                offsetPath.Add(centerline.Last()+paths.Last().n*shift);
                var starts=paths.Select((p,i)=>Dot(offsetPath[i]-p.a,p.u)).ToArray();
                var ends=paths.Select((p,i)=>Dot(offsetPath[i+1]-p.a,p.u)).ToArray();
                for(int i=0;i<paths.Count;i++)
                    if(ends[i]-starts[i]<=T)throw Invalid("Đoạn vách hai hàng quá ngắn tại góc.");
                var reference=paths.Select((p,i)=>(left:-starts[i],right:p.len-starts[i])).ToArray();
                var moved=openings.Select(o=>new PlanOpening(o.Segment,o.Start-starts[o.Segment],o.End-starts[o.Segment])).ToArray();
                bool hidden=!row.DrawStuds&&!row.DrawTracks&&!row.DrawSheets;
                if(hidden)row.DrawTracks=true; // still validate physical row clearance; do not emit hidden row.
                var single=BuildPlan(offsetPath,row,moved,reference);
                if(!hidden)MergeRow(result,single,id,planMode:true);
            }
            AddRow(a,1,shiftA);AddRow(b,2,shiftB);
            foreach(var o in openings)
            {
                var p=paths[o.Segment];var length=o.End-o.Start;
                var count=(int)Math.Max(2,Math.Min(64,Math.Ceiling(length/100.0)));
                var dash=length/(count+.6*(count-1));var pitch=1.6*dash;
                // Only two exterior finished opening edges, not the internal
                // gap, are represented by dashed annotation.
                var faceA=half+settings.FaceA.Sum();var faceB=-half-settings.FaceB.Sum();
                void FaceLine(double x1,double x2,double off,DraftKind kind)
                    =>result.Paths.Add(new DraftPath(new[]{p.a+p.u*x1+p.n*off,p.a+p.u*x2+p.n*off},false,kind));
                foreach(var off in new[]{faceA,faceB})
                    for(int k=0;k<count;k++)
                    {
                        var x=o.Start+k*pitch;FaceLine(x,k==count-1?o.End:x+dash,off,DraftKind.OpeningSymbol);
                    }
                // The finished jamb return is transverse only. Its backing
                // is at the two individual rows, never a continuous central skin.
                if(settings.DrawSheets)
                    foreach(var side in new[]{(finish:o.Start,rough:o.Start-settings.OpeningSetback),(finish:o.End,rough:o.End+settings.OpeningSetback)})
                    {
                        var finish=side.finish;
                        // Exterior sheet ends; return face is a drawing outline
                        // and not additional stock nor a prescribed row connection.
                        result.Paths.Add(new DraftPath(new[]{p.a+p.u*finish+p.n*faceB,p.a+p.u*finish+p.n*faceA},false,DraftKind.SheetReturn));
                        if(settings.OpeningSetback>T)
                            foreach(var row in new[]{(shiftA,wa),(shiftB,wb)})
                                result.Paths.Add(new DraftPath(new[]{p.a+p.u*side.rough+p.n*(row.Item1-row.Item2/2),p.a+p.u*side.rough+p.n*(row.Item1+row.Item2/2)},false,DraftKind.SheetReturn));
                    }
            }
            result.Notes.Add("Hai hàng khung C/U độc lập; không có tấm giữa. Tấm hồi theo cấu tạo duyệt.");
            settings.ValidateOutputLayers(result);
            return result;
        }

        private static DraftPlan BuildDoubleElevation(DraftSettings settings,double width,Func<DraftSettings,DraftPlan> build)
        {
            if(width<=T||double.IsNaN(width)||double.IsInfinity(width))throw Invalid("Chiều rộng mặt đứng không hợp lệ.");
            var a=settings.RowSettings(1);var b=settings.RowSettings(2);
            var result=new DraftPlan{Mode=DraftMode.WallElevation,ResolvedStudReverse=settings.Reverse};
            DraftPlan Add(DraftSettings row,int id)
            {
                bool hidden=!row.DrawStuds&&!row.DrawTracks&&!row.DrawSheets;
                if(hidden)row.DrawTracks=true;
                var single=build(row);
                if(id==2)single.Transform(v=>v+new Point2(width+settings.ElevationViewGap,0));
                if(!hidden)MergeRow(result,single,id,planMode:false);
                return single;
            }
            var first=Add(a,1);var second=Add(b,2);
            if(first.OpeningCount!=second.OpeningCount)throw Invalid("Lỗ mở hai hàng không đồng nhất.");
            result.OpeningCount=first.OpeningCount;
            result.Notes.Add("Hai mặt đứng đặt cạnh nhau; mỗi hàng có tấm mặt ngoài tương ứng, không có tấm giữa.");
            settings.ValidateOutputLayers(result);
            return result;
        }
        private static void MergeRow(DraftPlan target,DraftPlan row,int id,bool planMode)
        {
            foreach(var p in row.Paths)
            {
                if(planMode&&(p.Kind==DraftKind.OpeningSymbol||p.Kind==DraftKind.SheetReturn))continue;
                target.Paths.Add(new DraftPath(p.Points,p.Closed,p.Kind,p.LayerIndex,p.MemberRole,id));
            }
            foreach(var d in row.Dimensions)
            {
                var offset=d.Offset;
                if(planMode&&id==2)
                {
                    var v=d.B-d.A;var denom=Dot(v,v);
                    if(denom>T*T){var projection=d.A+v*(Dot(d.Offset-d.A,v)/denom);offset=projection*2-d.Offset;}
                }
                target.Dimensions.Add(new DraftDim(d.A,d.B,offset,id));
            }
            target.StudCount+=row.StudCount;target.TrackCount+=row.TrackCount;target.SheetCount+=row.SheetCount;
            target.OriginalSheets+=row.OriginalSheets;target.PurchasedArea+=row.PurchasedArea;target.CoveredArea+=row.CoveredArea;
            target.ReusableRemainder+=row.ReusableRemainder;target.HasUnverifiedCrossSeams|=row.HasUnverifiedCrossSeams;
            target.ShortStudBays+=row.ShortStudBays;target.StudGapPenalty+=row.StudGapPenalty;
            target.Candidates.AddRange(row.Candidates);
            foreach(var note in row.Notes)if(!target.Notes.Contains(note))target.Notes.Add(note);
        }

        /// <summary>Closed orthogonal elevation, including steps, notches and closed internal openings.
        /// Uses the same validated domain as board layout, without replacing the boundary by its bounds.</summary>
        public static DraftPlan BuildElevation(Boundary2 boundary,IReadOnlyList<Boundary2> holes,DraftSettings settings)
        {
            settings.Validate();
            if(settings.Mode!=DraftMode.WallElevation)throw Invalid("Sai chế độ mặt đứng.");
            if(settings.AutoStudDirection&&(settings.DrawStuds||settings.DrawSheets))return ChooseDirection(settings,s=>BuildElevation(boundary,holes,s));
            if(settings.FrameRows==2)
            {
                var box=boundary.GetBounds();
                return BuildDoubleElevation(settings,box.Max.X-box.Min.X,s=>BuildElevation(boundary,holes,s));
            }
            var finished=PrepareElevationOpenings(boundary,holes,0);
            var frame=PrepareElevationOpenings(boundary,holes,settings.OpeningSetback);
            // A true rectangular elevation with separate non-stacked rectangular
            // openings can use the continuous full-height stud planner exactly
            // as the two-corner entry point. Keep non-rectangular/stacked geometry
            // on the general orthogonal domain planner below.
            if(TryRect(boundary,out var outerRect)&&finished.selectedRects.Count>0&&
                finished.selectedRects.Count==(holes?.Count??0))
            {
                var width=outerRect.Right-outerRect.Left;var height=outerRect.Top-outerRect.Bottom;
                var local=finished.selectedRects.Select(o=>new OpenRect(o.Left-outerRect.Left,o.Bottom-outerRect.Bottom,o.Right-outerRect.Left,o.Top-outerRect.Bottom)).OrderBy(o=>o.Left).ToArray();
                var rough=local.Select(o=>ExpandOpening(o,settings.OpeningSetback,0)).ToArray();
                var jamb=settings.StudFlange*(settings.DoubleJamb?2:1);
                var eligible=rough.All(o=>o.Left>=jamb+T&&o.Right<=width-jamb-T&&o.Top<=height-2*settings.TrackFlange-T&&
                    (o.Bottom<=T||o.Bottom>=2*settings.TrackFlange+T))&&
                    rough.Zip(rough.Skip(1),(a,b)=>b.Left-a.Right).All(gap=>gap>=2*jamb+T);
                if(eligible)
                {
                    var regular=BuildElevation(width,height,local,settings);
                    var origin=new Point2(outerRect.Left,outerRect.Bottom);regular.Transform(v=>v+origin);
                    return regular;
                }
            }
            var d=new SheetDraftPlanner.Domain(frame.outer,frame.holes);
            if(d.Right-d.Left>100000||d.Top-d.Bottom>30000)throw Invalid("Kích thước mặt đứng không hợp lệ.");
            var plan=new DraftPlan{Mode=DraftMode.WallElevation,OpeningCount=d.Holes.Length+frame.doors.Count,ResolvedStudReverse=settings.Reverse};
            var f=settings.StudFlange;var u=settings.TrackFlange;
            var support=new List<Segment2>();var backing=new List<Segment2>();
            // Every slab is bounded by actual vertical polygon edges. Each horizontal
            // span of wall is derived from internal cells, including any opening.
            var tracks=new List<(double a,double b,double y)>();
            void Rect(double a,double b,double c,double e,DraftKind kind,DraftMemberRole role)
            {
                if(c-a<=T||e-b<=T)throw Invalid("Mảng mặt đứng quá hẹp cho tiết diện đã chọn.");
                plan.Paths.Add(new DraftPath(new[]{new Point2(a,b),new Point2(c,b),new Point2(c,e),new Point2(a,e)},true,kind,memberRole:role));
            }
            for(int i=1;i<d.X.Length;i++)
            {
                var a=d.X[i-1];var b=d.X[i];var mid=(a+b)/2;
                var intervals=new List<(double bottom,double top)>();
                for(int j=1;j<d.Y.Length;j++)
                {
                    var lo=d.Y[j-1];var hi=d.Y[j];
                    if(!d.Contains(mid,(lo+hi)/2))continue;
                    if(intervals.Count>0&&Math.Abs(intervals.Last().top-lo)<T)
                        intervals[intervals.Count-1]=(intervals.Last().bottom,hi);
                    else intervals.Add((lo,hi));
                }
                if(intervals.Count==0)continue;
                bool studSupport=settings.DrawStuds||settings.DrawSheets;
                if((studSupport&&b-a<2*f+T)||intervals.Any(q=>q.top-q.bottom<=2*u+T))
                    throw Invalid("Mảng mặt đứng quá hẹp cho tiết diện đã chọn. Kiểm tra biên hoặc chia vùng.");
                var positions=new List<(double x,bool jamb)>();
                if(studSupport)
                {
                    // A jamb is on the solid side of an internal opening, not
                    // on the shortened stud directly above/below that opening.
                    bool jambAtLeft=d.Holes.Any(h=>Math.Abs(h.Max(v=>v.X)-a)<T)||frame.doors.Any(o=>Math.Abs(o.Right-a)<T);
                    bool jambAtRight=d.Holes.Any(h=>Math.Abs(h.Min(v=>v.X)-b)<T)||frame.doors.Any(o=>Math.Abs(o.Left-b)<T);
                    foreach(var x in ReferenceGrid(a+f/2,b-f/2,d.Left,d.Right,settings.StudSpacing,settings.StartOffset,settings.Reverse,f))
                        positions.Add((x,(jambAtLeft&&Math.Abs(x-a-f/2)<T)||(jambAtRight&&Math.Abs(x-b+f/2)<T)));
                    if(settings.DoubleJamb)
                    {
                        if((jambAtLeft||jambAtRight)&&b-a<3*f+T)
                            throw Invalid("Không đủ chỗ bố trí C đôi cạnh lỗ mở.");
                        if(jambAtLeft&&jambAtRight&&b-a<4*f+T)
                            throw Invalid("Không đủ chỗ bố trí C đôi giữa hai lỗ mở.");
                        void Add(double x)
                        {
                            positions.RemoveAll(p=>Math.Abs(p.x-x)<f-T&&!p.jamb&&p.x>a+f/2+T&&p.x<b-f/2-T);
                            positions.Add((x,true));
                        }
                        if(jambAtLeft)Add(a+1.5*f);
                        if(jambAtRight)Add(b-1.5*f);
                    }
                    FillPitchGaps(positions,settings.StudSpacing,f);
                    ScoreBays(plan,positions.Select(x=>x.x),settings.StudSpacing);
                }
                foreach(var q in intervals)
                {
                    tracks.Add((a,b,q.bottom));
                    tracks.Add((a,b,q.top-u));
                    if(settings.DrawStuds||settings.DrawSheets)
                        foreach(var at in positions.OrderBy(p=>p.x))
                        {
                            // Actual member stops at flange of adjacent horizontal
                            // track. Seam support extends only to the adjoining edge.
                            support.Add(new Segment2(new Point2(at.x,q.bottom),new Point2(at.x,q.top)));
                            if(settings.DrawStuds)
                            {
                                Rect(at.x-f/2,q.bottom+u,at.x+f/2,q.top-u,at.jamb?DraftKind.Opening:DraftKind.Stud,DraftMemberRole.VerticalStud);
                                if(++plan.StudCount>MaximumStuds)throw Invalid("Quá nhiều xương.");
                            }
                        }
                }
            }
            // Join adjacent horizontal tracks with the same elevation, but never bridge
            // an opening or step: a non-contiguous run starts another member.
            foreach(var group in tracks.GroupBy(t=>t.y))
            {
                double? a=null;double b=0;
                void Emit()
                {
                    if(!a.HasValue)return;
                    backing.Add(new Segment2(new Point2(a.Value,group.Key+u/2),new Point2(b,group.Key+u/2)));
                    if(settings.DrawTracks){Rect(a.Value,group.Key,b,group.Key+u,DraftKind.Track,DraftMemberRole.HorizontalTrack);plan.TrackCount++;}
                }
                foreach(var t in group.OrderBy(t=>t.a))
                {
                    if(a.HasValue&&Math.Abs(t.a-b)<=T)b=t.b;
                    else{Emit();a=t.a;b=t.b;}
                }
                Emit();
            }
            if(settings.DrawDimensions)
            {
                plan.Dimensions.Add(new DraftDim(new Point2(d.Left,d.Bottom),new Point2(d.Right,d.Bottom),new Point2(d.Left,d.Bottom-150)));
                plan.Dimensions.Add(new DraftDim(new Point2(d.Left,d.Bottom),new Point2(d.Left,d.Top),new Point2(d.Left-150,d.Bottom)));
                if(settings.OpeningSetback>0||frame.doors.Count>0)
                    foreach(var o in finished.selectedRects)
                    {
                        plan.Dimensions.Add(new DraftDim(new Point2(o.Left,o.Top),new Point2(o.Right,o.Top),new Point2(o.Left,o.Top+80)));
                        plan.Dimensions.Add(new DraftDim(new Point2(o.Left,o.Bottom),new Point2(o.Left,o.Top),new Point2(o.Left+80,o.Bottom)));
                    }
            }
            if(settings.DrawSheets)
            {
                var seam=new List<SheetDraftPlanner.SeamToken>();
                var xs=finished.holes.SelectMany(h=>h.Vertices.Select(v=>v.X)).Concat(finished.doors.SelectMany(o=>new[]{o.Left,o.Right})).ToArray();
                var ys=finished.holes.SelectMany(h=>h.Vertices.Select(v=>v.Y)).Concat(finished.doors.Select(o=>o.Top)).ToArray();
                SheetDraftPlanner.AppendLayers(plan,finished.outer,finished.holes,support,backing,settings,settings.FaceA,DraftKind.SheetA,settings.SheetDirection,xs,seam,ys);
                SheetDraftPlanner.AppendLayers(plan,finished.outer,finished.holes,support,backing,settings,settings.FaceB,DraftKind.SheetB,settings.SheetDirection,xs,seam,ys);
            }
            plan.Notes.Add("Mặt đứng theo biên kín vuông góc; kiểm tra cấu tạo gia cố và liên kết theo hồ sơ duyệt.");
            settings.ValidateOutputLayers(plan);
            return plan;
        }

        public static DraftPlan BuildElevation(double width,double height,IReadOnlyList<OpenRect> input,DraftSettings settings)
        {
            settings.Validate();
            if(settings.Mode!=DraftMode.WallElevation)throw Invalid("Sai chế độ mặt đứng.");
            if(settings.AutoStudDirection&&(settings.DrawStuds||settings.DrawSheets))return ChooseDirection(settings,s=>BuildElevation(width,height,input,s));
            if(settings.FrameRows==2)return BuildDoubleElevation(settings,width,s=>BuildElevation(width,height,input,s));
            if(width<settings.StudFlange*2||height<settings.TrackFlange*2||width>100000||height>30000||
                double.IsNaN(width)||double.IsNaN(height)) throw Invalid("Kích thước mặt đứng không hợp lệ.");
            var finishedOpens=(input??Array.Empty<OpenRect>()).OrderBy(o=>o.Left).ToList();
            var opens=finishedOpens.Select(o=>ExpandOpening(o,settings.OpeningSetback,0)).ToList();
            if(opens.Count>32)throw Invalid("Quá nhiều lỗ mở.");
            var f=settings.StudFlange;var u=settings.TrackFlange;
            var jambWidth=f*(settings.DoubleJamb?2:1);
            for(var i=0;i<opens.Count;i++)
            {
                var o=opens[i];
                if(new[]{o.Left,o.Right,o.Bottom,o.Top}.Any(v=>double.IsNaN(v)||double.IsInfinity(v))||
                    o.Left<jambWidth+T||o.Right>width-jambWidth-T||o.Right-o.Left<=T||
                    o.Bottom<0||o.Top<=o.Bottom+T||o.Top>height-2*u-T||
                    (o.Bottom>T&&o.Bottom<2*u+T)||
                    (i>0&&o.Left<opens[i-1].Right+2*jambWidth+T))
                    throw Invalid("Lỗ mở/khung gia cố ngoài biên hoặc chồng lấn. TEST không nhận lỗ xếp đứng.");
            }

            var plan=new DraftPlan{Mode=DraftMode.WallElevation,OpeningCount=opens.Count,ResolvedStudReverse=settings.Reverse};
            var support=new List<Segment2>();
            var backing=new List<Segment2>();
            void Rect(double a,double b,double c,double d,DraftKind kind,DraftMemberRole role)
            {
                if(c-a<=T||d-b<=T)throw Invalid("Mảnh khung bằng 0.");
                plan.Paths.Add(new DraftPath(new[]{new Point2(a,b),new Point2(c,b),new Point2(c,d),new Point2(a,d)},true,kind,memberRole:role));
            }
            void Stud(double x,double bottom,double top,bool jamb)
            {
                if(top-bottom<=T)return;
                support.Add(new Segment2(new Point2(x,bottom),new Point2(x,top)));
                if(settings.DrawStuds)
                {
                    // Elevation displays actual flange footprint width; no fictitious area for the channel web.
                    Rect(x-f/2,bottom,x+f/2,top,jamb?DraftKind.Opening:DraftKind.Stud,DraftMemberRole.VerticalStud);
                    if(++plan.StudCount>MaximumStuds)throw Invalid("Quá nhiều xương.");
                }
            }
            void Track(double a,double b,double y,bool opening)
            {
                if(b-a<=T)return;
                backing.Add(new Segment2(new Point2(a,y+u/2),new Point2(b,y+u/2)));
                if(settings.DrawTracks){ Rect(a,y,b,y+u,opening?DraftKind.Opening:DraftKind.Track,DraftMemberRole.HorizontalTrack); plan.TrackCount++; }
            }
            // The wall elevation support envelope reaches the approved perimeter.
            // Resolve ordinary studs and jamb centers before emitting any footprints;
            // opening substitution cannot silently leave a gap larger than the chosen pitch.
            if(settings.DrawStuds||settings.DrawSheets)
            {
                var positions=new List<(double x,bool jamb)>();
                OpenRect Blocked(double x)=>opens.FirstOrDefault(o=>x+f/2>o.Left-jambWidth+T&&x-f/2<o.Right+jambWidth-T);
                bool AllowedOrdinary(double x)
                {
                    var o=Blocked(x);
                    return o.Right<=o.Left||x-f/2>=o.Left-T&&x+f/2<=o.Right+T;
                }
                foreach(var x in ReferenceGrid(f/2,width-f/2,0,width,settings.StudSpacing,settings.StartOffset,settings.Reverse,f))
                    if(AllowedOrdinary(x))positions.Add((x,false));
                foreach(var o in opens)
                    for(var j=0;j<(settings.DoubleJamb?2:1);j++)
                    {
                        positions.Add((o.Left-f*(j+.5),true));
                        positions.Add((o.Right+f*(j+.5),true));
                    }
                // Above each opening there is still wall, so all projected gaps
                // must be supported. Inside an opening ordinary C are short pieces.
                var extra=FillPitchGaps(positions,settings.StudSpacing,f);
                ScoreBays(plan,positions.Select(x=>x.x),settings.StudSpacing);
                foreach(var at in positions.OrderBy(x=>x.x))
                {
                    if(at.jamb){Stud(at.x,u,height-u,true);continue;}
                    if(!AllowedOrdinary(at.x))
                        throw Invalid("Không đủ khoảng đặt C thường để giữ bước và tránh chồng jamb. Điều chỉnh bước/lệch đầu.");
                    var o=Blocked(at.x);
                    if(o.Right>o.Left)
                    {
                        if(o.Bottom>T)Stud(at.x,u,o.Bottom-u,false);
                        Stud(at.x,o.Top+u,height-u,false);
                    }
                    else Stud(at.x,u,height-u,false);
                }
                if(extra>0)plan.Notes.Add("Thêm "+extra+" vị trí C thường trong phương án khung để giữ bước tối đa quanh lỗ mở; giữ nguyên jamb.");
            }
            foreach(var o in opens)
            {
                Track(o.Left,o.Right,o.Top,true);
                if(o.Bottom>T)Track(o.Left,o.Right,o.Bottom-u,true);
            }
            // Bottom U is broken only for the door at floor level; window keeps the bottom U.
            var current=0.0;
            foreach(var o in opens.Where(x=>x.Bottom<=T))
            { Track(current,o.Left,0,false);current=o.Right; }
            Track(current,width,0,false);
            Track(0,width,height-u,false);
            if(settings.DrawDimensions)
            {
                plan.Dimensions.Add(new DraftDim(new Point2(0,0),new Point2(width,0),new Point2(0,-150)));
                plan.Dimensions.Add(new DraftDim(new Point2(0,0),new Point2(0,height),new Point2(-150,0)));
                foreach(var o in finishedOpens)
                {
                    plan.Dimensions.Add(new DraftDim(new Point2(o.Left,o.Top),new Point2(o.Right,o.Top),new Point2(o.Left,o.Top+80)));
                    plan.Dimensions.Add(new DraftDim(new Point2(o.Left,o.Bottom),new Point2(o.Left,o.Top),new Point2(o.Left+80,o.Bottom)));
                }
            }
            if(settings.DrawSheets)
            {
                // Outer boundary integrates door notches; floating window rectangles are holes.
                var perimeter=new List<Point2>{new Point2(0,0)};
                foreach(var o in finishedOpens.Where(x=>x.Bottom<=T))
                {
                    perimeter.Add(new Point2(o.Left,0));perimeter.Add(new Point2(o.Left,o.Top));
                    perimeter.Add(new Point2(o.Right,o.Top));perimeter.Add(new Point2(o.Right,0));
                }
                perimeter.Add(new Point2(width,0));perimeter.Add(new Point2(width,height));perimeter.Add(new Point2(0,height));
                var holes=finishedOpens.Where(x=>x.Bottom>T).Select(o=>new Boundary2(new[]{new Point2(o.Left,o.Bottom),new Point2(o.Right,o.Bottom),
                    new Point2(o.Right,o.Top),new Point2(o.Left,o.Top)})).ToList();
                // Board seam can be fastened to actual vertical stud footprint, not a made-up grid.
                // Extend only to the surrounding continuous U interface, not through openings.
                var boardSupport=support.Select(seg=>new Segment2(
                    new Point2(seg.A.X,Math.Abs(seg.A.Y-u)<T?0:seg.A.Y),
                    new Point2(seg.B.X,Math.Abs(seg.B.Y-(height-u))<T?height:seg.B.Y))).ToList();
                // Short studs above/below a window abut the header/sill, extend to that boundary
                // with the same x-coordinate; no crossing the opening.
                foreach(var o in opens)
                {
                    for(int i=0;i<boardSupport.Count;i++)
                    {
                        var seg=boardSupport[i];
                        if(seg.A.X>o.Left&&seg.A.X<o.Right)
                        {
                            if(Math.Abs(seg.A.Y-(o.Top+u))<T)
                                boardSupport[i]=new Segment2(new Point2(seg.A.X,o.Top),seg.B);
                            else if(Math.Abs(seg.B.Y-(o.Bottom-u))<T)
                                boardSupport[i]=new Segment2(seg.A,new Point2(seg.B.X,o.Bottom));
                        }
                    }
                }
                var avoid=finishedOpens.SelectMany(o=>new[]{o.Left,o.Right}).ToArray();
                var avoidY=finishedOpens.SelectMany(o=>new[]{o.Bottom,o.Top}).Where(y=>y>T&&y<height-T).ToArray();
                var seams=new List<SheetDraftPlanner.SeamToken>();
                SheetDraftPlanner.AppendLayers(plan,new Boundary2(perimeter),holes,boardSupport,backing,settings,
                    settings.FaceA,DraftKind.SheetA,settings.SheetDirection,avoid,seams,avoidY);
                SheetDraftPlanner.AppendLayers(plan,new Boundary2(perimeter),holes,boardSupport,backing,settings,
                    settings.FaceB,DraftKind.SheetB,settings.SheetDirection,avoid,seams,avoidY);
            }
            plan.Notes.Add("C/U và jamb là hình học minh họa theo tiết diện nhập; xác nhận loại gia cố, tải trọng, chiều cao và mối nối theo hồ sơ được duyệt.");
            settings.ValidateOutputLayers(plan);
            return plan;
        }

        private static OpenRect ExpandOpening(OpenRect o,double setback,double floor)
        {
            if(new[]{o.Left,o.Right,o.Bottom,o.Top}.Any(v=>double.IsNaN(v)||double.IsInfinity(v))||
               o.Right-o.Left<=T||o.Top-o.Bottom<=T||o.Bottom<floor-T)
                throw Invalid("Lỗ mở không hợp lệ.");
            bool door=Math.Abs(o.Bottom-floor)<=T;
            var bottom=door?floor:o.Bottom-setback;
            if(!door&&bottom<=floor+T)
                throw Invalid("Lùi xương cửa sổ chạm sàn; giảm độ lùi hoặc kiểm tra loại lỗ mở.");
            return new OpenRect(o.Left-setback,bottom,o.Right+setback,o.Top+setback);
        }

        private static Boundary2 Rectangle(OpenRect r)=>new Boundary2(new[]{
            new Point2(r.Left,r.Bottom),new Point2(r.Right,r.Bottom),new Point2(r.Right,r.Top),new Point2(r.Left,r.Top)});

        private static bool TryRect(Boundary2 loop,out OpenRect rect)
        {
            var b=loop.GetBounds();
            rect=new OpenRect(b.Min.X,b.Min.Y,b.Max.X,b.Max.Y);
            if(loop.Vertices.Count!=4||rect.Right-rect.Left<=T||rect.Top-rect.Bottom<=T)return false;
            var corners=loop.Vertices.Select(v=>(Math.Abs(v.X-b.Min.X)<=T?0:Math.Abs(v.X-b.Max.X)<=T?1:-1,
                Math.Abs(v.Y-b.Min.Y)<=T?0:Math.Abs(v.Y-b.Max.Y)<=T?1:-1)).ToArray();
            return corners.All(c=>c.Item1>=0&&c.Item2>=0)&&corners.Distinct().Count()==4&&
                Enumerable.Range(0,4).All(i=>corners[i].Item1==corners[(i+1)%4].Item1||corners[i].Item2==corners[(i+1)%4].Item2);
        }

        // Explicit selected floor-level rectangular doors are converted to
        // notches in the true orthogonal wall boundary. No automatic guess
        // or diagonal substitute for arbitrary boundary shapes.
        private static Boundary2 NotchDoors(Boundary2 outer,IReadOnlyList<OpenRect> doors,double floor)
        {
            if(doors.Count==0)return outer;
            var src=outer.Vertices;
            var used=new HashSet<int>();
            var result=new List<Point2>();
            for(int i=0;i<src.Count;i++)
            {
                var a=src[i];var b=src[(i+1)%src.Count];result.Add(a);
                if(Math.Abs(a.Y-floor)>T||Math.Abs(b.Y-floor)>T||Math.Abs(a.X-b.X)<=T)continue;
                bool forward=b.X>a.X;
                var eligible=Enumerable.Range(0,doors.Count).Where(j=>doors[j].Left>Math.Min(a.X,b.X)+T&&doors[j].Right<Math.Max(a.X,b.X)-T)
                    .OrderBy(j=>forward?doors[j].Left:-doors[j].Right).ToList();
                double last=forward?a.X:b.X;
                // Test overlap independent of boundary orientation.
                var ordered=eligible.Select(j=>doors[j]).OrderBy(r=>r.Left).ToArray();
                for(int j=1;j<ordered.Length;j++)if(ordered[j].Left-ordered[j-1].Right<=T)throw Invalid("Lỗ mở sau lùi xương chồng nhau.");
                foreach(var j in eligible)
                {
                    if(!used.Add(j))throw Invalid("Lỗ mở chạm nhiều đoạn sàn.");
                    var r=doors[j];double x1=forward?r.Left:r.Right,x2=forward?r.Right:r.Left;
                    result.Add(new Point2(x1,floor));result.Add(new Point2(x1,r.Top));
                    result.Add(new Point2(x2,r.Top));result.Add(new Point2(x2,floor));
                }
            }
            if(used.Count!=doors.Count)throw Invalid("Cửa đi phải nằm trên một đoạn sàn thẳng; giảm độ lùi hoặc chia vùng.");
            return new Boundary2(result);
        }

        private static (Boundary2 outer,List<Boundary2> holes,List<OpenRect> doors,List<OpenRect> selectedRects) PrepareElevationOpenings(
            Boundary2 outer,IReadOnlyList<Boundary2> selected,double setback)
        {
            var floor=outer.GetBounds().Min.Y;
            var doors=new List<OpenRect>();var holes=new List<Boundary2>();var rects=new List<OpenRect>();
            foreach(var loop in selected??Array.Empty<Boundary2>())
            {
                if(TryRect(loop,out var r))
                {
                    rects.Add(r);var rough=ExpandOpening(r,setback,floor);
                    if(Math.Abs(r.Bottom-floor)<=T)doors.Add(rough);
                    else holes.Add(Rectangle(rough));
                }
                else
                {
                    if(setback>T)throw Invalid("Lùi xương hiện hỗ trợ lỗ mở chữ nhật. Chọn lại biên hoặc nhập 0.");
                    holes.Add(loop);
                }
            }
            if(doors.Count+holes.Count>32)throw Invalid("Quá nhiều lỗ mở.");
            var wall=NotchDoors(outer,doors,floor);
            // Validate the actual notch and remaining window holes, including
            // contacts/overlap after offset, before framing or boards.
            _=new SheetDraftPlanner.Domain(wall,holes);
            return (wall,holes,doors,rects);
        }

        // Evaluate two independently valid plans. Preview/Create retain the chosen
        // complete plan; never merge grids or weaken eligibility checks.
        private static DraftPlan ChooseDirection(DraftSettings request,Func<DraftSettings,DraftPlan> build)
        {
            DraftPlan forward=null,reverse=null;string firstError=null,lastError=null;
            var a=request.Clone();a.AutoStudDirection=false;a.Reverse=false;
            var b=request.Clone();b.AutoStudDirection=false;b.Reverse=true;
            try{forward=build(a);}catch(InvalidOperationException e){firstError=e.Message;}
            try{reverse=build(b);}catch(InvalidOperationException e){lastError=e.Message;}
            if(forward==null&&reverse==null)
                throw Invalid("Cả hai hướng rải C không hợp lệ: "+firstError+" | "+lastError);
            var selected=forward??reverse;
            if(forward!=null&&reverse!=null&&Better(reverse,forward,request))selected=reverse;
            selected.Notes.Add(selected.ResolvedStudReverse
                ?"Hướng rải C tự động: từ cuối tuyến."
                :"Hướng rải C tự động: từ đầu tuyến.");
            return selected;
        }
        private static bool Better(DraftPlan a,DraftPlan b,DraftSettings s)
        {
            if(s.Mode==DraftMode.WallElevation&&s.DrawSheets)
            {
                if(a.OriginalSheets!=b.OriginalSheets)return a.OriginalSheets<b.OriginalSheets;
                if(Math.Abs(a.ScrapArea-b.ScrapArea)>1)return a.ScrapArea<b.ScrapArea;
            }
            if(a.StudCount!=b.StudCount)return a.StudCount<b.StudCount;
            if(a.ShortStudBays!=b.ShortStudBays)return a.ShortStudBays<b.ShortStudBays;
            return a.StudGapPenalty<b.StudGapPenalty-1e-6;
        }
        private static void ScoreBays(DraftPlan plan,IEnumerable<double> stations,double step,Func<double,double,bool> skip=null)
        {
            var ordered=stations.OrderBy(x=>x).ToArray();
            for(int i=1;i<ordered.Length;i++)
            {
                var a=ordered[i-1];var b=ordered[i];var gap=b-a;
                if(skip!=null&&skip(a,b))continue;
                if(gap<step*.5)plan.ShortStudBays++;
                var loss=Math.Max(0,1-gap/step);
                plan.StudGapPenalty+=loss*loss;
            }
        }

        private static int FillPitchGaps(List<(double x,bool jamb)> positions,double step,double profile,
            Func<double,double,bool> skip=null)
        {
            var original=positions.OrderBy(x=>x.x).ToArray();
            int added=0;
            for(int i=0;i<original.Length-1;i++)
            {
                var a=original[i].x;var b=original[i+1].x;var gap=b-a;
                if(gap<profile-T)throw Invalid("Xương đứng chồng tiết diện quanh lỗ mở.");
                if(gap<=step+T||skip!=null&&skip(a,b))continue;
                var intervals=(int)Math.Ceiling(gap/step);
                if(gap/intervals<profile-T)
                    throw Invalid("Không đủ chỗ bổ sung C thường mà không chồng tiết diện.");
                for(int j=1;j<intervals;j++)
                {
                    if(positions.Count>=MaximumStuds)throw Invalid("Quá nhiều xương.");
                    positions.Add((a+gap*j/intervals,false));added++;
                }
            }
            return added;
        }

        // Lay out ordinary studs from the reference wall edge, not from
        // the center of the perimeter stud or each opening/slab edge.
        // Extra perimeter/jamb members must not reset the module.
        private static List<double> ReferenceGrid(double a,double b,double left,double right,double step,double offset,bool reverse,double profile)
        {
            if(b<=a+T)throw Invalid("Không đủ chiều dài cho xương.");
            var values=new List<double>{a,b};
            var phase=reverse?right-(offset>T?offset:step):left+(offset>T?offset:step);
            var first=phase+Math.Ceiling((a+profile-T-phase)/step)*step;
            for(var x=first;x<=b-profile+T;x+=step)
            {
                values.Add(x);
                if(values.Count>MaximumStuds)throw Invalid("Quá nhiều xương.");
            }
            values.Sort();
            return values;
        }

        private static IEnumerable<Point2> CSection(DraftSettings s)
        {
            // True closed thin-wall shape, not filled bounding box. Open side faces +local X.
            var f=s.StudFlange; var h=s.StudWidth/2; var g=s.StudGauge; var l=s.StudLip;
            var x=-f/2;var z=f/2;
            if(l<=g+T)
                return new[]{new Point2(z,-h),new Point2(x,-h),new Point2(x,h),new Point2(z,h),new Point2(z,h-g),new Point2(x+g,h-g),new Point2(x+g,-h+g),new Point2(z,-h+g)};
            return new[]{new Point2(z,-h+l),new Point2(z,-h),new Point2(x,-h),new Point2(x,h),new Point2(z,h),
                new Point2(z,h-l),new Point2(z-g,h-l),new Point2(z-g,h-g),new Point2(x+g,h-g),
                new Point2(x+g,-h+g),new Point2(z-g,-h+g),new Point2(z-g,-h+l)};
        }
        private static double Dot(Point2 p,Point2 q)=>p.X*q.X+p.Y*q.Y;
        private static double PointSegment(Point2 p,Point2 a,Point2 b)
        {var v=b-a;var q=Math.Max(0,Math.Min(1,Dot(p-a,v)/Dot(v,v)));return p.DistanceTo(a+v*q);}
        private static double Cross(Point2 p,Point2 q)=>p.X*q.Y-p.Y*q.X;
        private static double SegmentDistance(Point2 a,Point2 b,Point2 c,Point2 d)
        {
            var u=b-a;var v=d-c;var den=Cross(u,v);
            if(Math.Abs(den)>1e-7)
            {var s=Cross(c-a,v)/den;var t=Cross(c-a,u)/den;if(s>=0&&s<=1&&t>=0&&t<=1)return 0;}
            return new[]{PointSegment(a,c,d),PointSegment(b,c,d),PointSegment(c,a,b),PointSegment(d,a,b)}.Min();
        }
        private static InvalidOperationException Invalid(string x)=>new InvalidOperationException(x);
    }
}
