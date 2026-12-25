using System;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class PolylineSeamParityTests
    {
        private static Point2 P(double x, double y) => new Point2(x, y);

        [TestMethod]
        public void NarrowConcaveUPathDoesNotFrameEmptyCentre()
        {
            // Synthetic, slightly skewed U with a stepped right edge.
            var outer = new Boundary2(new[] {
                P(3000,3600), P(0,3600), P(0,0), P(150,0),
                P(150,3450), P(2720,3450), P(2720,0), P(2870,0),
                P(2870.01,2800), P(3002,2800.2) });
            var guide = new[] { P(75,100), P(75,3525), P(2795,3525), P(2795.005,100) };
            var context = new VxtLayoutContext();
            context.Regions.AddRange(VxtPolylineDirectionPartitioner.Partition(outer, guide));
            var settings = new VxtSettings {
                OptimizationMode = VxtOptimizationMode.Legacy,
                MainDirection = MainDirectionMode.PolylinePath,
                DrawMain = true, DrawFurring = true, DrawHangers = true,
                AutoDimension = false, UseAvoidance = false, FurringSpacing = 406.6666666667 };
            var plan = new VxtPreviewPlanBuilder().Build(outer, settings, context);
            var members = plan.Lines.Where(x => x.Kind == PreviewLineKind.Main || x.Kind == PreviewLineKind.Furring).ToList();
            Assert.IsTrue(members.Count > 10, "Both U legs must still be framed.");
            Assert.IsTrue(members.Any(x => Math.Max(x.A.X,x.B.X) <= 151 && Math.Min(x.A.Y,x.B.Y) < 1000));
            Assert.IsTrue(members.Any(x => Math.Min(x.A.X,x.B.X) >= 2719 && Math.Min(x.A.Y,x.B.Y) < 1000));
            foreach (var line in members)
                for (int i = 1; i < 100; i++)
                {
                    var t = i / 100.0;
                    var x = line.A.X + (line.B.X - line.A.X) * t;
                    var y = line.A.Y + (line.B.Y - line.A.Y) * t;
                    Assert.IsFalse(x > 150.01 && x < 2719.99 && y < 3449.99,
                        "A retraced partition seam must not produce material across the opening.");
                }
            Assert.IsTrue(plan.Diagnostics.Where(x => x.IsHard).All(VxtConstraintOverridePolicy.IsManualOverrideAllowed),
                "Spacing/coverage warnings remain eligible for explicit manual creation.");
        }
    }
}
