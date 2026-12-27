using System;
using System.Linq;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DraftModeAuditTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 Rect(double w,double h)=>new Boundary2(new[]{P(0,0),P(w,0),P(w,h),P(0,h)});
        private static Segment2[] Xp()=>Enumerable.Range(0,13)
            .Select(i=>new Segment2(P(i*400,0),P(i*400,2400))).ToArray();
        [TestMethod]
        public void ElevationFrameOnlyIgnoresDisabledBoardAndDimInputs()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=false,DrawDimensions=false,
                SheetWidth=double.NaN,SheetLength=-1,MinimumPiece=-1,MinimumStagger=-1,
                DimLayer="bad|layer",DimStyle="missing",FaceA=null,FaceB=null,SheetLayerA=""};
            var result=WallDraftPlanner.BuildElevation(4800,2800,null,s);
            Assert.IsTrue(result.StudCount>0);
            Assert.IsTrue(result.TrackCount>0);
            Assert.AreEqual(0,result.Dimensions.Count);
            Assert.AreEqual(0,result.SheetCount);
            s.DrawDimensions=true;
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(4800,2800,null,s));
        }
        [TestMethod]
        public void TracksOnlyElevationDoesNotFailOnUnusedStudPitch()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawStuds=false,DrawTracks=true,
                DrawSheets=false,DrawDimensions=false,StudSpacing=double.NaN,StartOffset=-1};
            var p=WallDraftPlanner.BuildElevation(4800,2800,new[]{new OpenRect(1200,0,2100,2100)},s);
            Assert.AreEqual(0,p.StudCount);
            Assert.AreEqual(4,p.TrackCount);
            Assert.IsTrue(p.Paths.Any(x=>x.Kind==DraftKind.Opening));
            s.DrawStuds=true;
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(4800,2800,null,s));
        }
        [TestMethod]
        public void WallPlanBoardEdgesDoNotRequireStockCuttingInputs()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,DrawStuds=false,DrawTracks=false,DrawDimensions=false,
                DrawSheets=true,FaceA=new[]{9.0,12.7},FaceB=Array.Empty<double>(),
                SheetWidth=double.NaN,SheetLength=-1,MinimumPiece=-1,Kerf=-1};
            var plan=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s);
            Assert.AreEqual(2,plan.Paths.Count);
            Assert.IsTrue(plan.Paths.All(x=>x.Kind==DraftKind.SheetA));
            Assert.AreEqual(2,plan.Paths.Select(x=>x.LayerIndex).Distinct().Count());
            Assert.AreEqual(0,plan.OriginalSheets);
            Assert.IsTrue(plan.Summary.Contains("Không bóc số tấm từ mặt bằng"));
        }
        [TestMethod]
        public void SelectedZeroLayerWallBoardGroupRejectedRatherThanDimOnly()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,DrawStuds=false,DrawTracks=false,DrawSheets=true,
                DrawDimensions=true,FaceA=Array.Empty<double>(),FaceB=Array.Empty<double>()};
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s));
        }
        [TestMethod]
        public void CeilingIgnoresWallFieldsButRejectsNonfiniteMeasuredBacking()
        {
            var s=new DraftSettings{Mode=DraftMode.ConcealedSheets,SheetWidth=1200,SheetLength=2400,
                MaxXpGap=400,AllowCrossSeamsWithoutContinuousBacking=true,
                StudWidth=-1,StudLayer="",FaceA=null,FaceB=null,DrawDimensions=false,DimLayer=""};
            var plan=SheetDraftPlanner.BuildCeiling(Rect(4800,2400),null,Xp(),null,s);
            Assert.AreEqual(4,plan.OriginalSheets);
            Assert.IsFalse(plan.Summary.Contains("C/U"));
            Assert.IsTrue(plan.Candidates.Single(x=>x.Selected).Scope.Contains("Lớp 1"));
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(Rect(4800,2400),null,Xp(),
                new[]{new Segment2(P(0,double.NaN),P(4800,double.NaN))},s));
        }
        [TestMethod]
        public void OpeningJambSubstitutionKeepsActualMaximumStudPitch()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=false,DrawDimensions=false,
                StudSpacing=1220.0/3,DoubleJamb=true};
            var p=WallDraftPlanner.BuildElevation(6100,2800,new[]{new OpenRect(255,0,1155,2100)},s);
            var centers=p.Paths.Where(x=>(x.Kind==DraftKind.Stud||x.Kind==DraftKind.Opening)&&
                x.Points.Min(v=>v.Y)<=2500&&x.Points.Max(v=>v.Y)>=2500)
                .Select(x=>(x.Points.Min(v=>v.X)+x.Points.Max(v=>v.X))/2).OrderBy(x=>x).ToArray();
            Assert.IsTrue(centers.Zip(centers.Skip(1),(a,b)=>b-a).All(g=>g<=s.StudSpacing+.1));
            Assert.IsTrue(p.Notes.Any(n=>n.Contains("vị trí C thường")));
            s.Mode=DraftMode.WallPlan;
            var plan=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(6100,0)},s,new[]{new PlanOpening(0,255,1155)});
            var x=plan.Paths.Where(v=>v.Kind==DraftKind.Stud||v.Kind==DraftKind.Opening)
                .Select(v=>(v.Points.Min(q=>q.X)+v.Points.Max(q=>q.X))/2).OrderBy(v=>v).ToArray();
            Assert.IsFalse(x.Any(v=>v>255&&v<1155));
            Assert.IsTrue(x.Zip(x.Skip(1),(a,b)=>(a,b)).All(g=>g.a<255&&g.b>1155||g.b-g.a<=s.StudSpacing+.1));
            Assert.IsTrue(plan.Notes.Any(n=>n.Contains("C thường")));
            // Single jamb is now the default. It preserves the maximum pitch
            // without adding a redundant residual stud for this exact opening.
            s.DoubleJamb=false;s.Mode=DraftMode.WallElevation;
            var single=WallDraftPlanner.BuildElevation(6100,2800,new[]{new OpenRect(255,0,1155,2100)},s);
            var sx=single.Paths.Where(v=>v.OutputKind==DraftKind.Stud&&v.Points.Min(q=>q.Y)<=2500&&v.Points.Max(q=>q.Y)>=2500)
                .Select(v=>(v.Points.Min(q=>q.X)+v.Points.Max(q=>q.X))/2).OrderBy(v=>v).ToArray();
            Assert.IsTrue(sx.Zip(sx.Skip(1),(a,b)=>b-a).All(g=>g<=s.StudSpacing+.1));
            Assert.AreEqual(2,single.Paths.Count(v=>v.Kind==DraftKind.Opening&&v.MemberRole==DraftMemberRole.VerticalStud));
            s.Mode=DraftMode.WallPlan;
            var one=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(6100,0)},s,new[]{new PlanOpening(0,255,1155)});
            var ox=one.Paths.Where(v=>v.OutputKind==DraftKind.Stud).Select(v=>(v.Points.Min(q=>q.X)+v.Points.Max(q=>q.X))/2).OrderBy(v=>v).ToArray();
            Assert.AreEqual(2,one.Paths.Count(v=>v.Kind==DraftKind.Opening));
            Assert.IsTrue(ox.Zip(ox.Skip(1),(a,b)=>(a,b)).All(g=>g.a<255&&g.b>1155||g.b-g.a<=s.StudSpacing+.1));
        }
        [TestMethod]
        public void InvalidEnumsAndActiveStockAreRejected()
        {
            var s=new DraftSettings{Mode=DraftMode.ConcealedSheets,SheetDirection=(SheetDirection)99};
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(Rect(4800,2400),null,Xp(),null,s));
            s.SheetDirection=SheetDirection.Parallel;s.SheetWidth=double.NaN;
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(Rect(4800,2400),null,Xp(),null,s));
        }
    }
}
