using System;
using System.Globalization;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;
using HNL.VXT.Core.Utilities;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class VxtDeepAuditRegressionTests
    {
        private static Point2 P(double x, double y) => new Point2(x, y);
        private static Boundary2 Rect(double x1,double y1,double x2,double y2) =>
            new Boundary2(new[] { P(x1,y1), P(x2,y1), P(x2,y2), P(x1,y2) });

        [TestMethod]
        public void FurringFormulaRoundtrip_UntouchedDisplayDoesNotBecomeNewEdit()
        {
            Assert.IsTrue(NumericExpressionEvaluator.TryEvaluate("1220/3", out var exact));
            var displayed = exact.ToString("0.##", CultureInfo.InvariantCulture);
            Assert.AreEqual("406.67", displayed);
            Assert.IsTrue(NumericExpressionEvaluator.IsUnchangedDisplay(displayed, displayed));
            Assert.AreEqual(1220.0/3.0, exact, 1e-12);
            Assert.AreNotEqual(406.67, exact);
            Assert.IsFalse(NumericExpressionEvaluator.IsUnchangedDisplay("406,68", displayed));
        }

        [TestMethod]
        public void NumericParser_RejectsNonFiniteAndPathologicalInput()
        {
            foreach (var t in new[] { "NaN", "Infinity", "-Infinity", "1e9999" })
                Assert.IsFalse(NumericExpressionEvaluator.IsPlainNumber(t, out _), t);
            Assert.IsFalse(NumericExpressionEvaluator.TryEvaluate(new string('(', 150)+"1"+new string(')',150),out _));
            Assert.IsFalse(NumericExpressionEvaluator.TryEvaluate(new string('-',5000)+"1",out _));
            Assert.IsTrue(NumericExpressionEvaluator.TryEvaluate("(-25+1220)/3",out var result));
            Assert.AreEqual(1195.0/3.0,result,1e-10);
        }

        [TestMethod]
        public void ActiveSettingsAndBoundaryRejectNonFiniteCoordinatesAndSpacing()
        {
            Assert.IsFalse(new VxtSettings { FurringSpacing = double.NaN }.IsValid(out _));
            Assert.IsFalse(new VxtSettings { MainBalanceStep = double.PositiveInfinity }.IsValid(out _));
            Assert.IsFalse(new VxtSettings { DirectionDegrees = double.NaN }.IsValid(out _));
            Assert.IsFalse(new VxtSettings { HangerMaxSpacing = double.NaN }.IsValid(out _));
            Assert.IsFalse(new VxtSettings { DrawFurring = true, FurringSpacing = double.PositiveInfinity }.IsValid(out _));
            Assert.IsTrue(new VxtSettings().IsValid(out _));
            Assert.ThrowsException<ArgumentException>(
                () => new Boundary2(new[] { P(0,0),P(double.NaN,0),P(100,100) }));
        }

        [TestMethod]
        public void PathologicalGridRejectsBeforeUnboundedLoopOrIndexOverflow()
        {
            Assert.ThrowsException<InvalidOperationException>(
                () => VxtGridWorkloadGuard.EnsureStepRange(0,1000000,1));
            Assert.ThrowsException<InvalidOperationException>(
                () => VxtGridWorkloadGuard.EnsureStepRange(1e16,1e16+1000,1));
            Assert.ThrowsException<InvalidOperationException>(
                () => VxtGridWorkloadGuard.GetGridIndices(0,1000,1e15,600,1e-6,out _,out _));
            Assert.ThrowsException<InvalidOperationException>(
                () => VxtProFurringOffsetOptimizer.Calculate(0,1e9,1,1,null,VxtOptimizationMode.ProEconomy));
            VxtGridWorkloadGuard.GetGridIndices(0,6000,0,600,1e-6,out var first,out var last);
            Assert.AreEqual(0,first);
            Assert.AreEqual(10,last);
        }

        private static LayInCeilingSettings FirstTileSettings(double x)
            => new LayInCeilingSettings {
                MainDirection = LayInMainDirectionMode.Horizontal,
                GridSystem = LayInGridSystem.Module600x600,
                StartMode = LayInStartMode.ManualStart,
                ManualStartPoint = P(x,0),
                DrawHangers = false, DrawDimensions = false
            };

        [TestMethod]
        public void LayInFirstTile_RejectsPanelCutAtSlopedOuterCorner()
        {
            // In first band [0,600], left edge moves from X=0 to X=350.
            // Old midpoint X=175 accepted the panel starting at X=300,
            // even though its top-left corner would be outside.
            var outer = new Boundary2(new[]{P(0,0),P(1500,0),P(1500,1200),P(700,1200)});
            var plan = LayInCeilingPlanner.Build(outer,null,FirstTileSettings(300));
            Assert.IsTrue(plan.FirstTileOrigin.HasValue);
            var a=plan.FirstTileOrigin.Value;
            Assert.AreEqual(900.0,a.X,0.001);
            Assert.AreEqual(0.0,a.Y,0.001);
            Assert.AreEqual(300.0,plan.HatchOrigin.X,0.001,"Never shift the Hatch grid to repair the marker.");
        }

        [TestMethod]
        public void LayInFirstTile_RejectsPanelCutBySlopedHoleNearCorner()
        {
            // At Y=300 the hole is wholly right of X=600; near Y=600 it
            // intrudes into the first [0,600] tile even though midpoint passes.
            var outer = Rect(0,0,1800,1800);
            var hole = new Boundary2(new[]{P(700,0),P(900,0),P(550,600)});
            var plan = LayInCeilingPlanner.Build(outer,new[]{hole},FirstTileSettings(0));
            Assert.IsTrue(plan.FirstTileOrigin.HasValue);
            var a=plan.FirstTileOrigin.Value;
            Assert.IsFalse(Math.Abs(a.X)<0.001 && Math.Abs(a.Y)<0.001);
            Assert.AreEqual(0.0,plan.HatchOrigin.X,0.001);
            Assert.AreEqual(0.0,plan.HatchOrigin.Y,0.001);
        }

        [TestMethod]
        public void LayInExistingHatchInvalidAngleRejectedBeforeAngleLoop()
        {
            var settings = FirstTileSettings(0);
            settings.DrawHatch = false;
            settings.ExistingHatchOrigin = P(0,0);
            settings.ExistingHatchAngleRadians = double.PositiveInfinity;
            Assert.ThrowsException<InvalidOperationException>(
                () => LayInCeilingPlanner.Build(Rect(0,0,1800,1800),null,settings));
        }
    }
}
