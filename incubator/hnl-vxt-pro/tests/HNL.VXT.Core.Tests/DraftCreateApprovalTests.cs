using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DraftCreateApprovalTests
    {
        private static DraftPlan Plan(DraftKind kind)
        {
            var plan=new DraftPlan();
            plan.Paths.Add(new DraftPath(new[]{new Point2(0,0),new Point2(1,0)},false,kind));
            return plan;
        }
        [TestMethod]
        public void FramingOnlyDoesNotPrompt()
        {
            var prompt=0;
            Assert.IsTrue(DraftCreateApproval.Confirm(new DraftSettings(),Plan(DraftKind.Stud),flag=>{prompt++;return false;}));
            Assert.AreEqual(0,prompt);
        }
        [TestMethod]
        public void BoardCreateRequiresOneTimeExplicitYesAndPreservesUnbackedFlag()
        {
            var settings=new DraftSettings{DrawSheets=true};
            var plan=Plan(DraftKind.SheetCeiling);
            var prompts=0;
            Assert.IsFalse(DraftCreateApproval.Confirm(settings,plan,null));
            Assert.IsFalse(DraftCreateApproval.Confirm(settings,plan,unbacked=>{prompts++;Assert.IsFalse(unbacked);return false;}));
            Assert.IsTrue(DraftCreateApproval.Confirm(settings,plan,unbacked=>{prompts++;Assert.IsFalse(unbacked);return true;}));
            Assert.IsFalse(DraftCreateApproval.Confirm(settings,plan,unbacked=>{prompts++;return false;}));
            Assert.AreEqual(3,prompts);
            settings.AllowCrossSeamsWithoutContinuousBacking=true;
            Assert.IsTrue(DraftCreateApproval.Confirm(settings,Plan(DraftKind.SheetA),unbacked=>unbacked));
            Assert.IsTrue(DraftCreateApproval.Confirm(settings,Plan(DraftKind.SheetB),unbacked=>unbacked));
        }
        [TestMethod]
        public void CancelDuringApprovalInvalidatesNativeTicket()
        {
            var gate=new DraftRequestGate<DraftSettings>();
            var s=new DraftSettings{DrawSheets=true};
            gate.Queue(s,true);
            Assert.IsTrue(gate.TryTake(true,out var r,out var ticket));
            Assert.IsTrue(DraftCreateApproval.Confirm(r,Plan(DraftKind.SheetCeiling),unbacked=>{gate.Cancel();return true;}));
            Assert.IsFalse(gate.IsCurrent(ticket),"A late yes cannot resurrect canceled native request.");
        }
    }
}
