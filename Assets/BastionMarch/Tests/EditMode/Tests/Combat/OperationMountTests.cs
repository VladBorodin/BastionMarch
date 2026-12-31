using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationMountTests
    {
        private const string OriginalFront="BM2,0,71,0\nEND,0,0,0,0,26000,100,0,0,0";

        // Independent elevated firing platform. A horizontal beam cuts the
        // actual profile, including the end cap on a level tube.
        private static OpContact Beam(OpPose target,OpPoint local,bool fromRear=false)
        {
            var p=target.World(local);
            var gun=OperationHull.Front(OpFrame.Gravity);
            bool east=target.East==fromRear;
            var s=new OpPose(gun,target.X+(east ? 200 : -200),east,p.Y-gun.Bow.Pivot.Y);
            var path=OperationBallistics.Aim(s,p,RangeWeapon.Laser,field:true,station:gun.Bow);
            Assert.That(path.Valid,Is.True,path.Error);
            return OperationBallistics.Trace(path,0,target,true);
        }

        private static OpContact Shell(OperationHull h,int station,double offset)
        {
            var s=new OpPose(OperationHull.Front(OpFrame.Tracked),900);
            var t=new OpPose(h,1700,true);
            var aim=t.World(h.Posts[station].Pivot+new OpPoint(offset,-.5));
            var shot=OperationBallistics.Aim(s,aim,RangeWeapon.Piercing,65,field:true,station:s.Hull.Roof);
            Assert.That(shot.Valid,Is.True,shot.Error);
            for(int age=0;age<shot.Duration;age++)
            {
                var hit=OperationBallistics.Trace(shot,age,t,true);
                if(hit.Ended) return hit;
            }
            Assert.Fail("Unresolved shell");
            return default;
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        [TestCase(OpFrame.Base)]
        public void EveryTubeHasItsOwnContactFrameAndDamageReceipt(OpFrame frame)
        {
            int count=OperationHull.Front(frame).Posts.Count;
            foreach(bool east in new[]{true,false})
            for(int id=0;id<count;id++)
            {
                var h=OperationHull.Front(frame);
                var post=h.Posts[id];
                var t=new OpPose(h,1700,east);
                var at=post.Pivot+new OpPoint(.78*post.Length,0).Rotated(post.Angle);
                var hit=Beam(t,at,id==3);
                Assert.That(hit.StationId,Is.EqualTo(id));
                Assert.That(hit.Surface,Is.EqualTo(OpSurface.Barrel));
                Assert.That(hit.PanelId,Is.EqualTo(-1));
                Assert.That(hit.SurfaceDepth,Is.Positive);
                Assert.That(hit.SurfacePoint.X,Is.InRange(.7*post.Length,post.Length+1e-7));
                Assert.That((hit.SurfaceNormal.Rotated(post.Angle)-hit.Normal).Length,Is.LessThan(1e-7));
                Assert.That((hit.SurfaceDirection.Rotated(post.Angle)-hit.Direction).Length,Is.LessThan(1e-7));
                Assert.That((post.Pivot+hit.SurfacePoint.Rotated(post.Angle)-hit.Local).Length,Is.LessThan(1e-7));
                Assert.That(h.Scars,Is.Empty);

                var impact=OperationBallistics.Apply(h,hit,RangeWeapon.Laser);
                OperationBallistics.Apply(h,hit,RangeWeapon.Laser);
                var trace=h.Scars.Single(m=>m.StationId>=0);
                Assert.That(trace.StationId,Is.EqualTo(id));
                Assert.That(trace.Surface,Is.EqualTo(OpSurface.Barrel));
                Assert.That(trace.RoomId,Is.EqualTo(post.RoomId));
                Assert.That(trace.SurfacePoint,Is.EqualTo(hit.SurfacePoint));
                Assert.That(trace.SurfaceDirection,Is.EqualTo(hit.SurfaceDirection));
                Assert.That(trace.SurfaceNormal,Is.EqualTo(hit.SurfaceNormal));
                Assert.That(trace.SurfaceDepth,Is.EqualTo(hit.SurfaceDepth));
                Assert.That(trace.Point,Is.EqualTo(hit.Local));
                Assert.That(trace.External && !trace.Open,Is.True);
                Assert.That(impact.GearDamage,Is.Positive);
                Assert.That(impact.Unspent,Is.GreaterThanOrEqualTo(0));
                Assert.That(post.Hp,Is.EqualTo(100-impact.GearDamage));
                Assert.That(h.Posts.Where(p=>p.Id!=id).All(p=>p.Hp==100),Is.True);
            }
        }

        [TestCase(true,-4)]
        [TestCase(false,4)]
        public void HullPitchAndBarrelElevationComposeOnEitherBank(bool east,int pitch)
        {
            var h=OperationHull.Front(OpFrame.Tracked);
            var t=new OpPose(h,1700,east,3,pitch);
            var p=h.Roof;
            var aimed=p.Pivot+new OpPoint(p.Length*.8,0).Rotated(p.Angle);
            var hit=Beam(t,aimed);
            Assert.That(hit.Surface,Is.EqualTo(OpSurface.Barrel));
            Assert.That(hit.StationId,Is.Zero);
            var point=t.World(p.Pivot+hit.SurfacePoint.Rotated(p.Angle));
            Assert.That((point-hit.Point).Length,Is.LessThan(1e-7));
            // At 34 degrees the horizontal beam first crosses the widened
            // muzzle brake. At 42 it clears the brake and meets the thin tube.
            double radius=.647*(pitch<0 ? .48 : .32);
            double expected=radius/Math.Sin((p.Angle+pitch)*Math.PI/180);
            Assert.That((point-t.World(aimed)).Length,Is.EqualTo(expected).Within(1e-7));
        }

        [TestCase(0,-2.3,-1.5)]
        [TestCase(4,-1.5,-.9)]
        public void EmptyCornersDoNotAbsorbShellsButThePedestalStillDoes(int id,double gap,double foot)
        {
            var h=OperationHull.Front(OpFrame.Tracked);
            var post=h.Posts[id];
            var clear=Shell(h,id,gap);
            Assert.That(clear.Hit,Is.True);
            Assert.That(clear.Surface,Is.EqualTo(OpSurface.Hull));
            Assert.That(clear.StationId,Is.EqualTo(-1));
            Assert.That(clear.Local.Y,Is.EqualTo(h.Height).Within(1e-7));
            var hit=Shell(h,id,foot);
            Assert.That(hit.Surface,Is.EqualTo(OpSurface.Base));
            Assert.That(hit.StationId,Is.EqualTo(id));
            Assert.That((post.Pivot+hit.SurfacePoint-hit.Local).Length,Is.LessThan(1e-7));
            OperationBallistics.Apply(h,hit,RangeWeapon.Piercing);
            var scar=h.Scars.Single(m=>m.StationId==id);
            Assert.That(scar.Surface,Is.EqualTo(OpSurface.Base));
            Assert.That(scar.SurfacePoint,Is.EqualTo(hit.SurfacePoint));
            Assert.That(scar.SurfaceDepth,Is.Positive);
            Assert.That(h.Scars.Where(m=>m.PanelId>=0).All(m=>m.StationId==-1),Is.True);
        }

        [Test]
        public void DestroyedGunStopsCatchingShotsAndBlockingItsNeighbour()
        {
            var h=OperationHull.Front(OpFrame.Tracked);
            h.Damage(h.Find(OpRole.Radio),999);
            var p=h.Roof;
            var t=new OpPose(h,900);
            var at=p.Pivot+new OpPoint(.78*p.Length,0).Rotated(p.Angle);
            OpTrajectory Across()=>OperationBallistics.Aim(t,new OpPoint(940,20.5),
                RangeWeapon.MachineGun,field:true,station:h.Posts[3]);
            Assert.That(Across().Error,Is.EqualTo("op.blocked"));
            for(int i=0;i<20 && p.Hp>0;i++)
            {
                var hit=Beam(t,at);
                Assert.That(hit.StationId,Is.Zero);
                OperationBallistics.Apply(h,hit,RangeWeapon.Laser);
            }
            Assert.That(p.Hp,Is.Zero);
            Assert.That(Beam(t,at).Hit,Is.False);
            Assert.That(Across().Valid,Is.True);
            Assert.That(OperationBallistics.Aim(t,new OpPoint(1100,4),
                RangeWeapon.Standard,field:true,station:p).Error,Is.EqualTo("op.mount"));
        }

        [Test]
        public void ElevationMovesTheContactSurfaceButPreservesTheLocalScar()
        {
            var run=OperationRun.Front(OpFrame.Tracked);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            var h=run.Player;
            var b=run.Battle;
            var t=new OpPose(h,1700,true);
            var post=h.Roof;
            var hit=Beam(t,post.Pivot+new OpPoint(post.Length*.78,0).Rotated(post.Angle));
            OperationBallistics.Apply(h,hit,RangeWeapon.Laser);
            var scar=h.Scars.Single(m=>m.StationId==0);
            var order=b.InitialOrder;
            order.Phases=5;
            order.Course=0;
            order.Scout=ScoutOrder.Keep;
            var q=order.GetPost(0);
            q.Mode=OpMode.Player;
            q.Track=false;
            q.X=2000;
            q.Angle=65;
            order.SetPost(0,q);
            Assert.That(run.Issue(b.Time,order),Is.True);
            while(b.Active) Assert.That(run.Step(b.Time),Is.True);
            Assert.That(post.Angle,Is.EqualTo(65).Within(1e-6));
            Assert.That(scar.SurfacePoint,Is.EqualTo(hit.SurfacePoint));
            var shifted=post.Pivot+scar.SurfacePoint.Rotated(post.Angle);
            Assert.That((shifted-hit.Local).Length,Is.GreaterThan(2));
            var second=Beam(t,shifted);
            Assert.That(second.StationId,Is.Zero);
            Assert.That(second.Surface,Is.EqualTo(OpSurface.Barrel));
            Assert.That((second.SurfacePoint-scar.SurfacePoint).Length,Is.LessThan(1e-6));
        }

        [Test]
        public void FallenMastCannotBeHitAboveItsTip()
        {
            var h=OperationHull.Front(OpFrame.Tracked);
            var t=new OpPose(h,1100);
            var room=h.Find(OpRole.Radio);
            var foot=OperationBallistics.MastBase(h);
            OpContact At(double y)=>Beam(t,foot+new OpPoint(0,y),true);
            Assert.That(h.MastUpright,Is.True);
            Assert.That(At(1.52).Surface,Is.EqualTo(OpSurface.Mast));
            h.Damage(room,room.Hp-room.MaxHp/5);
            Assert.That(h.MastUpright,Is.False);
            Assert.That(At(1.52).Surface,Is.Not.EqualTo(OpSurface.Mast));
            var fallen=At(.87);
            Assert.That(fallen.Surface,Is.EqualTo(OpSurface.Mast));
            Assert.That((fallen.SurfacePoint.Rotated(68)+foot-fallen.Local).Length,Is.LessThan(1e-7));
            h.Damage(room,room.Hp);
            Assert.That(At(.87).Surface,Is.Not.EqualTo(OpSurface.Mast));
        }

        [Test]
        public void OldCampaignKeepsItsOwnGeometryAndRejectsUnknownRevisions()
        {
            Assert.That(OperationRun.TryRestore(OriginalFront,out var old),Is.True);
            Assert.That(old.Save(),Is.EqualTo(OriginalFront));
            Assert.That(old.Player.DetailedMounts,Is.False);
            Assert.That(Shell(old.Player,0,-2.3).StationId,Is.Zero);
            var current=OperationRun.Front(OpFrame.Tracked).Save();
            Assert.That(OperationRun.TryRestore(current,out var fresh),Is.True);
            Assert.That(fresh.Player.DetailedMounts,Is.True);
            Assert.That(Shell(fresh.Player,0,-2.3).StationId,Is.EqualTo(-1));
            Assert.That(OperationRun.TryRestore(current.Replace(",0,1\n",",0,91\n"),out _),Is.False);
            Assert.That(OperationRun.TryRestore(current.Replace("BM2,","BM1,"),out _),Is.False);
            Assert.That(old.Depart(OpPlace.Patrol,ConvoyRoute.Road) && old.Arrive(),Is.True);
            Assert.That(OperationRun.TryRestore(old.Save(),out var again),Is.True);
            Assert.That(again.Player.DetailedMounts,Is.False);
            Assert.That(again.Save(),Is.EqualTo(old.Save()));
        }

        [Test]
        public void ReplayReconstructsTheActualBarrelContactWithoutWritingTransforms()
        {
            var run=OperationRun.Front(OpFrame.Tracked);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road) && run.Arrive(),Is.True);
            var b=run.Battle;
            var cmd=b.InitialOrder;
            cmd.Fire=OpFire.Ready;
            for(int i=0;i<20 && run.Stage==OpStage.Battle;i++)
            {
                Assert.That(run.Issue(b.Time,cmd),Is.True);
                while(b.Active) Assert.That(run.Step(b.Time),Is.True);
                cmd.Scout=ScoutOrder.Keep;
                if(run.Player.Scars.Any(s=>s.Surface==OpSurface.Barrel)) break;
            }
            Assert.That(run.Player.Scars.Any(s=>s.Surface==OpSurface.Barrel),Is.True);
            var data=run.Save();
            Assert.That(OperationRun.TryRestore(data,out var copy),Is.True);
            Assert.That(copy.Save(),Is.EqualTo(data));
            static object Frame(OpScar s)=>(s.StationId,s.Surface,s.SurfacePoint,s.SurfaceDirection,
                s.SurfaceNormal,s.SurfaceDepth,s.Tick);
            Assert.That(copy.Player.Scars.Select(Frame),Is.EqualTo(run.Player.Scars.Select(Frame)));
        }
    }
}
