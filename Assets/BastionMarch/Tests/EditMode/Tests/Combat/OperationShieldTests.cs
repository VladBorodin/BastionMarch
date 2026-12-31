using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationShieldTests
    {
        private static OpBlueprint Fit(string key="JJ", int x=5, int y=1, string extra="")
        {
            var template=OpBlueprint.Template(OpFrame.Tracked);
            var rows=template.Rows.ToArray();
            Assert.That(rows[y].Substring(x,key.Length),Is.EqualTo(new string('X',key.Length)));
            rows[y]=rows[y].Remove(x,key.Length).Insert(x,key);
            if(extra.Length>0) rows[1]=rows[1].Remove(22,extra.Length).Insert(22,extra);
            return new OpBlueprint(template.Frame,rows,template.Armor,template.BowWeapon);
        }

        private static OperationRun Begin(OpBlueprint plan=null, bool ai=false)
        {
            var run=OperationRun.Front(plan ?? Fit());
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,ai) && run.Arrive(),Is.True);
            return run;
        }

        private static void Pass(OperationRun run,int phases)
        {
            var b=run.Battle;
            while(phases>0)
            {
                var cmd=b.InitialOrder;
                cmd.Scout=ScoutOrder.Keep;
                cmd.Course=0;
                cmd.Phases=Math.Min(8,phases);
                Assert.That(run.Issue(b.Time,cmd),Is.True);
                while(b.Active)
                {
                    var token=b.Time;
                    Assert.That(run.Step(token),Is.True);
                    int charge=run.Player.ShieldCharge;
                    Assert.That(run.Step(token),Is.False);
                    Assert.That(run.Player.ShieldCharge,Is.EqualTo(charge));
                    phases--;
                }
            }
        }

        private static OpContact Beam(OperationHull h, RangeWeapon weapon=RangeWeapon.Laser)
        {
            var target=new OpPose(h,1500,false);
            var point=target.World(new OpPoint(h.Width-2,4.4));
            var gun=OperationHull.Front(OpFrame.Tracked);
            var source=new OpPose(gun,1700,true,point.Y-gun.Bow.Pivot.Y);
            var path=OperationBallistics.Aim(source,point,weapon,field:true,station:gun.Bow);
            Assert.That(path.Valid,Is.True,path.Error);
            return OperationBallistics.Trace(path,0,target,true);
        }

        private static OpContact Shell(OperationHull h, double x)
        {
            var target=new OpPose(h,1500,false);
            var point=target.World(new OpPoint(x,h.Height+1));
            var gun=OperationHull.Front(OpFrame.Tracked);
            var path=OperationBallistics.Aim(new OpPose(gun,2300,true),point,RangeWeapon.Standard,
                field:true,station:gun.Roof);
            Assert.That(path.Valid,Is.True,path.Error);
            for(int age=0;age<path.Duration;age++)
            {
                var hit=OperationBallistics.Trace(path,age,target,true);
                if(hit.Ended) return hit;
            }
            throw new InvalidOperationException("Unbounded trajectory");
        }

        [TestCase("JJ",5,1,1,4,176)]
        [TestCase("J",6,1,1,3,88)]
        [TestCase("JJJJG",5,1,1,6,352)]
        [TestCase("JJGJJ",5,1,2,8,352)]
        public void OptionalProjectorsHaveIndependentPostsAndStructuralCosts(
            string layout,int x,int y,int count,int cost,int capacity)
        {
            var drawing=Fit(layout,x,y);
            var h=drawing.Build();
            Assert.That(h.Shields.Count,Is.EqualTo(count));
            Assert.That(h.ShieldDemand,Is.EqualTo(6*layout.Count(c=>c=='J')));
            Assert.That(h.ShieldSlots,Is.EqualTo(cost));
            Assert.That(h.ShieldCapacity,Is.EqualTo(capacity));
            Assert.That(h.Crew.Alive,Is.EqualTo(drawing.Review().Crew));
            Assert.That(h.Crew.Teams.Where(t=>t.Role==OpRole.Shield).Sum(t=>t.Alive),Is.EqualTo(count*3));
            Assert.That(h.ShieldCharge,Is.Zero);
            Assert.That(h.Shields.All(s=>!s.Active),Is.True);
            Assert.That(OperationHull.Front(OpFrame.Tracked).Shields,Is.Empty);
            Assert.That(OpBlueprint.Template(OpFrame.Tracked).Build().Shields,Is.Empty);
        }

        [TestCase("JJJ",5,1,"","shieldSize")]
        [TestCase("J",16,2,"","shieldEdge")]
        [TestCase("JJGJJ",5,1,"JJGJJ","shieldLimit")]
        [TestCase("JJJJ",5,1,"","power")]
        public void RejectsDisconnectedOrUnsupportedFields(string layout,int x,int y,string extra,string code)
        {
            var report=Fit(layout,x,y,extra).Review();
            Assert.That(report.Valid,Is.False);
            Assert.That(report.Issues.Select(i=>i.Code),Does.Contain(code));
        }

        [Test]
        public void MarchAndReplayCannotMintPowerOrBypassColdStart()
        {
            var run=Begin();
            var h=run.Player;
            var field=h.Shields.Single();
            Assert.That(h.ShieldCharge,Is.Zero);
            Assert.That(h.Generation-h.Demand,Is.EqualTo(9));
            Pass(run,1);
            Assert.That(field.Powered,Is.True);
            Assert.That(field.Charge,Is.Zero);
            Pass(run,1);
            Assert.That(field.Recovered,Is.EqualTo(9));
            Assert.That(field.Active,Is.False);
            Assert.That(Beam(h).Part,Is.EqualTo(OpRole.Hull));
            Pass(run,1);
            Assert.That(field.Charge,Is.EqualTo(18));
            Assert.That(field.Active,Is.True);
            Assert.That(h.Events.Count(e=>e.Code=="op.shieldReady"),Is.EqualTo(1));
            string state=run.Save();
            Assert.That(OperationRun.TryRestore(state,out var again),Is.True);
            Assert.That(again.Player.ShieldCharge,Is.EqualTo(18));
            Assert.That(again.Player.Shields.Single().Active,Is.True);
            Assert.That(again.Save(),Is.EqualTo(state));
            Pass(run,25);
            Assert.That(field.Charge,Is.EqualTo(field.Capacity));
            Assert.That(field.Recovered,Is.Zero);
        }

        [Test]
        public void PreviewIsPureAndOneReceiptCannotMakeTwoDischarges()
        {
            var run=Begin();
            Pass(run,10);
            var h=run.Player;
            var field=h.Shields.Single();
            int supply=field.Charge, log=h.Events.Count;
            for(int i=0;i<5;i++) Assert.That(Beam(h).Part,Is.EqualTo(OpRole.Shield));
            var hit=Beam(h);
            Assert.That(field.Charge,Is.EqualTo(supply));
            Assert.That(h.ShieldHits,Is.Empty);
            Assert.That(h.Events.Count,Is.EqualTo(log));
            var result=OperationBallistics.Apply(h,hit,RangeWeapon.Laser);
            Assert.That(result.StoppedByShield,Is.True);
            Assert.That(result.Absorbed,Is.EqualTo(48));
            Assert.That(result.Unspent,Is.Zero);
            Assert.That(OperationBallistics.Apply(h,hit,RangeWeapon.Laser),Is.EqualTo(result));
            Assert.That(field.Charge,Is.EqualTo(supply-48));
            Assert.That(h.ShieldHits.Count,Is.EqualTo(1));
            var pulse=h.ShieldHits.Single();
            Assert.That(pulse.Local.X,Is.EqualTo(h.Width+1.5).Within(1e-6));
            Assert.That(pulse.Normal.X,Is.EqualTo(1).Within(1e-6));
            Assert.That(h.Scars,Is.Empty);
            Assert.That(h.Protection,Is.EqualTo(100));
            Assert.That(h.Events.Last().Value,Is.EqualTo(48));
        }

        [Test]
        public void BreakthroughSpendsOnlyTheRemainderAtTheRealPlateAndCanRestart()
        {
            var run=Begin();
            Pass(run,3);
            var h=run.Player;
            var hit=Beam(h);
            int log=h.Events.Count;
            Assert.That(hit.Part,Is.EqualTo(OpRole.Hull));
            var result=OperationBallistics.Apply(h,hit,RangeWeapon.Laser);
            Assert.That(result.Absorbed,Is.EqualTo(18));
            Assert.That(result.ArmorDamage,Is.EqualTo(result.Energy-18));
            Assert.That(result.Unspent,Is.Zero);
            Assert.That(h.ShieldCharge,Is.Zero);
            Assert.That(h.Events.Skip(log).Select(e=>e.Code),
                Is.EqualTo(new[]{"op.shieldHit","op.shieldBreak","op.plate"}));
            Assert.That(h.Scars,Is.Not.Empty);
            Assert.That(h.Scars.All(s=>s.Point.X<h.ShieldHits[0].Local.X),Is.True);
            Pass(run,1);
            Assert.That(h.ShieldHits,Is.Empty);
            Assert.That(h.Shields.Single().Active,Is.False);
            Pass(run,1);
            Assert.That(h.Shields.Single().Active,Is.True);
            Assert.That(h.Events.Count(e=>e.Code=="op.shieldReady"),Is.EqualTo(2));
        }

        [Test]
        public void LocalShieldProtectsThreeFacesRatherThanTheWholeVehicle()
        {
            var run=Begin(Fit("J",14,3));
            Pass(run,18);
            var h=run.Player;
            var field=h.Shields.Single();
            Assert.That(field.Side,Is.EqualTo(OpShieldSide.Top));
            Assert.That(field.End.X-field.Start.X,Is.EqualTo(9));
            Assert.That(Beam(h).Part,Is.Not.EqualTo(OpRole.Shield));
            Assert.That(Shell(h,field.Start.X-3).Part,Is.Not.EqualTo(OpRole.Shield));
            var impact=Shell(h,(field.Start.X+field.End.X)*.5);
            Assert.That(impact.Part,Is.EqualTo(OpRole.Shield));
            var result=OperationBallistics.Apply(h,impact,RangeWeapon.Standard);
            Assert.That(result.StoppedByShield,Is.True);
            Assert.That(field.Charge,Is.EqualTo(field.Capacity-result.Energy*2));
            Assert.That(h.ShieldHits.Single().Normal.Y,Is.EqualTo(1).Within(1e-6));
            Assert.That(h.Scars,Is.Empty);
        }

        [Test]
        public void SimultaneousSalvoUsesLiveReservesAtCommitTime()
        {
            var run=Begin(Fit("JJGJJ"));
            Pass(run,3);
            var h=run.Player;
            var first=Beam(h);
            var second=Beam(h);
            Assert.That(first.Part,Is.EqualTo(OpRole.Shield));
            Assert.That(second.Part,Is.EqualTo(OpRole.Shield));
            var a=OperationBallistics.Apply(h,first,RangeWeapon.Laser);
            var b=OperationBallistics.Apply(h,second,RangeWeapon.Laser);
            Assert.That(a.StoppedByShield,Is.True);
            Assert.That(h.ShieldHits.Select(s=>s.Absorbed),Is.EqualTo(new[]{24,24}));
            Assert.That(h.Shields.All(s=>!s.Active),Is.True);
            Assert.That(b.Absorbed,Is.Zero);
            Assert.That(b.ArmorDamage,Is.EqualTo(b.Energy));
            Assert.That(h.ShieldCharge,Is.Zero);
        }

        [Test]
        public void ReassignmentOrFailureDisconnectsOnlyTheAffectedEmitter()
        {
            var run=Begin(Fit("JJGJJ"));
            Pass(run,5);
            var h=run.Player;
            var a=h.Shields[0];
            var b=h.Shields[1];
            int team=h.Crew.Teams.Single(t=>t.Home==a.RoomId).Number;
            Assert.That(run.Assign(team,OpOrder.Repair),Is.True);
            Assert.That(a.Active,Is.False);
            Pass(run,1);
            Assert.That(a.Recovered,Is.Zero);
            Assert.That(b.Active,Is.True);
            Assert.That(h.Events.Any(e=>e.Code=="op.shieldOff" && e.RoomId==a.RoomId),Is.True);
            Assert.That(run.Assign(team,OpOrder.Auto),Is.True);
            Pass(run,2);
            Assert.That(a.Active,Is.True);
            h.Damage(h.Rooms[b.RoomId],500);
            Assert.That(b.Active,Is.False);
            Assert.That(a.Active,Is.True);
            Assert.That(Beam(h).Part,Is.EqualTo(OpRole.Shield));
        }

        [Test]
        public void PartialBlackoutPreservesEssentialLoadsAndShedsTheLaterField()
        {
            var run=Begin(Fit("JJGJJ"));
            Pass(run,6);
            var h=run.Player;
            h.Damage(h.Rooms.Single(r=>r.Role==OpRole.Generator && r.Width==1),500);
            Assert.That(h.AvailablePower,Is.EqualTo(80));
            Assert.That(h.Powered,Is.True);
            Assert.That(h.Shields[0].Active,Is.True);
            Assert.That(h.Shields[1].Active,Is.False);
            Pass(run,1);
            Assert.That(h.Shields[0].Recovered,Is.EqualTo(h.AvailablePower-h.Demand+h.Shields[1].Load));
            Assert.That(h.Shields[1].Recovered,Is.Zero);
        }

        [Test]
        public void RemovingAndReinstallingTheProjectorPreservesItsCrew()
        {
            var plan=Fit();
            var run=OperationRun.Front(plan);
            var before=run.Player.Crew.Teams.Single(t=>t.Role==OpRole.Shield).People.Select(p=>p.Id).ToArray();
            Assert.That(run.Refit(Fit("")),Is.True);
            Assert.That(run.Player.Crew.People.Where(p=>p.InReserve).Select(p=>p.Id),Is.EquivalentTo(before));
            Assert.That(run.Refit(plan),Is.True);
            Assert.That(run.Player.Crew.Teams.Single(t=>t.Role==OpRole.Shield).People.Select(p=>p.Id),Is.EquivalentTo(before));
            Assert.That(OperationRun.TryRestore(run.Save(),out var again),Is.True);
            Assert.That(again.Player.Crew.Teams.Single(t=>t.Role==OpRole.Shield).People.Select(p=>p.Id),Is.EquivalentTo(before));
        }

        [Test]
        public void LiveSalvoFromAnUnseenHostileLeavesNoEnemyTraceInTheOptics()
        {
            var run=Begin(Fit("JJGJJ"),true);
            var b=run.Battle;
            var h=run.Player;
            bool intercepted=false;
            for(int i=0;i<10 && !intercepted;i++)
            {
                var cmd=b.InitialOrder;
                cmd.Scout=ScoutOrder.Keep;
                cmd.Course=1;
                Assert.That(run.Issue(b.Time,cmd),Is.True);
                while(b.Active)
                {
                    Assert.That(run.Step(b.Time),Is.True);
                    if(h.ShieldHits.Count==0 || b.Intel.Visual) continue;
                    if(!intercepted)
                    {
                        // The first HE shell clips the barrel outside the
                        // perimeter. The remaining 80 units meet the field.
                        Assert.That(h.Scars.Single().Surface,Is.EqualTo(OpSurface.Barrel));
                        Assert.That(h.Events.Last(e=>e.Code=="op.gear").Value,Is.EqualTo(52));
                        Assert.That(h.ShieldHits.Single().Absorbed,Is.EqualTo(80));
                        Assert.That(h.ShieldHits.Single().Local.Y,Is.EqualTo(h.Height+1).Within(1e-6));
                        Assert.That(h.Protection,Is.EqualTo(100));
                    }
                    intercepted=true;
                    Assert.That(b.VisiblePose.HasValue,Is.False);
                    Assert.That(b.Flights.Any(f=>!f.Friendly || f.ShieldHit),Is.False);
                    Assert.That(h.ShieldHits.All(s=>s.Absorbed>0 && s.Time<=b.Reveal),Is.True);
                }
            }
            Assert.That(intercepted,Is.True);
            Assert.That(OperationRun.TryRestore(run.Save(),out var again),Is.True);
            Assert.That(again.Player.ShieldCharge,Is.EqualTo(h.ShieldCharge));
            Assert.That(again.Player.Events.Where(e=>e.Code=="op.shieldHit").Select(e=>e.Value),
                Is.EqualTo(h.Events.Where(e=>e.Code=="op.shieldHit").Select(e=>e.Value)));
        }
    }
}
