using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ShieldYardTests
    {
        private static OperationDraft Dock()
        {
            var draft=new OperationDraft(OpBlueprint.Template(OpFrame.Tracked).Upgrade());
            draft.Commit(draft.Configure(OpBlueprint.MinArmor,draft.Current.BowWeapon));
            return draft;
        }

        [TestCase(1,3)]
        [TestCase(2,4)]
        [TestCase(4,6)]
        public void PriceAndColdStartForecastMatchARealOrder(int width,int cost)
        {
            var draft=Dock();
            if(width==4) draft.Commit(draft.Stroke(9,1,9,1,'G'));
            draft.Commit(draft.Shield(width==1 ? 6 : 5,1,width));
            var run=OperationRun.Front(draft.Current);
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            var hull=run.Player;
            Assert.AreEqual(cost,ShieldModuleFeatureDefinition.InstallationCost(width));
            Assert.AreEqual(cost,hull.ShieldSlots);
            Assert.AreEqual(hull.ShieldCapacity,OpShield.Configuration(width).Field.MaxCharge);
            string before=run.Save();
            var predicted=hull.PredictShieldLaunch();
            Assert.AreEqual(before,run.Save());
            Assert.Greater(predicted.First,1);
            Assert.AreEqual(predicted.First,predicted.All);
            var order=run.Battle.InitialOrder;
            order.Course=0;
            order.Scout=ScoutOrder.Keep;
            order.Fire=OpFire.Stop;
            order.Phases=8;
            Assert.IsTrue(run.Issue(run.Battle.Time,order));
            int phase=0;
            while(run.Battle.Active)
            {
                phase++;
                Assert.IsTrue(run.Step(run.Battle.Time));
                Assert.AreEqual(phase>=predicted.All,hull.Shields.Single().Active);
                Assert.AreEqual(predicted,hull.PredictShieldLaunch());
            }
            Assert.GreaterOrEqual(phase,predicted.All);
        }

        [Test]
        public void SeparateStampsDoNotMergeAndShareTheCoreInstallationBudget()
        {
            var draft=Dock();
            draft.Commit(draft.Stroke(9,1,9,1,'G'));
            draft.Commit(draft.Shield(5,1,2));
            draft.Commit(draft.Shield(7,1,2));
            var pair=draft.Current.Build();
            Assert.AreEqual(2,pair.Shields.Count);
            Assert.AreEqual(8,pair.ShieldSlots);
            Assert.AreEqual(352,pair.ShieldCapacity);
            var ready=pair.PredictShieldLaunch();
            Assert.That(ready.First,Is.Positive);
            Assert.GreaterOrEqual(ready.All,ready.First);
            draft.Commit(draft.Dismantle(8,1));
            Assert.AreEqual("JJXXG",draft.Current.Rows[1].Substring(5,5));
            Assert.AreEqual(4,draft.Current.Build().ShieldSlots);
            Assert.IsTrue(draft.Undo());
            Assert.AreEqual(2,draft.Current.Build().Shields.Count);
        }

        [Test]
        public void ALocalFieldCanProtectThreeLevelPlatesOnALowerLandingButNotABevel()
        {
            var draft=Dock();
            draft.Commit(draft.FrameRect(0,0,4,1));
            draft.Commit(draft.Shield(2,0,1));
            Assert.That(draft.Current.Review().Issues.Select(i=>i.Code),Does.Contain("shieldEdge"));
            // An antenna on the outer platform extends the real horizontal
            // armour, while the slope starts inboard of the emitter's span.
            draft.Commit(draft.Stroke(4,1,4,1,'a'));
            var hull=draft.Current.Build();
            var field=hull.Shields.Single();
            Assert.AreEqual(OpShieldSide.Top,field.Side);
            Assert.Less(field.Start.Y,hull.Height);
            Assert.AreEqual(9,field.End.X-field.Start.X);
            Assert.IsTrue(hull.Panels.Any(p=>p.Normal.Y==1 && p.Start.Y==field.Start.Y-1));
        }
    }
}
