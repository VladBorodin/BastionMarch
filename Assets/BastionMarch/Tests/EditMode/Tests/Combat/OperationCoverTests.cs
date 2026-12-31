using System.Linq;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationCoverTests
    {
        private static OpContact First(OpTrajectory shot, OpPose target)
        {
            Assert.That(shot.Valid, Is.True, shot.Error);
            for (int age = 0; age < shot.Duration; age++)
            {
                var hit = OperationBallistics.Trace(shot, age, target, field: true);
                if (hit.Ended) return hit;
            }
            Assert.Fail("Unresolved flight");
            return default;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ParapetScreensLowFireEvenForAnAlreadyLaunchedBeam(bool east)
        {
            var h = OperationHull.Front(OpFrame.Tracked);
            var source = new OpPose(h, east ? 3000 : 2000, east);
            var target = new OpPose(OperationHull.Front(OpFrame.Walker), east ? 2200 : 2800, !east);
            var low = new OpPoint(target.X, 2.5);
            var blindPath = OperationBallistics.Aim(source, low, RangeWeapon.ContinuousLaser);
            var before = target.Hull.Integrity;
            var ground = First(blindPath, target);
            Assert.That(ground.HitCover, Is.True);
            Assert.That(ground.Hit, Is.False);
            Assert.That(ground.Point.X, Is.EqualTo(east ? OpField.Cover[1].Right :
                OpField.Cover[0].Left).Within(1e-6));
            Assert.That(target.Hull.Integrity, Is.EqualTo(before));
            var blocked = OperationBallistics.Aim(source, low, RangeWeapon.ContinuousLaser, field: true, station: h.Bow);
            Assert.That(blocked.Error, Is.EqualTo("op.blocked"));
            var clear = OperationBallistics.Aim(source, new OpPoint(target.X, 7),
                RangeWeapon.ContinuousLaser, field: true, station: h.Bow);
            var contact = First(clear, target);
            Assert.That(contact.Hit && !contact.HitCover, Is.True);
            Assert.That(contact.Local.X, Is.GreaterThan(target.Hull.Width / 2));
            var arc = OperationBallistics.Aim(source, low, RangeWeapon.Standard, 65, field: true, station: h.Roof);
            Assert.That(First(arc, target).Hit, Is.True);
        }

        [Test]
        public void ABeamMissingTheCommandedPointStopsAtTheFirstSolidBarrierBehindIt()
        {
            var h = OperationHull.Front(OpFrame.Gravity);
            var source = new OpPose(h, 2100);
            var shot = OperationBallistics.Aim(source, new OpPoint(2400, 3), RangeWeapon.Laser,
                field: true, station: h.Bow);
            Assert.That(shot.Valid && shot.HitsCover, Is.True);
            Assert.That(shot.At(shot.Duration).X, Is.EqualTo(OpField.Cover[0].Left).Within(1e-5));
            Assert.That(shot.AimTime, Is.LessThan(shot.Duration));
            var target = new OpPose(OperationHull.Front(OpFrame.Walker), 2810, true);
            var contact = First(shot, target);
            Assert.That(contact.HitCover && !contact.Hit, Is.True);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        [TestCase(OpFrame.Base)]
        public void BothBanksHaveClearForwardDefenceAndRearSectorsWhereFitted(OpFrame frame)
        {
            var h = OperationHull.Front(frame);
            foreach (bool east in new[] { false, true })
            {
                var source = new OpPose(h, east ? 3000 : 2000, east);
                foreach (var post in h.Posts.Where(p => p.Light))
                {
                    bool rear = post.Id == 3;
                    int sign = east == rear ? 1 : -1;
                    foreach (int d in new[] { 95, 160, 260 })
                    {
                        var aim = new OpPoint(source.X + sign * d, 1);
                        var shot = OperationBallistics.Aim(source, aim, RangeWeapon.MachineGun,
                            field: true, station: post);
                        Assert.That(shot.Valid, Is.True, $"{post.Id} at {d} m, {shot.Error}");
                        Assert.That((shot.At(shot.AimTime) - aim).Length, Is.LessThan(1e-6));
                        Assert.That(shot.LocalAngle > 90, Is.EqualTo(rear));
                    }
                }
            }
        }

        [TestCase(2)]
        [TestCase(4)]
        public void AuxiliaryEquipmentIsDamagedOnceWithoutDebitingTheMainMount(int index)
        {
            var src = new OpPose(OperationHull.Front(OpFrame.Tracked), 1400);
            var h = OperationHull.Front(OpFrame.Tracked);
            var tgt = new OpPose(h, 3200, true);
            var post = h.Posts[index];
            var shot = OperationBallistics.Aim(src, tgt.World(post.Pivot), RangeWeapon.Piercing, 65,
                field: true, station: src.Hull.Roof);
            var contact = First(shot, tgt);
            Assert.That(contact.StationId, Is.EqualTo(index));
            var before = post.Hp;
            var result = OperationBallistics.Apply(h, contact, shot.Weapon);
            Assert.That(result.GearDamage, Is.Positive);
            Assert.That(before - post.Hp, Is.EqualTo(result.GearDamage));
            Assert.That(h.Roof.Hp, Is.EqualTo(100));
            Assert.That(h.Bow.Hp, Is.EqualTo(100));
            OperationBallistics.Apply(h, contact, shot.Weapon);
            Assert.That(before - post.Hp, Is.EqualTo(result.GearDamage));
        }

        [Test]
        public void MountCannotFireUnsupportedWeaponsOrBorrowPositionFromAnotherHull()
        {
            var h = OperationHull.Front(OpFrame.Tracked);
            var other = OperationHull.Front(OpFrame.Tracked);
            var aim = new OpPoint(2150, 6);
            var pos = new OpPose(h, 1900);
            Assert.That(OperationBallistics.Aim(pos, aim, RangeWeapon.Plasma, field: true, station: h.Bow).Error,
                Is.EqualTo("op.mount"));
            Assert.That(OperationBallistics.Aim(pos, aim, RangeWeapon.Standard, field: true, station: other.Roof).Error,
                Is.EqualTo("op.mount"));
        }
    }
}
