using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationSectorTests
    {
        private static OpBlueprint Tracked=>OpBlueprint.Flagship(OpFrame.Tracked);
        private static OpMount Gun(OperationHull hull,char key)=>hull.Posts.Single(p=>p.Spec.Key==key);

        [Test]
        public void AutomaticSectorsFollowTheOccupiedHullAndNotBoardMargins()
        {
            foreach(int offset in new[]{0,7,14})
            {
                var layout=new OpBlueprint(OpFrame.Tracked,new[]{new string('.',offset)+"XXbbXXTTXXccXXX"},
                    48,RangeWeapon.Laser,modern:true);
                Assert.AreEqual(OpSector.Stern,layout.SectorAt(offset+2,0));
                Assert.AreEqual(OpSector.Both,layout.SectorAt(offset+7,0));
                Assert.AreEqual(OpSector.Bow,layout.SectorAt(offset+11,0));
                Assert.AreEqual(OpSector.Auto,layout.BearingAt(offset+11,0));
                Assert.That(OperationDrawing.Write(layout),Does.StartWith("D3:"));
            }
            var h=Tracked.BuildTactical();
            Assert.AreEqual(OpSector.Stern,Gun(h,'b').Sector);
            Assert.AreEqual(OpSector.Both,Gun(h,'T').Sector);
            Assert.AreEqual(OpSector.Bow,Gun(h,'c').Sector);
            Assert.AreEqual(OpSector.Bow,Gun(h,'k').Sector);
            Assert.That(h.Posts.Where(p=>p.Intercepts).All(p=>p.Sector==OpSector.Both),Is.True);
            Assert.AreEqual(180,Gun(h,'b').Angle);
            Assert.AreEqual(0,Gun(h,'c').Angle);
        }

        [Test]
        public void EndSocketDriveConsumesRealMassAndPowerAndCannotReplaceACoursePort()
        {
            var draft=new OperationDraft(Tracked);
            var baseline=draft.Current.TacticalReview();
            Assert.AreSame(draft.Current,draft.Bearing(27,0,OpSector.Stern));
            Assert.AreSame(draft.Current,draft.Bearing(8,3,(OpSector)99));
            Assert.IsTrue(draft.Commit(draft.Bearing(8,3,OpSector.Both)));
            var both=draft.Current;
            var kit=both.TraverseKit(8,3);
            Assert.AreEqual(600,kit.MassKg);
            Assert.AreEqual(2,kit.Demand);
            Assert.AreEqual(baseline.MassKg+kit.MassKg,both.TacticalReview().MassKg);
            Assert.AreEqual(baseline.Demand+kit.Demand,both.BuildTactical().Demand);
            Assert.Less(both.TacticalReview().Cruise,baseline.Cruise);
            Assert.IsTrue(draft.Commit(draft.Bearing(21,3,OpSector.Both)));
            Assert.AreEqual(OpSector.Both,draft.Current.BearingAt(20,3));
            Assert.AreEqual(baseline.Demand+4,draft.Current.TacticalReview().Demand);
            Assert.AreEqual(baseline.MassKg+2400,draft.Current.TacticalReview().MassKg);
            Assert.IsTrue(draft.Undo());
            Assert.IsTrue(draft.Undo());
            Assert.AreEqual(baseline.MassKg,draft.Current.TacticalReview().MassKg);
            Assert.IsTrue(draft.Redo());
            Assert.AreSame(both,draft.Current);
            Assert.IsTrue(draft.Commit(draft.Bearing(8,3,OpSector.Auto)));
            Assert.IsTrue(OperationDrawing.Same(draft.Current,Tracked));
        }

        [Test]
        public void StrokeSwapCopyAndDismantlePreserveOnlyTheEditedSockets()
        {
            var p=new OpBlueprint(OpFrame.Tracked,new[]{"XXXXXXXXXXXX"},48,RangeWeapon.Laser,modern:true);
            var d=new OperationDraft(p);
            Assert.IsTrue(d.Commit(d.Stroke(0,0,3,0,'c',OpSector.Stern)));
            Assert.IsTrue(d.Commit(d.Stroke(6,0,6,0,'f',OpSector.Bow)));
            Assert.IsTrue(d.Commit(d.Transfer(1,0,7,0,false)));
            Assert.AreEqual(OpSector.Bow,d.Current.BearingAt(1,0));
            Assert.AreEqual(OpSector.Stern,d.Current.BearingAt(3,0));
            Assert.AreEqual(OpSector.Stern,d.Current.BearingAt(7,0));
            Assert.IsTrue(d.Commit(d.Transfer(3,0,11,0,true)));
            Assert.AreEqual(OpSector.Stern,d.Current.BearingAt(10,0));
            Assert.IsTrue(d.Commit(d.Transfer(6,0,8,0,false)));
            Assert.AreEqual(OpSector.Auto,d.Current.BearingAt(6,0));
            Assert.AreEqual(OpSector.Stern,d.Current.BearingAt(9,0));
            foreach(int x in new[]{1,3,9,11}) Assert.IsTrue(d.Commit(d.Dismantle(x,0)));
            Assert.IsTrue(OperationDrawing.Same(d.Current,p));
            Assert.That(OperationDrawing.Write(d.Current),Does.StartWith("D3:"));
        }

        [Test]
        public void D4KeepsPaintSeamsAndAnglesAndRejectsGhostSockets()
        {
            var draft=new OperationDraft(Tracked);
            draft.Commit(draft.Bearing(13,4,OpSector.Stern));
            draft.Commit(draft.Configure(44,RangeWeapon.Plasma));
            draft.Commit(draft.Current.WithLivery(1,"71-Б"));
            string data=OperationDrawing.Write(draft.Current);
            Assert.That(data,Does.StartWith("D4:"));
            Assert.IsTrue(OperationDrawing.Read(data,out var copy));
            Assert.IsTrue(OperationDrawing.Same(draft.Current,copy));
            Assert.IsFalse(OperationDrawing.Same(Tracked,copy));
            Assert.AreEqual(OpSector.Stern,copy.BearingAt(12,4));
            Assert.AreEqual("71-Б",copy.Marking);
            var fields=data.Split(':');
            foreach(int index in new[]{0,4*OpBlueprint.Width+13,27})
            {
                var original=fields[8];
                fields[8]=original.Remove(index,1).Insert(index,"1");
                var body=string.Join(":",fields.Take(9));
                uint check=0;
                foreach(char c in body) check=unchecked(check*31+c);
                Assert.IsFalse(OperationDrawing.Read(body+":"+check.ToString("X8"),out _));
                fields[8]=original;
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RearArtilleryMirrorsTheBarrelButKeepsWorldWindAndLead(bool east)
        {
            var hull=new OperationDraft(Tracked).Bearing(13,4,OpSector.Stern).BuildTactical();
            var gun=hull.Roof;
            var pose=new OpPose(hull,1800,east,2,4,velocity:east ? -4 : 4);
            var target=new OpPoint(east ? 2300 : 1300,10);
            foreach(RangeWeather weather in Enum.GetValues(typeof(RangeWeather)))
            {
                var shot=OperationBallistics.Aim(pose,target,gun.Weapon,50,weather,2,station:gun);
                Assert.IsTrue(shot.Valid,shot.Error);
                Assert.AreEqual(126,shot.LocalAngle,1e-8);
                var axis=pose.WorldVector(new OpPoint(1,0).Rotated(shot.LocalAngle));
                Assert.Less((shot.Muzzle-pose.World(gun.Pivot)-axis*gun.Length).Length,1e-8);
                Assert.Less((shot.Velocity.Unit-axis).Length,1e-8);
                Assert.Less((shot.At(shot.AimTime)-target-new OpPoint(2*shot.AimTime,0)).Length,1e-8);
                Assert.AreEqual((double)GunneryWeather.Acceleration(weather),shot.Acceleration.X);
            }
            var forward=new OpPoint(east ? 1300 : 2300,10);
            Assert.AreEqual("op.blindArc",OperationBallistics.Aim(pose,forward,gun.Weapon,station:gun).Error);
        }

        [TestCase('b',OpSurface.Barrel)]
        [TestCase('d',OpSurface.Mast)]
        public void OwnBarrelAndShotClearOtherEquipmentWhichRemainsHittableFromOutside(char key,OpSurface surface)
        {
            var h=Tracked.BuildTactical();
            var pose=new OpPose(h,1000);
            var gun=Gun(h,key);
            var pivot=pose.World(gun.Pivot);
            var aim=new OpPoint(700,pivot.Y);
            var shot=OperationBallistics.Aim(pose,aim,gun.Weapon,station:gun);
            Assert.IsTrue(shot.Valid,shot.Error);
            Assert.AreEqual(180,shot.LocalAngle,1e-8);
            var old=Tracked.Build();
            var historical=OperationBallistics.Aim(new OpPose(old,1000),aim,gun.Weapon,station:Gun(old,key));
            Assert.AreEqual("op.blocked",historical.Error);
            var enemy=OpBlueprint.Template(OpFrame.Gravity).Upgrade().BuildTactical();
            var from=new OpPose(enemy,700,false,pivot.Y-enemy.Bow.Pivot.Y);
            var beam=OperationBallistics.Aim(from,pivot,RangeWeapon.Laser,station:enemy.Bow);
            Assert.IsTrue(beam.Valid,beam.Error);
            var hit=OperationBallistics.Trace(beam,0,pose);
            Assert.IsTrue(hit.Hit);
            Assert.AreEqual(surface,hit.Surface);
            if(key=='b') Assert.AreEqual(gun.Id,hit.StationId);
            else Assert.AreEqual(OpRole.Radar,hit.Part);
            OperationBallistics.Apply(h,hit,beam.Weapon);
            Assert.IsTrue(h.Scars.Any(s=>s.Surface==surface && s.RoomId==hit.RoomId));
        }

        [Test]
        public void BothSectorsStillRespectADeckAndTheEntireDescendingPath()
        {
            var hull=new OperationDraft(Tracked).Bearing(8,3,OpSector.Both).BuildTactical();
            var post=Gun(hull,'b');
            var source=new OpPose(hull,1000);
            var pivot=source.World(post.Pivot);
            Assert.IsTrue(post.Covers(false));
            Assert.IsFalse(OperationBallistics.ClearBearing(hull,post,false,0));
            Assert.IsTrue(OperationBallistics.ClearBearing(hull,post,false,20));
            Assert.AreEqual("op.blocked",OperationBallistics.Aim(source,pivot+new OpPoint(300,0),
                post.Weapon,station:post).Error);
            Assert.IsTrue(OperationBallistics.Aim(source,pivot+new OpPoint(20,7),post.Weapon,station:post).Valid);
            // The arc re-enters the hull after the first phase.
            Assert.AreEqual("op.blocked",OperationBallistics.Aim(source,new OpPoint(1030,1),
                RangeWeapon.Standard,65,station:hull.Roof).Error);
            Assert.IsTrue(OperationBallistics.Aim(source,new OpPoint(1100,1),
                RangeWeapon.Standard,65,station:hull.Roof).Valid);
        }

        [Test]
        public void PointDefenceIsBidirectionalMortarsAreHighAngleAndTheParapetIsSolid()
        {
            var hull=Tracked.BuildTactical();
            var pose=new OpPose(hull,1000);
            var mortar=Gun(hull,'h');
            foreach(int x in new[]{500,1500})
            {
                var target=new OpPoint(x,10);
                Assert.IsTrue(OperationBallistics.Aim(pose,target,mortar.Weapon,65,station:mortar).Valid);
                Assert.AreEqual("op.arc",OperationBallistics.Aim(pose,target,mortar.Weapon,38,station:mortar).Error);
            }
            var defence=Gun(hull,'i');
            Assert.AreEqual("op.blocked",OperationBallistics.Aim(pose,new OpPoint(600,8),
                defence.Weapon,station:defence).Error);
            Assert.IsTrue(OperationBallistics.Aim(pose,new OpPoint(1400,8),defence.Weapon,station:defence).Valid);
            var bow=Gun(hull,'k');
            var bridge=OperationEngagement.Pose(hull,OpField.GapWest-hull.Width*.5-14,false,0);
            Assert.AreEqual("op.blocked",OperationBallistics.Aim(bridge,new OpPoint(2540,7),
                bow.Weapon,field:true,station:bow).Error);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NewAndRefittedCommandsUseTheSameSectorInPredictionFireAndReplay(bool refit)
        {
            var design=new OperationDraft(Tracked).Bearing(12,4,OpSector.Stern);
            var run=refit ? OperationRun.Front(OpFrame.Tracked) : OperationRun.Sortie(design);
            if(refit) Assert.IsTrue(run.RefitTactical(design));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            var battle=run.Battle;
            var order=battle.InitialOrder;
            order.Phases=5;
            order.Course=0;
            order.Scout=ScoutOrder.Keep;
            order.SetGroup(run.Player,OpBatteryGroup.All,OpMode.Hold);
            var gun=run.Player.Roof;
            var aim=order.GetPost(gun.Id);
            aim.Mode=OpMode.Player;
            aim.Track=false;
            aim.Angle=50;
            aim.X=1100;
            order.SetPost(gun.Id,aim);
            var before=run.Save();
            Assert.AreEqual("op.blindArc",battle.Preview(order,gun.Id).Error);
            Assert.AreEqual("op.blindArc",battle.Readiness(order,gun.Id));
            Assert.AreEqual(before,run.Save());
            var loaded=gun.Loaded;
            Assert.IsTrue(run.Issue(battle.Time,order));
            while(battle.Active) Assert.IsTrue(run.Step(battle.Time));
            Assert.AreEqual(0,gun.Fired);
            Assert.AreEqual(loaded,gun.Loaded);
            Assert.AreEqual("op.blindArc",gun.Status);
            aim.X=25;
            order.SetPost(gun.Id,aim);
            Assert.IsTrue(battle.Preview(order,gun.Id).Valid);
            Assert.IsTrue(run.Issue(battle.Time,order));
            while(battle.Active) Assert.IsTrue(run.Step(battle.Time));
            Assert.Greater(gun.Fired,0);
            Assert.Less(gun.Loaded,loaded);
            Assert.IsTrue(run.TrySave(out var data));
            Assert.That(data,Does.StartWith("BM4,").And.Contains("D4:"));
            Assert.IsTrue(OperationRun.TryRestore(data,out var copy));
            Assert.AreEqual(data,copy.Save());
            Assert.AreEqual(gun.Sector,copy.Player.Roof.Sector);
            Assert.AreEqual(gun.Fired,copy.Player.Roof.Fired);
            Assert.AreEqual(gun.Angle,copy.Player.Roof.Angle);
        }
    }
}
