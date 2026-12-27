using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class DraftPlannerTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 Rect(double w,double h)=>new Boundary2(new[]{P(0,0),P(w,0),P(w,h),P(0,h)});
        private static DraftSettings Ceil()=>new DraftSettings{Mode=DraftMode.ConcealedSheets,
            SheetWidth=1200,SheetLength=2400,MaxXpGap=400,MinimumPiece=100,MinimumStagger=100,
            AllowCrossSeamsWithoutContinuousBacking=true,DrawDimensions=true,SheetDirection=SheetDirection.Parallel};
        private static List<Segment2> XP(double w,double h)
        {
            var list=new List<Segment2>();
            for(double x=0;x<=w+.1;x+=400)list.Add(new Segment2(P(x,0),P(x,h)));
            return list;
        }
        [TestMethod]
        public void OpeningSetbackDoorThreeWindowFourAndSharedOutputLayers()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=false,DrawDimensions=true};
            Assert.IsFalse(s.SelectWallOpenings);
            Assert.AreEqual(0,s.OpeningSetback,1e-9);
            var original=s.Fingerprint();
            s.SelectWallOpenings=true;s.OpeningSetback=15.9;
            Assert.AreNotEqual(original,s.Fingerprint());
            var door=new OpenRect(1500,0,2500,2100);
            var window=new OpenRect(3500,900,4500,2000);
            var plan=WallDraftPlanner.BuildElevation(6000,3000,new[]{door,window},s);
            var headers=plan.Paths.Where(x=>x.Kind==DraftKind.Opening&&x.MemberRole==DraftMemberRole.HorizontalTrack).ToArray();
            Assert.AreEqual(3,headers.Length);
            Assert.IsTrue(headers.Any(x=>Math.Abs(x.Points.Min(v=>v.X)-1484.1)<.001&&Math.Abs(x.Points.Min(v=>v.Y)-2115.9)<.001));
            Assert.IsTrue(headers.Any(x=>Math.Abs(x.Points.Min(v=>v.X)-3484.1)<.001&&Math.Abs(x.Points.Min(v=>v.Y)-2015.9)<.001));
            Assert.IsTrue(headers.Any(x=>Math.Abs(x.Points.Max(v=>v.Y)-884.1)<.001));
            Assert.IsTrue(headers.All(x=>x.OutputKind==DraftKind.Track&&s.Layer(x.OutputKind)==s.TrackLayer));
            Assert.IsTrue(plan.Paths.Where(x=>x.Kind==DraftKind.Opening&&x.MemberRole==DraftMemberRole.VerticalStud).All(x=>x.OutputKind==DraftKind.Stud&&s.Layer(x.OutputKind)==s.StudLayer));
            Assert.IsTrue(plan.Dimensions.Any(x=>Math.Abs(x.A.X-1500)<.001&&Math.Abs(x.B.X-2500)<.001));
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(6000,3000,new[]{new OpenRect(1500,10,2500,2100)},s));
        }

        [TestMethod]
        public void SelectedPolylineDoorOnFloorMakesNotchAndWindowRemainsFourSided()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,SelectWallOpenings=true,OpeningSetback=15.9,DrawSheets=false,DrawDimensions=false};
            var door=new Boundary2(new[]{P(1500,0),P(2500,0),P(2500,2100),P(1500,2100)});
            var window=new Boundary2(new[]{P(3500,900),P(4500,900),P(4500,2000),P(3500,2000)});
            var plan=WallDraftPlanner.BuildElevation(Rect(6000,3000),new[]{door,window},s);
            Assert.AreEqual(2,plan.OpeningCount);
            var tracks=plan.Paths.Where(x=>x.OutputKind==DraftKind.Track).ToArray();
            Assert.IsFalse(tracks.Any(x=>x.Points.Min(v=>v.Y)<.001&&x.Points.Min(v=>v.X)<2000&&x.Points.Max(v=>v.X)>2000));
            Assert.IsTrue(tracks.Any(x=>Math.Abs(x.Points.Min(v=>v.Y)-2115.9)<.001&&x.Points.Min(v=>v.X)<2000&&x.Points.Max(v=>v.X)>2000));
            Assert.IsTrue(tracks.Any(x=>Math.Abs(x.Points.Max(v=>v.Y)-884.1)<.001&&x.Points.Min(v=>v.X)<4000&&x.Points.Max(v=>v.X)>4000));
        }

        [TestMethod]
        public void UPlanOpeningSetbackOnlyFrameAndFinishedBoardEdgesStayFixed()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,SelectWallOpenings=true,OpeningSetback=15.9,DrawSheets=true,DrawDimensions=false};
            var path=new[]{P(0,0),P(0,2400),P(4800,2400),P(4800,0)};
            var plan=WallDraftPlanner.BuildPlan(path,s,new[]{new PlanOpening(1,1800,2800)});
            Assert.AreEqual(1,plan.OpeningCount);
            Assert.IsTrue(plan.Paths.Where(x=>x.Kind==DraftKind.Opening).All(x=>x.OutputKind==DraftKind.Stud));
            Assert.IsTrue(plan.Paths.Where(x=>x.Kind==DraftKind.Track).SelectMany(x=>x.Points).Any(v=>Math.Abs(v.X-1784.1)<.001));
            Assert.IsTrue(plan.Paths.Where(x=>x.Kind==DraftKind.SheetA||x.Kind==DraftKind.SheetB).SelectMany(x=>x.Points).Any(v=>Math.Abs(v.X-1800)<.001));
            Assert.IsTrue(plan.Paths.Where(x=>x.Kind==DraftKind.SheetA||x.Kind==DraftKind.SheetB).SelectMany(x=>x.Points).Any(v=>Math.Abs(v.X-2800)<.001));
        }

        [TestMethod]
        public void WallPlanOpeningSymbolsAreDashedAcrossFinishedWidthAndNotFrame()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,SelectWallOpenings=true,OpeningSetback=15.9,DrawSheets=true,DrawDimensions=false};
            var path=new[]{P(0,0),P(0,2400),P(4800,2400),P(4800,0)};
            var plan=WallDraftPlanner.BuildPlan(path,s,new[]{new PlanOpening(1,1800,2800)});
            var marks=plan.Paths.Where(x=>x.Kind==DraftKind.OpeningSymbol).ToArray();
            Assert.AreEqual(20,marks.Length);
            Assert.IsTrue(marks.All(x=>!x.Closed&&x.Points.Count==2&&x.MemberRole==DraftMemberRole.None&&x.OutputKind==DraftKind.OpeningSymbol));
            foreach(var group in marks.GroupBy(x=>x.Points[0].Y))
            {
                var face=group.ToArray();
                Assert.AreEqual(10,face.Length);
                Assert.AreEqual(50.7,Math.Abs(group.Key-2400),1e-6);
                Assert.AreEqual(1800,face[0].Points[0].X,1e-6);
                Assert.AreEqual(2800,face.Last().Points[1].X,1e-6);
                Assert.IsTrue(face.Zip(face.Skip(1),(a,b)=>b.Points[0].X-a.Points[1].X).All(gap=>gap>0));
            }
            Assert.AreEqual(0,plan.SheetCount);
            Assert.IsFalse(WallDraftPlanner.BuildPlan(path,s).Paths.Any(x=>x.Kind==DraftKind.OpeningSymbol));
            var vertical=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(0,4000)},s,new[]{new PlanOpening(0,1400,2400)});
            var v=vertical.Paths.Where(x=>x.Kind==DraftKind.OpeningSymbol).ToArray();
            Assert.AreEqual(1400,v[0].Points[0].Y,1e-6);
            Assert.AreEqual(2400,v.Last().Points[1].Y,1e-6);
            Assert.IsTrue(v.All(x=>x.Points.All(p=>Math.Abs(Math.Abs(p.X)-50.7)<1e-6)));
        }

        [TestMethod]
        public void WallPlanDimensionsMeasureActualStudCentersAndSkipOpening()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,SelectWallOpenings=true,OpeningSetback=15.9,DrawDimensions=true,DoubleJamb=true};
            var plan=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s,new[]{new PlanOpening(0,1800,2800)});
            var studs=plan.Paths.Where(x=>x.OutputKind==DraftKind.Stud)
                .Select(x=>(x.Points.Min(v=>v.X)+x.Points.Max(v=>v.X))/2).OrderBy(x=>x).ToArray();
            CollectionAssert.Contains(studs.Select(x=>Math.Round(x,3)).ToArray(),610.0);
            CollectionAssert.Contains(studs.Select(x=>Math.Round(x,3)).ToArray(),1220.0);
            CollectionAssert.Contains(studs.Select(x=>Math.Round(x,3)).ToArray(),3050.0);
            var stations=new[]{0.0}.Concat(studs.Skip(1)).ToArray();
            var expected=stations.Zip(stations.Skip(1),(a,b)=>(a,b)).Where(x=>!(x.a<1800&&x.b>2800)).ToArray();
            Assert.AreEqual(expected.Length,plan.Dimensions.Count);
            for(int i=0;i<expected.Length;i++)
            {
                var dim=plan.Dimensions[i];
                Assert.AreEqual(expected[i].a,dim.A.X,1e-6);
                Assert.AreEqual(expected[i].b,dim.B.X,1e-6);
                Assert.AreEqual(0,dim.A.Y,1e-6);Assert.AreEqual(0,dim.B.Y,1e-6);
                Assert.IsTrue(dim.B.X-dim.A.X<=610+.001);
            }
            Assert.AreEqual(0,plan.Dimensions[0].A.X,1e-6);
            Assert.AreEqual(610,plan.Dimensions[0].B.X,1e-6);
            Assert.IsTrue(plan.Dimensions.Any(x=>Math.Abs(x.B.X-x.A.X-610)<.001));
            Assert.IsTrue(plan.Dimensions.Any(x=>Math.Abs(x.B.X-x.A.X-35)<.001));
            var v=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(0,4000)},s);
            Assert.IsTrue(v.Dimensions.Count>1&&v.Dimensions.All(x=>Math.Abs(x.A.X)<1e-6&&Math.Abs(x.B.X)<1e-6));
            s.DrawDimensions=false;
            Assert.AreEqual(0,WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s).Dimensions.Count);
            s.DrawDimensions=true;s.DrawStuds=false;
            Assert.AreEqual(0,WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s).Dimensions.Count);
        }

        [TestMethod]
        public void ContinuousWallGridAcrossDoorAndReturnBoardThickness()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,SelectWallOpenings=true,OpeningSetback=15.9,DrawDimensions=false,DrawSheets=true};
            var plan=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s,new[]{new PlanOpening(0,1800,2800)});
            var returns=plan.Paths.Where(x=>x.Kind==DraftKind.SheetReturn).ToArray();
            Assert.AreEqual(4,returns.Length);
            foreach(var x in new[]{1784.1,1800.0,2800.0,2815.9})
                Assert.IsTrue(returns.Any(path=>path.Points.All(p=>Math.Abs(p.X-x)<.001)));
            Assert.IsTrue(returns.Where(path=>Math.Abs(path.Points[0].X-1800)<.001||Math.Abs(path.Points[0].X-2800)<.001)
                .All(path=>Math.Abs(path.Points[0].DistanceTo(path.Points[1])-101.4)<.001));
            Assert.AreEqual(0,plan.SheetCount);
            Assert.AreEqual("HNL_VACH_TAM_HOI",s.Layer(DraftKind.SheetReturn));
            Assert.AreEqual(DraftColorPalette.DefaultAci(DraftKind.SheetA),DraftColorPalette.DefaultAci(DraftKind.SheetReturn));
            s.Mode=DraftMode.WallElevation;s.DrawSheets=false;
            var elev=WallDraftPlanner.BuildElevation(6000,3000,new[]{new OpenRect(1500,0,2500,2100)},s);
            var ordinary=elev.Paths.Where(x=>x.Kind==DraftKind.Stud).ToArray();
            foreach(var x in new[]{610.0,1220.0,1830.0,2440.0,3050.0})
                Assert.IsTrue(ordinary.Any(p=>Math.Abs((p.Points.Min(v=>v.X)+p.Points.Max(v=>v.X))/2-x)<.001));
            foreach(var x in new[]{1830.0,2440.0})
                Assert.IsTrue(ordinary.Where(p=>Math.Abs((p.Points.Min(v=>v.X)+p.Points.Max(v=>v.X))/2-x)<.001)
                    .All(p=>p.Points.Min(v=>v.Y)>2100));
            Assert.AreEqual(2,elev.Paths.Count(p=>p.Kind==DraftKind.Opening&&p.MemberRole==DraftMemberRole.VerticalStud));
            Assert.AreEqual(1,elev.Paths.Count(p=>p.Kind==DraftKind.Opening&&p.MemberRole==DraftMemberRole.HorizontalTrack));
            var door=new Boundary2(new[]{P(1500,0),P(2500,0),P(2500,2100),P(1500,2100)});
            var selected=WallDraftPlanner.BuildElevation(Rect(6000,3000),new[]{door},s);
            Assert.AreEqual(elev.StudCount,selected.StudCount);
            Assert.AreEqual(elev.TrackCount,selected.TrackCount);
            Assert.AreEqual(1,selected.Paths.Count(p=>p.Kind==DraftKind.Opening&&p.MemberRole==DraftMemberRole.HorizontalTrack));
            Assert.IsTrue(selected.Paths.Where(p=>p.OutputKind==DraftKind.Stud).Any(p=>Math.Abs((p.Points.Min(v=>v.X)+p.Points.Max(v=>v.X))/2-1830)<.001&&p.Points.Min(v=>v.Y)>2100));
        }

        [TestMethod]
        public void SingleDoorJambDefaultWebFacesOpeningAndRightEndIsContained()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,SelectWallOpenings=true,OpeningSetback=15.9,DrawSheets=true,DrawDimensions=false};
            Assert.IsFalse(s.DoubleJamb);
            foreach(var flip in new[]{false,true})
            {
                s.FlipProfile=flip;
                var u=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(0,2400),P(4800,2400),P(4800,0)},s,new[]{new PlanOpening(1,1800,2800)});
                var jambs=u.Paths.Where(p=>p.Kind==DraftKind.Opening).ToArray();
                Assert.AreEqual(2,jambs.Length);
                bool HasWeb(DraftPath path,double x)=>Enumerable.Range(0,path.Points.Count).Any(i=>
                    Math.Abs(path.Points[i].X-x)<.001&&Math.Abs(path.Points[(i+1)%path.Points.Count].X-x)<.001&&
                    Math.Abs(path.Points[i].Y-path.Points[(i+1)%path.Points.Count].Y)>=s.StudWidth-.001);
                Assert.IsTrue(jambs.Any(p=>HasWeb(p,1784.1)));
                Assert.IsTrue(jambs.Any(p=>HasWeb(p,2815.9)));
                var right=u.Paths.Where(p=>p.OutputKind==DraftKind.Stud&&p.Points.Min(v=>v.X)>4760).ToArray();
                Assert.IsTrue(right.Length>1);
                Assert.IsTrue(right.SelectMany(p=>p.Points).All(v=>v.X>=4762-.001&&v.X<=4838+.001&&v.Y>=-.001&&v.Y<=2400+.001));
                Assert.AreEqual(0,right.SelectMany(p=>p.Points).Min(v=>v.Y),1e-6);
                Assert.IsTrue(u.Paths.Where(p=>p.Kind==DraftKind.SheetA||p.Kind==DraftKind.SheetB).SelectMany(p=>p.Points).Any(v=>Math.Abs(v.Y)<.001&&v.X>4800));
            }
            s.DoubleJamb=true;
            var doubled=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s,new[]{new PlanOpening(0,1800,2800)});
            Assert.AreEqual(4,doubled.Paths.Count(p=>p.Kind==DraftKind.Opening));
        }

        [TestMethod]
        public void DynamicBoardIsOptInOnlyForExactRectanglesAndDoesNotAlterLayerIdentity()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=true,DrawDimensions=false};
            var a=new DraftPath(new[]{P(0,0),P(1220,0),P(1220,2440),P(0,2440)},true,DraftKind.SheetA,1);
            var b=new DraftPath(a.Points,true,DraftKind.SheetB,2);
            var cut=new DraftPath(new[]{P(0,0),P(1220,0),P(1220,1000),P(600,1000),P(600,2440),P(0,2440)},true,DraftKind.SheetA);
            var diagonal=new DraftPath(new[]{P(0,0),P(1220,2440),P(1220,0),P(0,2440)},true,DraftKind.SheetA);
            Assert.IsTrue(a.IsBoardRectangle&&b.IsBoardRectangle);
            Assert.IsFalse(cut.IsBoardRectangle||diagonal.IsBoardRectangle);
            Assert.AreEqual(DraftMemberRole.None,s.DynamicRole(a));
            var before=s.Fingerprint();s.UseDynamicSheetBlock=true;
            Assert.AreNotEqual(before,s.Fingerprint());
            Assert.AreEqual(DraftMemberRole.SheetRectangle,s.DynamicRole(a));
            Assert.AreEqual(DraftMemberRole.SheetRectangle,s.DynamicRole(b));
            Assert.AreEqual("HNL_VACH_TAM_A_L02",s.Layer(a.OutputKind,a.LayerIndex));
            Assert.AreEqual("HNL_VACH_TAM_B_L03",s.Layer(b.OutputKind,b.LayerIndex));
            Assert.AreEqual(DraftMemberRole.None,s.DynamicRole(cut));
            Assert.AreEqual(DraftMemberRole.None,s.DynamicRole(diagonal));
            s.DrawSheets=false;Assert.AreEqual(DraftMemberRole.None,s.DynamicRole(a));
            s.DrawSheets=true;s.Mode=DraftMode.WallPlan;Assert.AreEqual(DraftMemberRole.None,s.DynamicRole(a));
        }

        [TestMethod]
        public void AutoStudDirectionUsesOneCompleteValidatedCandidate()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,DrawDimensions=true,SelectWallOpenings=true,OpeningSetback=15.9,DrawSheets=true};
            var line=new[]{P(0,0),P(5000,0)};
            var opening=new[]{new PlanOpening(0,1400,2400)};
            var start=WallDraftPlanner.BuildPlan(line,s,opening);
            s.Reverse=true;var end=WallDraftPlanner.BuildPlan(line,s,opening);
            Assert.IsFalse(start.ResolvedStudReverse);Assert.IsTrue(end.ResolvedStudReverse);
            s.AutoStudDirection=true;var fingerprint=s.Fingerprint();
            var auto=WallDraftPlanner.BuildPlan(line,s,opening);
            var chosen=auto.ResolvedStudReverse?end:start;
            Assert.AreEqual(fingerprint,s.Fingerprint());
            Assert.IsTrue(auto.StudCount<=Math.Min(start.StudCount,end.StudCount));
            string Signature(DraftPlan p)=>string.Join("|",p.Paths.Select(v=>v.Kind+":"+string.Join(";",v.Points.Select(q=>q.X.ToString("R")+","+q.Y.ToString("R")))));
            Assert.AreEqual(Signature(chosen),Signature(auto));
            Assert.AreEqual(chosen.Dimensions.Count,auto.Dimensions.Count);
            Assert.IsTrue(auto.Notes.Any(x=>x.Contains("Hướng rải C tự động")));
            Assert.AreEqual(2,auto.Paths.Count(p=>p.Kind==DraftKind.Opening));
            Assert.IsTrue(auto.Paths.Where(p=>p.OutputKind==DraftKind.Stud)
                .SelectMany(p=>p.Points).All(p=>p.X<=1400+.1||p.X>=2400-.1));
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(new[]{P(0,0),P(0,0)},s));
        }

        [TestMethod]
        public void AutoStudDirectionComparesActualBoardStockAndKeepsManualChoice()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=true,DrawDimensions=false,
                AllowCrossSeamsWithoutContinuousBacking=true,SheetDirection=SheetDirection.Mixed};
            var a=WallDraftPlanner.BuildElevation(6100,2800,null,s);
            s.Reverse=true;var b=WallDraftPlanner.BuildElevation(6100,2800,null,s);
            Assert.IsTrue(b.ResolvedStudReverse);
            s.AutoStudDirection=true;
            var chosen=WallDraftPlanner.BuildElevation(6100,2800,null,s);
            Assert.AreEqual(Math.Min(a.OriginalSheets,b.OriginalSheets),chosen.OriginalSheets);
            Assert.AreEqual(2*6100*2800.0,chosen.CoveredArea,.01);
            var expected=chosen.ResolvedStudReverse?b:a;
            Assert.AreEqual(expected.StudCount,chosen.StudCount);
            Assert.AreEqual(expected.SheetCount,chosen.SheetCount);
            Assert.AreEqual(expected.ScrapArea,chosen.ScrapArea,.01);
        }

        [TestMethod]
        public void DualFramePlanHasOnlyTwoExternalBoardFacesAndIndependentRows()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,FrameRows=2,FrameGap=20,RowAlignment=DoubleWallAlignment.Staggered,
                DrawSheets=true,DrawDimensions=true,SelectWallOpenings=true,OpeningSetback=15.9};
            var openings=new[]{new PlanOpening(0,1800,2800)};
            var plan=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s,openings);
            Assert.AreEqual(1,plan.OpeningCount);
            var fa=plan.Paths.Where(p=>p.Kind==DraftKind.SheetA).ToArray();
            var fb=plan.Paths.Where(p=>p.Kind==DraftKind.SheetB).ToArray();
            Assert.AreEqual(2,fa.Length);Assert.AreEqual(2,fb.Length);
            Assert.IsTrue(fa.All(p=>p.FrameRow==1&&p.Points.All(v=>Math.Abs(v.Y-98.7)<.001)));
            Assert.IsTrue(fb.All(p=>p.FrameRow==2&&p.Points.All(v=>Math.Abs(v.Y+98.7)<.001)));
            // Among longitudinal board runs there is no centre skin.
            Assert.IsFalse(plan.Paths.Where(p=>p.Kind==DraftKind.SheetA||p.Kind==DraftKind.SheetB)
                .SelectMany(p=>p.Points).Any(v=>Math.Abs(v.Y)<86-.001));
            foreach(var row in new[]{1,2})
            {
                var cs=plan.Paths.Where(p=>p.FrameRow==row&&p.OutputKind==DraftKind.Stud).ToArray();
                Assert.AreEqual(2,cs.Count(p=>p.Kind==DraftKind.Opening));
                Assert.IsTrue(cs.SelectMany(p=>p.Points).All(v=>row==1?v.Y>=10-.001&&v.Y<=86+.001:v.Y<=-10+.001&&v.Y>=-86-.001));
                Assert.IsFalse(cs.SelectMany(p=>p.Points).Any(v=>v.X>1784.1+.001&&v.X<2815.9-.001));
                var centers=cs.Select(p=>(p.Points.Min(v=>v.X)+p.Points.Max(v=>v.X))/2).ToArray();
                Assert.IsTrue(centers.Any(x=>Math.Abs(x-(row==1?610:305))<.001));
            }
            Assert.AreEqual("HNL_VACH_C_H1",s.Layer(DraftKind.Stud,0,1));
            Assert.AreEqual("HNL_VACH_C_H2",s.Layer(DraftKind.Stud,0,2));
            Assert.AreEqual("HNL_VACH_TAM_A_L01",s.Layer(DraftKind.SheetA,0,1));
            Assert.AreEqual("HNL_VACH_TAM_B_L01",s.Layer(DraftKind.SheetB,0,2));
            Assert.IsTrue(plan.Dimensions.Any(d=>d.FrameRow==1&&d.Offset.Y>86));
            Assert.IsTrue(plan.Dimensions.Any(d=>d.FrameRow==2&&d.Offset.Y< -86));
            Assert.AreEqual(20,plan.Paths.Count(p=>p.Kind==DraftKind.OpeningSymbol));
            Assert.AreEqual(0,plan.SheetCount);
            s.Row2Same=false;s.Row2StudWidth=s.Row2TrackWidth=64;s.RowAlignment=DoubleWallAlignment.Aligned;
            var asymmetric=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s,openings);
            Assert.IsTrue(asymmetric.Paths.Where(p=>p.Kind==DraftKind.SheetA||p.Kind==DraftKind.SheetB)
                .SelectMany(p=>p.Points).All(v=>Math.Abs(Math.Abs(v.Y)-92.7)<.001));
            s.Row2StudSpacing=400;
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s,openings));
            s.RowAlignment=DoubleWallAlignment.Custom;s.Row2Offset=200;
            Assert.IsTrue(WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s,openings).StudCount>0);
        }

        [TestMethod]
        public void DualFrameUAndElevationDoorKeepSingleJambsAndOnePhysicalOpening()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,FrameRows=2,FrameGap=20,RowAlignment=DoubleWallAlignment.Aligned,
                DrawSheets=true,DrawDimensions=false,SelectWallOpenings=true,OpeningSetback=15.9};
            var u=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(0,2400),P(4800,2400),P(4800,0)},s,new[]{new PlanOpening(1,1800,2800)});
            Assert.AreEqual(1,u.OpeningCount);
            Assert.IsTrue(u.Paths.Where(p=>p.Kind==DraftKind.SheetA).All(p=>p.FrameRow==1));
            Assert.IsTrue(u.Paths.Where(p=>p.Kind==DraftKind.SheetB).All(p=>p.FrameRow==2));
            Assert.IsTrue(u.Paths.Where(p=>p.Kind==DraftKind.OpeningSymbol).SelectMany(p=>p.Points)
                .All(v=>Math.Abs(Math.Abs(v.Y-2400)-98.7)<.001));
            s.Mode=DraftMode.WallElevation;s.DrawSheets=false;s.ElevationViewGap=500;
            var door=new Boundary2(new[]{P(1800,0),P(2800,0),P(2800,2100),P(1800,2100)});
            var elev=WallDraftPlanner.BuildElevation(Rect(4800,3000),new[]{door},s);
            Assert.AreEqual(1,elev.OpeningCount);
            foreach(var id in new[]{1,2})
            {
                Assert.AreEqual(2,elev.Paths.Count(p=>p.FrameRow==id&&p.Kind==DraftKind.Opening&&p.MemberRole==DraftMemberRole.VerticalStud));
                Assert.AreEqual(1,elev.Paths.Count(p=>p.FrameRow==id&&p.Kind==DraftKind.Opening&&p.MemberRole==DraftMemberRole.HorizontalTrack));
            }
            Assert.IsTrue(elev.Paths.Where(p=>p.FrameRow==2).SelectMany(v=>v.Points).All(p=>p.X>=5300-.001));
            s.DrawSheets=true;s.AllowCrossSeamsWithoutContinuousBacking=true;s.SheetDirection=SheetDirection.Mixed;
            var sheets=WallDraftPlanner.BuildElevation(6100,2440,null,s);
            Assert.AreEqual(2*6100*2440.0,sheets.CoveredArea,.01);
            Assert.IsTrue(sheets.Paths.Where(p=>p.Kind==DraftKind.SheetA).All(p=>p.FrameRow==1));
            Assert.IsTrue(sheets.Paths.Where(p=>p.Kind==DraftKind.SheetB).All(p=>p.FrameRow==2));
        }

        [TestMethod]
        public void DualFrameElevationGapReservesDimensionClearance()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,FrameRows=2,ElevationViewGap=100,DrawDimensions=true};
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(4800,3000,null,s));
            s.DrawDimensions=false;
            var compact=WallDraftPlanner.BuildElevation(4800,3000,null,s);
            Assert.IsTrue(compact.Paths.Where(p=>p.FrameRow==2).SelectMany(p=>p.Points).All(v=>v.X>=4900-.001));
            Assert.AreEqual(0,compact.Dimensions.Count);
            s.DrawDimensions=true;s.ElevationViewGap=200;
            var spaced=WallDraftPlanner.BuildElevation(4800,3000,null,s);
            Assert.IsTrue(spaced.Dimensions.Where(d=>d.FrameRow==2).All(d=>d.Offset.X>=4850-.001));
            Assert.IsTrue(spaced.Dimensions.Any(d=>d.FrameRow==2));
            s.FrameRows=1;s.ElevationViewGap=100;
            Assert.IsTrue(WallDraftPlanner.BuildElevation(4800,3000,null,s).Dimensions.Count>0);
        }

        [TestMethod]
        public void DualFrameLayeredPlanLeavesCavityAndSupportsOneOutsideFace()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,FrameRows=2,FrameGap=20,
                Row2Same=false,Row2StudWidth=64,Row2TrackWidth=64,RowAlignment=DoubleWallAlignment.Custom,
                Row2StudSpacing=400,Row2Offset=200,DrawSheets=true,FaceA=new[]{15.9,15.9,15.9},FaceB=new[]{12.7}};
            var p=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s);
            CollectionAssert.AreEqual(new[]{95.9,111.8,127.7},p.Paths.Where(x=>x.Kind==DraftKind.SheetA)
                .Select(x=>Math.Round(x.Points[0].Y,1)).OrderBy(x=>x).ToArray());
            Assert.IsTrue(p.Paths.Where(x=>x.Kind==DraftKind.SheetB).All(x=>x.FrameRow==2&&x.Points.All(v=>Math.Abs(v.Y+92.7)<.001)));
            s.FaceB=Array.Empty<double>();
            p=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s);
            Assert.AreEqual(3,p.Paths.Count(x=>x.Kind==DraftKind.SheetA));
            Assert.IsFalse(p.Paths.Any(x=>x.Kind==DraftKind.SheetB));
            Assert.IsTrue(p.Paths.Any(x=>x.FrameRow==2&&x.OutputKind==DraftKind.Stud));
            s.DrawStuds=false;s.DrawTracks=false;
            p=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s);
            Assert.AreEqual(3,p.Paths.Count);
            Assert.AreEqual(0,p.StudCount);
            Assert.AreEqual(0,p.TrackCount);
            Assert.AreEqual(0,p.Dimensions.Count);
        }

        [TestMethod]
        public void DefaultWallStudPitch610DoesNotChangeCeilingXp()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=false,DrawDimensions=false};
            Assert.AreEqual(610,s.StudSpacing,1e-9);
            Assert.AreEqual(1220.0/3,s.MaxXpGap,1e-9);
            var plan=WallDraftPlanner.BuildElevation(6100,2800,null,s);
            var centers=plan.Paths.Where(p=>p.Kind==DraftKind.Stud)
                .Select(p=>(p.Points.Min(v=>v.X)+p.Points.Max(v=>v.X))/2).OrderBy(x=>x).ToArray();
            var gaps=centers.Skip(1).Select((x,i)=>x-centers[i]).ToArray();
            Assert.IsTrue(gaps.Length>2&&gaps.All(x=>x<=610+.001)&&gaps.Any(x=>Math.Abs(x-610)<.001));
            s.StudSpacing=1220.0/3;
            Assert.IsTrue(WallDraftPlanner.BuildElevation(6100,2800,null,s).StudCount>plan.StudCount);
        }
        [TestMethod]
        public void WallDynamicBlockRoleAndIndependentFingerprint()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,StudSpacing=400,DrawSheets=false,DrawDimensions=false};
            var original=s.Fingerprint();
            s.UseDynamicStudBlock=true;
            Assert.AreNotEqual(original,s.Fingerprint());
            Assert.IsTrue(s.UsesDynamicBlock(DraftMemberRole.VerticalStud));
            Assert.IsFalse(s.UsesDynamicBlock(DraftMemberRole.HorizontalTrack));
            var plan=WallDraftPlanner.BuildElevation(4800,3000,new[]{new OpenRect(1200,0,2400,2100)},s);
            Assert.IsTrue(plan.Paths.Where(p=>p.Kind==DraftKind.Opening).Any(p=>p.MemberRole==DraftMemberRole.VerticalStud));
            Assert.IsTrue(plan.Paths.Where(p=>p.Kind==DraftKind.Opening).Any(p=>p.MemberRole==DraftMemberRole.HorizontalTrack));
            Assert.IsTrue(plan.Paths.All(p=>p.MemberRole!=DraftMemberRole.None));
            s.UseDynamicStudBlock=false;s.UseDynamicTrackBlock=true;
            Assert.IsFalse(s.UsesDynamicBlock(DraftMemberRole.VerticalStud));
            Assert.IsTrue(s.UsesDynamicBlock(DraftMemberRole.HorizontalTrack));
            s.DrawTracks=false;
            Assert.IsFalse(s.UsesDynamicBlock(DraftMemberRole.HorizontalTrack));
            s.DrawTracks=true;s.Mode=DraftMode.WallPlan;
            Assert.IsFalse(s.UsesDynamicBlock(DraftMemberRole.HorizontalTrack));
            Assert.IsTrue(WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},s).Paths.All(p=>p.MemberRole==DraftMemberRole.None));
        }
        [TestMethod]
        public void WallElevationPolylineClipsLNotchAndWindow()
        {
            var boundary=new Boundary2(new[]{P(0,0),P(4800,0),P(4800,1800),P(3600,1800),P(3600,3000),P(0,3000)});
            var window=new Boundary2(new[]{P(1200,900),P(2400,900),P(2400,2100),P(1200,2100)});
            var s=new DraftSettings{Mode=DraftMode.WallElevation,StudSpacing=400,DrawSheets=false,DrawDimensions=false};
            var plan=WallDraftPlanner.BuildElevation(boundary,new[]{window},s);
            Assert.IsTrue(plan.StudCount>0 && plan.TrackCount>0);
            foreach(var path in plan.Paths)
            {
                var loX=path.Points.Min(v=>v.X);var hiX=path.Points.Max(v=>v.X);
                var loY=path.Points.Min(v=>v.Y);var hiY=path.Points.Max(v=>v.Y);
                Assert.IsTrue(hiX<=3600+.1||hiY<=1800+.1,"Never enters notch");
                Assert.IsTrue(hiX<=1200+.1||loX>=2400-.1||hiY<=900+.1||loY>=2100-.1,"Never crosses window");
            }
            // A true window header and sill remain despite splitting the studs.
            Assert.IsTrue(plan.Paths.Any(p=>p.Kind==DraftKind.Track&&p.Points.Min(v=>v.Y)==2100));
            Assert.IsTrue(plan.Paths.Any(p=>p.Kind==DraftKind.Track&&p.Points.Max(v=>v.Y)==900));
        }
        [TestMethod]
        public void WallElevationPolylineDoorNotchDoesNotDrawBottomTrackAcrossDoor()
        {
            var boundary=new Boundary2(new[]{P(0,0),P(1200,0),P(1200,2100),P(2400,2100),P(2400,0),P(4800,0),P(4800,3000),P(0,3000)});
            var s=new DraftSettings{Mode=DraftMode.WallElevation,StudSpacing=400,DrawSheets=false,DrawDimensions=false};
            var plan=WallDraftPlanner.BuildElevation(boundary,null,s);
            Assert.IsFalse(plan.Paths.Any(p=>p.Points.Min(v=>v.X)<2400-.1&&p.Points.Max(v=>v.X)>1200+.1&&p.Points.Min(v=>v.Y)<2100-.1));
            s.DrawStuds=false;
            var tracks=WallDraftPlanner.BuildElevation(boundary,null,s);
            Assert.AreEqual(0,tracks.StudCount);
            Assert.IsTrue(tracks.Paths.All(p=>p.Kind==DraftKind.Track));
        }
        [TestMethod]
        public void WallElevationRejectsSlopedOrInvalidHoleUntilExactClippingAvailable()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=false};
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(
                new Boundary2(new[]{P(0,0),P(4800,0),P(4000,3000),P(0,3000)}),null,s));
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(Rect(4800,3000),
                new[]{new Boundary2(new[]{P(4600,900),P(5000,900),P(5000,2100),P(4600,2100)})},s));
        }
        [TestMethod]
        public void RectangleFourOriginalSheetsAndExactArea()
        {
            var p=SheetDraftPlanner.BuildCeiling(Rect(4800,2400),null,XP(4800,2400),null,Ceil());
            Assert.AreEqual(4,p.OriginalSheets);
            Assert.AreEqual(4800*2400.0,p.CoveredArea,.01);
            Assert.AreEqual(p.PurchasedArea,p.CoveredArea,.01);
        }
        [TestMethod]
        public void LShapeClipsAndDoesNotCountMissingQuarter()
        {
            var b=new Boundary2(new[]{P(0,0),P(4800,0),P(4800,1200),P(3600,1200),P(3600,2400),P(0,2400)});
            var xp=XP(4800,2400).Select(s=> s.A.X>3600?new Segment2(s.A,P(s.A.X,1200)):s).ToList();
            var p=SheetDraftPlanner.BuildCeiling(b,null,xp,null,Ceil());
            Assert.AreEqual(4800*2400.0-1200*1200.0,p.CoveredArea,.01);
            Assert.IsTrue(p.Paths.SelectMany(x=>x.Points).All(v=>v.X<=3600+.01||v.Y<=1200+.01));
            Assert.IsTrue(p.OriginalSheets>=4);
        }
        [TestMethod]
        public void UShapeAndHoleArea()
        {
            var b=new Boundary2(new[]{P(0,0),P(4800,0),P(4800,3600),P(3600,3600),
                P(3600,2400),P(1200,2400),P(1200,3600),P(0,3600)});
            var hole=new Boundary2(new[]{P(1600,800),P(2000,800),P(2000,1200),P(1600,1200)});
            var xp=XP(4800,3600).Select(s=>s.A.X>1200&&s.A.X<3600?new Segment2(s.A,P(s.A.X,2400)):s).ToList();
            var p=SheetDraftPlanner.BuildCeiling(b,new[]{hole},xp,null,Ceil());
            Assert.AreEqual(4800*3600.0-2400*1200.0-400*400.0,p.CoveredArea,.01);
            Assert.IsTrue(p.Paths.SelectMany(t=>t.Points).All(q=>!(q.X>1200+.1&&q.X<3600-.1&&q.Y>2400+.1)));
        }
        [TestMethod]
        public void Agreed1220SheetLShapeSixStockBoards()
        {
            var s=Ceil();s.SheetWidth=1220;s.SheetLength=2440;s.MaxXpGap=1220.0/3;s.SheetDirection=SheetDirection.Mixed;
            var b=new Boundary2(new[]{P(0,0),P(4880,0),P(4880,2440),P(3660,2440),P(3660,3660),P(0,3660)});
            var xp=Enumerable.Range(0,13).Select(i=>{var x=i*1220.0/3;return new Segment2(P(x,0),P(x,x>3660+.001?2440:3660));}).ToArray();
            var p=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            Assert.AreEqual(6,p.OriginalSheets);
            Assert.AreEqual(4880*3660.0-1220*1220.0,p.CoveredArea,.01);
            Assert.AreEqual(1.4884e6,p.ReusableRemainder,.1);
        }
        [TestMethod]
        public void SourceSupportGapBlocksWithoutFabricatingXp()
        {
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(Rect(4800,2400),null,
                new[]{new Segment2(P(400,0),P(400,2400))},null,Ceil()));
        }
        [TestMethod]
        public void CeilingDraftWarnsOnlyAboutActualUnverifiedCrossSeamsAndRequiresExplicitCreate()
        {
            var settings=Ceil();
            var xp=XP(1200,4800);
            var noCross=SheetDraftPlanner.BuildCeiling(Rect(1200,2400),null,XP(1200,2400),null,settings);
            Assert.IsFalse(noCross.HasUnverifiedCrossSeams,"No interior transverse seam");
            var unbacked=SheetDraftPlanner.BuildCeiling(Rect(1200,4800),null,xp,null,settings);
            var partial=SheetDraftPlanner.BuildCeiling(Rect(1200,4800),null,xp,new[]{new Segment2(P(0,2400),P(600,2400))},settings);
            var supported=SheetDraftPlanner.BuildCeiling(Rect(1200,4800),null,xp,new[]{new Segment2(P(0,2400),P(1200,2400))},settings);
            foreach(var plan in new[]{unbacked,partial,supported})
            {
                Assert.AreEqual(1200*4800.0,plan.CoveredArea,.01);
                Assert.AreEqual(2,plan.OriginalSheets);
                Assert.IsTrue(plan.Paths.All(path=>path.Kind==DraftKind.SheetCeiling),"Never creates structural members");
            }
            Assert.IsTrue(unbacked.HasUnverifiedCrossSeams);
            Assert.IsTrue(partial.HasUnverifiedCrossSeams,"Partial backing does not certify seam");
            Assert.IsFalse(supported.HasUnverifiedCrossSeams,"Full actual backing of chosen seam");
            Assert.IsTrue(unbacked.Notes.Any(n=>n.Contains("Mối nối ngang chưa xác minh")));
            Assert.IsFalse(supported.Notes.Any(n=>n.Contains("Mối nối ngang chưa xác minh")));
            Assert.IsFalse(DraftCreateApproval.Confirm(settings,unbacked,warning=>{Assert.IsTrue(warning);return false;}));
            Assert.IsTrue(DraftCreateApproval.Confirm(settings,unbacked,warning=>warning));
            Assert.IsTrue(DraftCreateApproval.Confirm(settings,supported,warning=>!warning));
            Assert.IsFalse(DraftCreateApproval.Confirm(settings,supported,null),"Even verified geometry requires explicit one-time approval");
        }
        [TestMethod]
        public void ExplicitStrictPlannerStillBlocksUnsupportedCrossSeam()
        {
            var s=Ceil();s.AllowCrossSeamsWithoutContinuousBacking=false;
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(Rect(4800,4000),null,XP(4800,4000),null,s));
        }
        [TestMethod]
        public void ObliqueOrSelfIntersectingBoundaryBlocked()
        {
            var b=new Boundary2(new[]{P(0,0),P(4800,0),P(4700,2400),P(0,2400)});
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(b,null,XP(4800,2400),null,Ceil()));
        }
        [TestMethod]
        public void PlannerSelectsFeasibleCandidateWithoutClaimingGlobalOptimum()
        {
            var s=Ceil();s.SheetDirection=SheetDirection.Mixed;
            var p=SheetDraftPlanner.BuildCeiling(Rect(4800,2400),null,XP(4800,2400),null,s);
            Assert.AreEqual(3,p.Candidates.Count);
            Assert.AreEqual(1,p.Candidates.Count(x=>x.Selected));
            Assert.AreEqual(p.Candidates.Where(x=>x.Error==null).Min(x=>x.OriginalSheets),p.OriginalSheets);
            Assert.IsTrue(p.ScrapArea>=0 && p.ReusableRemainder<=p.PurchasedArea-p.CoveredArea+.1);
        }
        [TestMethod]
        public void WallStraightLAndOpeningFootprints()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,DrawSheets=true,StudSpacing=400};
            var p=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(6000,0),P(6000,1800)},s,
                new[]{new PlanOpening(0,1600,2500)});
            Assert.AreEqual(1,p.OpeningCount);
            Assert.IsTrue(p.StudCount>0);
            Assert.IsTrue(p.Paths.Where(x=>x.Kind==DraftKind.Stud||x.Kind==DraftKind.Opening)
                .SelectMany(x=>x.Points).All(v=>v.X<=1600+.1||v.X>=2500-.1));
        }
        [TestMethod]
        public void WallDoorBreaksFloorTrackAndWindowKeepsIt()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,StudSpacing=400};
            var p=WallDraftPlanner.BuildElevation(6000,2800,new[]{new OpenRect(1200,0,2100,2100),new OpenRect(3600,900,4800,2100)},s);
            var bottom=p.Paths.Where(x=>x.Kind==DraftKind.Track&&x.Points.Min(v=>v.Y)==0).ToList();
            Assert.AreEqual(2,bottom.Count);
            Assert.IsFalse(bottom.Any(x=>x.Points.Min(v=>v.X)<2100&&x.Points.Max(v=>v.X)>1200));
            Assert.IsTrue(bottom.Any(x=>x.Points.Min(v=>v.X)<=3600&&x.Points.Max(v=>v.X)>=4800));
            Assert.IsTrue(p.Paths.Where(x=>x.Kind==DraftKind.Stud||x.Kind==DraftKind.Opening)
                .All(x=>!x.Points.Any(v=>v.X>1200+.1&&v.X<2100-.1&&v.Y>0&&v.Y<2100-.1)));
        }
        [TestMethod]
        public void ArbitraryCProfileAndNoBranchOverlap()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,StudWidth=93,TrackWidth=93,
                StudFlange=37,StudLip=9,StudGauge=.6,StudSpacing=400};
            var p=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4000,0)},s);
            var first=p.Paths.First(x=>x.Kind==DraftKind.Stud);
            Assert.AreEqual(93,first.Points.Max(v=>v.Y)-first.Points.Min(v=>v.Y),.001);
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4000,0),P(4000,3000),P(0,3000),P(0,0)},s));
        }
        [TestMethod]
        public void WallSingleFaceLayersAndIndependentThickness()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawSheets=true,FaceA=new[]{9.0},FaceB=Array.Empty<double>(),
                StudSpacing=400,SheetWidth=1200,SheetLength=2400,AllowCrossSeamsWithoutContinuousBacking=true};
            var p=WallDraftPlanner.BuildElevation(4000,2400,null,s);
            Assert.IsTrue(p.Paths.Any(x=>x.Kind==DraftKind.SheetA));
            Assert.IsFalse(p.Paths.Any(x=>x.Kind==DraftKind.SheetB));
            Assert.AreEqual(4000*2400.0,p.CoveredArea,.1);
        }
        [TestMethod]
        public void WallMockDoorsAndWindowsBothBoardFacesClippedAndStaggered()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,StudSpacing=305,
                DrawSheets=true,AllowCrossSeamsWithoutContinuousBacking=true};
            var p=WallDraftPlanner.BuildElevation(6100,2800,new[]{new OpenRect(1220,0,2120,2100),new OpenRect(3660,900,4880,2100)},s);
            Assert.IsTrue(p.Paths.Any(x=>x.Kind==DraftKind.SheetA));
            Assert.IsTrue(p.Paths.Any(x=>x.Kind==DraftKind.SheetB));
            Assert.AreEqual(2*(6100*2800.0-900*2100.0-1220*1200.0),p.CoveredArea,.01);
        }
        [TestMethod]
        public void WallMockOneFace406AndNoBlindSecondFace()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,StudSpacing=1220.0/3,
                DrawSheets=true,AllowCrossSeamsWithoutContinuousBacking=true,FaceB=Array.Empty<double>()};
            var openings=new[]{new OpenRect(1220,0,2120,2100),new OpenRect(3660,900,4880,2100)};
            var p=WallDraftPlanner.BuildElevation(6100,2800,openings,s);
            Assert.AreEqual(6100*2800.0-900*2100.0-1220*1200.0,p.CoveredArea,.01);
            s.FaceB=new[]{12.7};
            // Edge-anchored 406.666... grid now supports the formerly
            // impossible second face through the same validated seam solver.
            // No extra framing or quantity is invented to obtain that result.
            var both=WallDraftPlanner.BuildElevation(6100,2800,openings,s);
            Assert.AreEqual(2*(6100*2800.0-900*2100.0-1220*1200.0),both.CoveredArea,.01);
            Assert.IsTrue(both.Paths.Any(x=>x.Kind==DraftKind.SheetA)&&both.Paths.Any(x=>x.Kind==DraftKind.SheetB));
            Assert.AreEqual(p.StudCount,both.StudCount);Assert.AreEqual(p.TrackCount,both.TrackCount);
            var oneFrame=p.Paths.Where(x=>x.OutputKind==DraftKind.Stud||x.OutputKind==DraftKind.Track).Select(x=>string.Join(";",x.Points.Select(v=>v.X.ToString("R")+","+v.Y.ToString("R")))).ToArray();
            var twoFrame=both.Paths.Where(x=>x.OutputKind==DraftKind.Stud||x.OutputKind==DraftKind.Track).Select(x=>string.Join(";",x.Points.Select(v=>v.X.ToString("R")+","+v.Y.ToString("R")))).ToArray();
            CollectionAssert.AreEqual(oneFrame,twoFrame);
        }
        [TestMethod]
        public void WallMock406BothFacesExplicitMixedOrientationRetainsFrame()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,StudSpacing=1220.0/3,
                DrawSheets=true,AllowCrossSeamsWithoutContinuousBacking=true,SheetDirection=SheetDirection.Mixed};
            var openings=new[]{new OpenRect(1220,0,2120,2100),new OpenRect(3660,900,4880,2100)};
            var p=WallDraftPlanner.BuildElevation(6100,2800,openings,s);
            var frame=s.Clone();frame.DrawSheets=false;
            var onlyFrame=WallDraftPlanner.BuildElevation(6100,2800,openings,frame);
            Assert.AreEqual(onlyFrame.StudCount,p.StudCount);
            Assert.AreEqual(onlyFrame.TrackCount,p.TrackCount);
            Assert.AreEqual(2*(6100*2800.0-900*2100.0-1220*1200.0),p.CoveredArea,.01);
        }
        [TestMethod]
        public void OptionalOffcutReuseDoesNotChangeCoverage()
        {
            var s=Ceil();s.SheetWidth=1220;s.SheetLength=2440;s.MaxXpGap=1220.0/3;
            var b=Rect(4880,3660);var xp=Enumerable.Range(0,13).Select(i=>new Segment2(P(i*1220.0/3,0),P(i*1220.0/3,3660))).ToArray();
            var yes=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            s.ReuseOffcuts=false;var no=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            Assert.IsTrue(no.OriginalSheets>=yes.OriginalSheets);
            Assert.AreEqual(no.CoveredArea,yes.CoveredArea,.01);
        }
        [TestMethod]
        public void ThreeFullWidth1300PiecesNeedThreeStockBoardsDespiteArea()
        {
            var s=Ceil();s.SheetWidth=1220;s.SheetLength=2440;s.MaxXpGap=1220.0/3;
            s.MinimumPiece=1220;s.MinimumStagger=100;
            var xp=Enumerable.Range(0,10).Select(i=>new Segment2(P(i*1220.0/3,0),P(i*1220.0/3,1300))).ToArray();
            var p=SheetDraftPlanner.BuildCeiling(Rect(3660,1300),null,xp,null,s);
            Assert.AreEqual(3,p.OriginalSheets);
            Assert.AreEqual(3660*1300.0,p.CoveredArea,.1);
            Assert.IsTrue(p.CoveredArea<2*s.SheetWidth*s.SheetLength);
            Assert.AreEqual(0.0,p.ReusableRemainder,.1);
        }
        [TestMethod]
        public void InputFingerprintContainsPerLayerThicknessAndIndependentResourceNames()
        {
            var s=Ceil();var c=s.Clone();c.CeilingLayers[0]=12.7;Assert.AreNotEqual(s.Fingerprint(),c.Fingerprint());
            c=s.Clone();c.CeilingSheetLayer="CUSTOM";Assert.AreNotEqual(s.Fingerprint(),c.Fingerprint());
        }
    }
}
