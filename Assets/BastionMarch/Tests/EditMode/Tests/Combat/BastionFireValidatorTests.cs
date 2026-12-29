using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using NUnit.Framework;
using Issue = BastionMarch.Simulation.Bastions.BastionFireIssueCode;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BastionFireValidatorTests
    {
        private static BastionFireRequirement Gun(ReferenceBattery rig, int shots, bool supply = true) =>
            new BastionFireRequirement(rig.Gun.Id, "projectile", Guid.Empty, shots,
                supply ? rig.Package : null, supply ? rig.Line : null);

        private static void Check(ReferenceBattery rig, long reserve, Issue expected, Guid moduleId,
            params BastionFireRequirement[] orders)
        {
            var issues = new List<(Issue Code, Guid ModuleId)>();
            BastionFireValidator.Assess(rig.Hull, orders, reserve, (code, id) => issues.Add((code, id)));
            if (expected == Issue.None)
                Assert.That(issues, Is.Empty);
            else
                Assert.That(issues.Single(), Is.EqualTo((expected, moduleId)));
        }

        [TestCase(4, false, Issue.None)]
        [TestCase(5, false, Issue.MissingResupply)]
        [TestCase(5, true, Issue.None)]
        [TestCase(8, true, Issue.None)]
        [TestCase(9, true, Issue.InsufficientStock)]
        [TestCase(int.MaxValue, true, Issue.InsufficientStock)]
        public void SeriesCountsActionsAndLeavesTheFullMagazineAndStockUntouched(int shots, bool supply, Issue issue)
        {
            var rig = new ReferenceBattery();
            var request = Gun(rig, shots, supply);
            Check(rig, 0, issue, rig.Gun.Id, request);
            Check(rig, 0, issue, rig.Gun.Id, request);
            Assert.That(rig.StoreDoor.State, Is.EqualTo(ModulePassageState.Closed));
            Assert.That(rig.Gun.WeaponMounts.Single().Magazine.RemainingRounds, Is.EqualTo(8));
            Assert.That(rig.Store.AmmoStorage.GetFullPackageCount(rig.Package.Id), Is.EqualTo(1));
            Assert.That(rig.Line.IsOperational, Is.True);
        }

        [Test]
        public void BrokenLineOnlyMattersOnceTheMagazineWouldRunOut()
        {
            var rig = new ReferenceBattery();
            Assert.That(rig.Line.TryDamage(), Is.True);
            int repair = rig.Line.RemainingRepairWorkPhases;
            Check(rig, 0, Issue.None, rig.Gun.Id, Gun(rig, 4));
            Check(rig, 0, Issue.DamagedFeedLine, rig.Gun.Id, Gun(rig, 5));
            Assert.That(rig.Line.RemainingRepairWorkPhases, Is.EqualTo(repair));
        }

        [Test]
        public void EmptyAndRemovedStoresHaveDifferentCauses()
        {
            var rig = new ReferenceBattery();
            Assert.That(rig.Store.AmmoStorage.TryWithdrawFullPackages(rig.Package.Id, 1), Is.True);
            Check(rig, 0, Issue.InsufficientStock, rig.Gun.Id, Gun(rig, 5));
            Assert.That(rig.Hull.TryRemoveModule(rig.Store.Id, out _), Is.True);
            Check(rig, 0, Issue.SourceUnavailable, rig.Gun.Id, Gun(rig, 5));
        }

        [Test]
        public void FeedMustReachTheNamedMountAndCrossExistingModules()
        {
            var rig = new ReferenceBattery();
            var wrongKey = new AmmoFeedLineState(new AmmoFeedLineDefinition("other",
                rig.Store.Id, rig.Gun.Id, "beam", rig.Line.Definition.RouteCells, 1, 2));
            var crossing = new AmmoFeedLineState(new AmmoFeedLineDefinition("via generator",
                rig.Store.Id, rig.Gun.Id, "projectile", new[]
                {
                    new GridPosition(6, 0), new GridPosition(6, 1),
                    new GridPosition(7, 1), new GridPosition(7, 0)
                }, 1, 2));
            BastionFireRequirement Via(AmmoFeedLineState line) =>
                new BastionFireRequirement(rig.Gun.Id, "projectile", Guid.Empty, 5, rig.Package, line);

            Check(rig, 0, Issue.InvalidFeedRoute, rig.Gun.Id, Via(wrongKey));
            Check(rig, 0, Issue.None, rig.Gun.Id, Via(crossing));
            Assert.That(rig.Hull.TryRemoveModule(rig.Generator.Id, out _), Is.True);
            Check(rig, 0, Issue.InvalidFeedRoute, rig.Gun.Id, Via(crossing));
        }

        [Test]
        public void WholePackagesCannotBeCombinedAcrossAStrandedRound()
        {
            var rig = new ReferenceBattery();
            var magazine = rig.Gun.WeaponMounts.Single().Magazine;
            Assert.That(magazine.TryConsumeRounds(1), Is.True);
            Check(rig, 0, Issue.None, rig.Gun.Id, Gun(rig, 3));
            Check(rig, 0, Issue.MagazineRemainder, rig.Gun.Id, Gun(rig, 4));
            Assert.That(magazine.TryConsumeRounds(7), Is.True);
            Check(rig, 0, Issue.None, rig.Gun.Id, Gun(rig, 4));
            Check(rig, 0, Issue.InsufficientStock, rig.Gun.Id, Gun(rig, 5));
            Assert.That(magazine.RemainingRounds, Is.Zero);
        }

        [Test]
        public void AShortPackageCanSupplyTheLastShotButMayBlockANewPackage()
        {
            var rig = new ReferenceBattery();
            var three = new AmmoPackageDefinition("three", rig.Package.Ammunition,
                3, 3, 3, 0, rig.Package.FeedFormatId);
            Assert.That(rig.Store.AmmoStorage.TryStoreFullPackages(three, 2), Is.True);
            BastionFireRequirement With(int shots) =>
                new BastionFireRequirement(rig.Gun.Id, "projectile", Guid.Empty, shots, three, rig.Line);
            Check(rig, 0, Issue.None, rig.Gun.Id, With(5));
            Check(rig, 0, Issue.MagazineRemainder, rig.Gun.Id, With(6));
        }

        [Test]
        public void SameIdCannotStandInForTheStockedDefinition()
        {
            var rig = new ReferenceBattery();
            var other = StandardArmamentDefinitions.CreateProjectilePackage();
            Assert.That(other.Id, Is.EqualTo(rig.Package.Id));
            Check(rig, 0, Issue.IncompatiblePackage, rig.Gun.Id,
                new BastionFireRequirement(rig.Gun.Id, "projectile", Guid.Empty, 5, other, rig.Line));
        }

        [Test]
        public void FeedMustAcceptTheActualPackageAndOutputVolume()
        {
            var rig = new ReferenceBattery();
            var wrong = new AmmoPackageDefinition("belt", rig.Package.Ammunition, 8, 8, 8, 0, "belt");
            var huge = new AmmoPackageDefinition("large", rig.Package.Ammunition, 8, 25, 8, 0, rig.Package.FeedFormatId);
            Assert.That(rig.Store.AmmoStorage.TryStoreFullPackages(wrong, 1), Is.True);
            Assert.That(rig.Store.AmmoStorage.TryStoreFullPackages(huge, 1), Is.True);
            Check(rig, 0, Issue.IncompatiblePackage, rig.Gun.Id,
                new BastionFireRequirement(rig.Gun.Id, "projectile", Guid.Empty, 5, wrong, rig.Line));
            Check(rig, 0, Issue.PackageExceedsThroughput, rig.Gun.Id,
                new BastionFireRequirement(rig.Gun.Id, "projectile", Guid.Empty, 5, huge, rig.Line));
        }

        [Test]
        public void NeitherLoadedNorStockedRoundsMayChangeTheDeliveryMode()
        {
            var rig = new ReferenceBattery();
            var round = new AmmunitionDefinition("other", rig.Package.Ammunition.CompatibilityKey, 1, 1, 0,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 20m));
            var package = new AmmoPackageDefinition("other", round, 8, 8, 8, 0, rig.Package.FeedFormatId);
            Assert.That(rig.Store.AmmoStorage.TryStoreFullPackages(package, 1), Is.True);
            Check(rig, 0, Issue.IncompatiblePackage, rig.Gun.Id,
                new BastionFireRequirement(rig.Gun.Id, "projectile", Guid.Empty, 5, package, rig.Line));
            var magazine = rig.Gun.WeaponMounts.Single().Magazine;
            Assert.That(magazine.TryConsumeRounds(8), Is.True);
            Assert.That(magazine.TryInstallFullPackage(package), Is.True);
            Check(rig, 0, Issue.IncompatiblePackage, rig.Gun.Id, Gun(rig, 1));
        }

        [Test]
        public void MissingDuplicateDetachedAndCriticallyDamagedMountsAreRejected()
        {
            var rig = new ReferenceBattery();
            Guid other = Guid.NewGuid();
            Check(rig, 0, Issue.ModuleMissing, other,
                new BastionFireRequirement(other, "projectile", Guid.Empty, 1));
            Check(rig, 0, Issue.MountMissing, rig.Gun.Id,
                new BastionFireRequirement(rig.Gun.Id, "beam", Guid.Empty, 1));
            Check(rig, 0, Issue.DuplicateMount, rig.Gun.Id, Gun(rig, 4), Gun(rig, 4));
            Detach(rig, rig.Gun);
            Check(rig, 0, Issue.ExteriorConnectionMissing, rig.Gun.Id, Gun(rig, 1));
            rig.Beam.ApplyDamage(75);
            Check(rig, 1, Issue.WeaponUnavailable, rig.Beam.Id,
                new BastionFireRequirement(rig.Beam.Id, "beam", Guid.Empty, 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LossOfPowerAffectsOnlyTheBeamInCombinedOrders(bool mobile)
        {
            var rig = new ReferenceBattery(mobile);
            var beam = new BastionFireRequirement(rig.Beam.Id, "beam", Guid.Empty, 5);
            var gun = Gun(rig, 5);
            Check(rig, rig.Hull.PreviewPowerDistribution().PowerReserve, Issue.None, rig.Beam.Id, gun, beam);
            rig.Generator.SetPowerMode(ModulePowerMode.Offline);
            Check(rig, rig.Hull.PreviewPowerDistribution().PowerReserve, Issue.InsufficientGridReserve,
                rig.Beam.Id, gun, beam);
            Assert.That(rig.Beam.WeaponMounts.Single().RecordedShotCount, Is.Zero);
        }

        [Test]
        public void TwoBeamsShareOneFirstSalvoReserveAcrossDifferentMounts()
        {
            var rig = new ReferenceBattery();
            var second = Replace(rig, rig.Gun, rig.Beam.Definition);
            var a = new BastionFireRequirement(rig.Beam.Id, "beam", Guid.Empty, 5);
            var b = new BastionFireRequirement(second.Id, "beam", Guid.Empty, 5);
            Check(rig, 1, Issue.None, rig.Beam.Id, a);
            Check(rig, 1, Issue.InsufficientGridReserve, second.Id, a, b);
            Check(rig, 2, Issue.None, second.Id, a, b);
        }

        [Test]
        public void DistinctGunsNeedDistinctFeedLinesAndEnoughPackagesForBoth()
        {
            var rig = new ReferenceBattery();
            var second = Replace(rig, rig.Beam, rig.Gun.Definition);
            BastionFireRequirement SecondGun(string lineKey)
            {
                var line = new AmmoFeedLineState(new AmmoFeedLineDefinition(lineKey,
                    rig.Store.Id, second.Id, "projectile", new[]
                    {
                        new GridPosition(6, 0), new GridPosition(6, 1), new GridPosition(7, 1)
                    }, 1, 2));
                return new BastionFireRequirement(second.Id, "projectile", Guid.Empty, 1, rig.Package, line);
            }

            var a = Gun(rig, 5);
            var b = SecondGun("upper");
            Check(rig, 0, Issue.DuplicateFeedLine, second.Id, a, SecondGun(rig.Line.Definition.LineKey));
            Check(rig, 0, Issue.InsufficientStock, second.Id, a, b);
            Check(rig, 0, Issue.InsufficientStock, rig.Gun.Id, b, a);
            Assert.That(rig.Store.AmmoStorage.TryStoreFullPackages(rig.Package, 1), Is.True);
            Check(rig, 0, Issue.None, second.Id, a, b);
            Assert.That(rig.Store.AmmoStorage.GetFullPackageCount(rig.Package.Id), Is.EqualTo(2));
        }

        private static void Detach(ReferenceBattery rig, ModuleInstance module)
        {
            var part = rig.Hull.ExteriorAttachments.Single(item => item.SocketBinding.ModuleId == module.Id);
            Assert.That(rig.Hull.TryRemoveExteriorAttachment(part.Id, out _), Is.True);
        }

        private static ModuleInstance Replace(ReferenceBattery rig, ModuleInstance original, ModuleDefinition definition)
        {
            Detach(rig, original);
            Assert.That(rig.Hull.TryRemoveModule(original.Id, out _), Is.True);
            var result = rig.Hull.TryInstallModule(definition, original.Position);
            Assert.That(result.IsSuccess, Is.True);
            var face = new BastionHullFace(original.Position, GridDirection.Right);
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var part = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, empty, empty, empty,
                new BastionExteriorSocketBinding(result.Module.Id, "front", face));
            Assert.That(rig.Hull.TryInstallExteriorAttachment(part), Is.True);
            return result.Module;
        }
    }
}
