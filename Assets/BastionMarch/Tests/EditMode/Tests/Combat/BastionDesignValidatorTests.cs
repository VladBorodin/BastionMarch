using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BastionDesignValidatorTests
    {
        private static bool Has(BastionDesignReport report, BastionDesignIssueCode code) =>
            report.Issues.Any(i => i.Code == code);

        private static BastionFireRequirement Gun(ReferenceBattery rig, Brigade crew, int shots = 1) =>
            new BastionFireRequirement(rig.Gun.Id, "projectile", crew.Id, shots, rig.Package, rig.Line);

        private static BastionFireRequirement Beam(ReferenceBattery rig, Brigade crew) =>
            new BastionFireRequirement(rig.Beam.Id, "beam", crew.Id, 1);

        [TestCase(false)]
        [TestCase(true)]
        public void BothReferenceMissionsIncludeTheFifthSalvoWithoutIssuingOrders(bool mobile)
        {
            var rig = new ReferenceBattery(mobile);
            var gun = rig.Assign(rig.Quarters, BrigadeType.Gunner, 1);
            var beam = rig.Assign(rig.Quarters, BrigadeType.Gunner, 2);
            var engineers = rig.Assign(rig.Generator, BrigadeType.Engineer, 3);
            var logistics = rig.Assign(rig.Store, BrigadeType.Logistics, 4);
            for (int i = 0; i < rig.Drives.Length; i++)
            {
                var mechanics = rig.Assign(rig.Drives[i], BrigadeType.Mechanic, 5 + i, 50);
                Assert.That(rig.Hull.TryStartBrigadeWork(mechanics.Id).IsSuccess, Is.True);
            }
            var orders = new[] { Gun(rig, gun, 5), Beam(rig, beam) };
            var posts = new[]
            {
                new BastionPostRequirement(rig.Generator.Id, engineers.Id, WorkType.Engineering),
                new BastionPostRequirement(rig.Store.Id, logistics.Id, WorkType.Logistics)
            };
            var mission = new BastionMission(rig.Quarters.Id, orders, posts, mobile, 180000, 100, 4);
            orders[1] = orders[0];
            for (int i = 0; i < 2; i++)
            {
                var report = BastionDesignValidator.Assess(rig.Hull, mission);
                Assert.That(report.CanApply && report.CanDeploy, Is.True,
                    string.Join(", ", report.Issues.Select(issue => issue.Code)));
                Assert.That(report.Power.PowerReserve, Is.EqualTo(mobile ? 9 : 17));
                Assert.That(report.Load?.CanCarryNow ?? false, Is.EqualTo(mobile));
                Assert.That(Has(report, BastionDesignIssueCode.OverNominalAccommodation), Is.EqualTo(mobile));
                Assert.That(Has(report, BastionDesignIssueCode.UnsafeQuarters), Is.True);
                Assert.That(rig.Gun.WeaponMounts.Single().Magazine.RemainingRounds, Is.EqualTo(8));
                Assert.That(rig.Store.AmmoStorage.GetFullPackageCount(rig.Package.Id), Is.EqualTo(1));
                Assert.That(rig.Quarters.OccupyingBrigadeIds, Is.EquivalentTo(new[] { gun.Id, beam.Id }));
            }
        }

        [Test]
        public void MissingResupplyOnlyBlocksTheLongerMission()
        {
            var rig = new ReferenceBattery();
            var crew = rig.Assign(rig.Gun, BrigadeType.Gunner, 1);
            BastionDesignReport Check(int count) => BastionDesignValidator.Assess(rig.Hull,
                new BastionMission(rig.Quarters.Id, new[]
                {
                    new BastionFireRequirement(rig.Gun.Id, "projectile", crew.Id, count)
                }, maxTravelPhases: 0));
            Assert.That(Check(4).CanDeploy, Is.True);
            var report = Check(5);
            Assert.That(report.CanApply && !report.CanDeploy, Is.True);
            var issue = report.Issues.Single(i => i.FireCode == BastionFireIssueCode.MissingResupply);
            Assert.That(issue.Cell, Is.EqualTo(rig.Gun.Position));
            Assert.That(issue.ModuleId, Is.EqualTo(rig.Gun.Id));
        }

        [Test]
        public void PredictedBlackoutDoesNotMutateTheExistingGrantOrBlockMechanicalFire()
        {
            var rig = new ReferenceBattery();
            var crew = rig.Assign(rig.Quarters, BrigadeType.Gunner, 1);
            rig.Generator.SetPowerMode(ModulePowerMode.Offline);
            var before = rig.Vent.EffectivePowerMode;
            BastionDesignReport Check(BastionFireRequirement weapon) => BastionDesignValidator.Assess(rig.Hull,
                new BastionMission(rig.Quarters.Id, new[] { weapon }));
            var report = Check(Beam(rig, crew));
            Assert.That(report.CanDeploy, Is.False);
            Assert.That(report.Issues.Any(i => i.FireCode == BastionFireIssueCode.InsufficientGridReserve), Is.True);
            Assert.That(Has(report, BastionDesignIssueCode.InsufficientVentilation), Is.True);
            Assert.That(Check(Gun(rig, crew)).CanDeploy, Is.True);
            Assert.That(rig.Vent.EffectivePowerMode, Is.EqualTo(before));
        }

        [Test]
        public void BlockedLadderClosedDoorAndReopenedDetourUseTheCurrentGraph()
        {
            var rig = new ReferenceBattery();
            var crew = rig.Assign(rig.Quarters, BrigadeType.Gunner, 1);
            var mission = new BastionMission(rig.Quarters.Id, new[] { Gun(rig, crew) });
            rig.GunLadder.SetState(ModulePassageState.Blocked);
            var blocked = BastionDesignValidator.Assess(rig.Hull, mission);
            Assert.That(blocked.CanApply && !blocked.CanDeploy, Is.True);
            var issue = blocked.Issues.Single(i => i.Code == BastionDesignIssueCode.NoRoute);
            Assert.That(issue.PassageId, Is.EqualTo(rig.GunLadder.Id).Or.EqualTo(rig.StoreDoor.Id));
            rig.StoreDoor.SetState(ModulePassageState.Open);
            Assert.That(BastionDesignValidator.Assess(rig.Hull, mission).CanDeploy, Is.True);
            Assert.That(blocked.CanDeploy, Is.False);
        }

        [Test]
        public void OriginalSketchIdentifiesTheGapAndDoesNotCertifyStandaloneTraversalForBattle()
        {
            var rig = new ReferenceBattery(original: true);
            var crew = rig.Assign(rig.Quarters, BrigadeType.Gunner, 1);
            var report = BastionDesignValidator.Assess(rig.Hull,
                new BastionMission(rig.Quarters.Id, new[] { Gun(rig, crew) }));
            var issue = report.Issues.Single(i => i.Code == BastionDesignIssueCode.RequiresCompartmentRoute);
            Assert.That(report.CanApply && !report.CanDeploy, Is.True);
            Assert.That(issue.Cell, Is.EqualTo(new GridPosition(3, 1)));
            Assert.That(issue.ModuleId, Is.EqualTo(rig.Gun.Id));
        }

        [Test]
        public void SimultaneousDutiesCannotShareABrigadeAndTravelCountsInPhases()
        {
            var rig = new ReferenceBattery();
            var crew = rig.Assign(rig.Quarters, BrigadeType.Gunner, 1);
            var report = BastionDesignValidator.Assess(rig.Hull, new BastionMission(rig.Quarters.Id,
                new[] { Gun(rig, crew), Beam(rig, crew) }, maxTravelPhases: 3));
            Assert.That(report.CanDeploy, Is.False);
            Assert.That(Has(report, BastionDesignIssueCode.BrigadeConflict), Is.True);
            var late = report.Issues.Single(i => i.Code == BastionDesignIssueCode.TravelTooLong);
            Assert.That(late.RequiredTravelPhases, Is.EqualTo(4));
            Assert.That(late.Cell, Is.EqualTo(rig.Gun.Position));
        }

        [Test]
        public void EngineeringMinimumUsesOnlyTheCombinedEffectiveWorkersAssignedToThePost()
        {
            var rig = new ReferenceBattery();
            var first = rig.Assign(rig.Generator, BrigadeType.Recruit, 1, 50);
            var second = rig.Assign(rig.Quarters, BrigadeType.Recruit, 2, 50);
            var third = rig.Assign(rig.Quarters, BrigadeType.Recruit, 3, 50);
            rig.Assign(rig.Generator, BrigadeType.Engineer, 4, 50); // Present but has no duty.
            BastionDesignReport Check(params Brigade[] crews) =>
                BastionDesignValidator.Assess(rig.Hull, new BastionMission(rig.Quarters.Id,
                    posts: crews.Select(c => new BastionPostRequirement(rig.Generator.Id, c.Id, WorkType.Engineering))));

            var one = Check(first);
            Assert.That(one.CanDeploy, Is.False, "0.9 effective workers, two required");
            var issue = one.Issues.Single(i => i.Code == BastionDesignIssueCode.InsufficientPersonnel);
            Assert.That(issue.BrigadeId, Is.EqualTo(first.Id));
            Assert.That(issue.ModuleId, Is.EqualTo(rig.Generator.Id));
            Assert.That(Check(first, second).CanDeploy, Is.False, "1.8 effective workers");
            Assert.That(Check(first, second, third).CanDeploy, Is.True, "2.7 effective workers");
            Assert.That(rig.Generator.WorkingBrigadeIds, Is.Empty);
        }

        [Test]
        public void TwoDutiesInTheSameWorkshopCannotBorrowEachOthersCrew()
        {
            var rig = new ReferenceBattery();
            var team = rig.Assign(rig.Shops, BrigadeType.Recruit, 1, 50);
            var mechanic = rig.Assign(rig.Shops, BrigadeType.Mechanic, 2, 50);
            BastionDesignReport Check(Brigade repair, Brigade help) =>
                BastionDesignValidator.Assess(rig.Hull, new BastionMission(rig.Shops.Id, posts: new[]
                {
                    new BastionPostRequirement(rig.Shops.Id, repair.Id, WorkType.Mechanical),
                    new BastionPostRequirement(rig.Shops.Id, help.Id, WorkType.General)
                }));
            Assert.That(Has(Check(team, mechanic), BastionDesignIssueCode.InsufficientPersonnel), Is.True);
            Assert.That(Check(mechanic, team).CanDeploy, Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AnUnavailablePostCannotBeCertifiedByAFullCrew(bool destroyed)
        {
            var rig = new ReferenceBattery();
            var crew = rig.Assign(rig.Generator, BrigadeType.Engineer, 1, 50);
            var task = new BastionMission(rig.Quarters.Id, posts: new[]
                { new BastionPostRequirement(rig.Generator.Id, crew.Id, WorkType.Engineering) });
            Assert.That(BastionDesignValidator.Assess(rig.Hull, task).CanDeploy, Is.True);
            if (destroyed)
                rig.Generator.ApplyDamage(rig.Generator.CurrentDurability);
            else
                rig.Generator.SetControlState(ModuleControlState.Contested);
            var report = BastionDesignValidator.Assess(rig.Hull, task);
            Assert.That(report.CanDeploy, Is.False);
            Assert.That(Has(report, BastionDesignIssueCode.PostUnavailable), Is.True);
        }

        [Test]
        public void PartialGunCrewMayFireEvenBelowTheRoutineGunneryMinimum()
        {
            var rig = new ReferenceBattery();
            var crew = new Brigade(1, BrigadeType.Recruit, 1, 3, 50);
            Assert.That(rig.Hull.TryAddBrigade(crew), Is.True);
            Assert.That(rig.Hull.TryDeployBrigadeToModule(crew.Id, rig.Gun.Id).IsSuccess, Is.True);
            var routine = new BastionMission(rig.Quarters.Id,
                posts: new[] { new BastionPostRequirement(rig.Gun.Id, crew.Id, WorkType.Gunnery) });
            Assert.That(BastionDesignValidator.Assess(rig.Hull, routine).CanDeploy, Is.False);
            var fire = new BastionMission(rig.Quarters.Id, new[] { Gun(rig, crew) });
            Assert.That(BastionDesignValidator.Assess(rig.Hull, fire).CanDeploy, Is.True);
        }

        [Test]
        public void InvalidManualTransitionPreventsApplicationAndIdentifiesTheVertex()
        {
            var hull = new ReferenceBattery().Hull;
            var corner = new GridPosition(3, 1);
            var report = BastionDesignValidator.Assess(hull, transitions: new[] { new ArmorTransition(corner, 1, 1) });
            var issue = report.Issues.Single(i => i.ContourCode == ArmorContourIssueCode.MissingCorner);
            Assert.That(issue.ContourCorner, Is.EqualTo(corner));
            Assert.That(report.CanApply, Is.False);
        }

        [Test]
        public void MissingReferencesAndInvalidJobsFailClosed()
        {
            var rig = new ReferenceBattery();
            var report = BastionDesignValidator.Assess(rig.Hull, new BastionMission(Guid.Empty,
                new[] { new BastionFireRequirement(rig.Beam.Id, "beam", Guid.Empty, 1) },
                new[] { new BastionPostRequirement(rig.Vent.Id, Guid.Empty, WorkType.Gunnery) }));
            Assert.That(report.CanApply && !report.CanDeploy, Is.True);
            Assert.That(Has(report, BastionDesignIssueCode.InvalidMuster), Is.True);
            Assert.That(Has(report, BastionDesignIssueCode.MissingBrigade), Is.True);
            Assert.That(Has(report, BastionDesignIssueCode.InvalidPost), Is.True);
            Assert.That(BastionDesignValidator.Assess(rig.Hull).CanDeploy, Is.False);
            Assert.That(BastionDesignValidator.Assess(rig.Hull, new BastionMission(rig.Quarters.Id)).CanDeploy,
                Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissingMountOrDriveIsAConstructionErrorEvenWithoutAnOrder(bool drive)
        {
            var rig = new ReferenceBattery(mobile: true);
            var moduleId = drive ? rig.Drives[0].Id : rig.Gun.Id;
            var mount = rig.Hull.ExteriorAttachments.Single(a => a.SocketBinding.ModuleId == moduleId);
            Assert.That(rig.Hull.TryRemoveExteriorAttachment(mount.Id, out _), Is.True);
            var report = BastionDesignValidator.Assess(rig.Hull);
            Assert.That(report.CanApply, Is.False);
            Assert.That(report.MissionChecked, Is.False);
            Assert.That(report.Issues.Single(i => i.Code == BastionDesignIssueCode.MissingExteriorConnection)
                .ModuleId, Is.EqualTo(moduleId));
        }

        [Test]
        public void CurrentTractionDoesNotReplaceTheExplicitGrossLoadCheck()
        {
            var rig = new ReferenceBattery(mobile: true);
            BastionDesignReport Check(long kg) => BastionDesignValidator.Assess(rig.Hull,
                new BastionMission(rig.Quarters.Id, requireMovement: true, grossMassKg: kg,
                    kilogramsPerHorsePower: 100));
            Assert.That(Has(Check(0), BastionDesignIssueCode.MissingLoadData), Is.True);
            Assert.That(Has(Check(1), BastionDesignIssueCode.InvalidGrossMass), Is.True);
            Assert.That(Has(Check(240001), BastionDesignIssueCode.ExceedsDesignLoad), Is.True);
            Assert.That(Has(Check(120000), BastionDesignIssueCode.InsufficientTraction), Is.True);
            var crew = rig.Assign(rig.Drives[0], BrigadeType.Mechanic, 1, 50);
            Assert.That(rig.Hull.TryStartBrigadeWork(crew.Id).IsSuccess, Is.True);
            Assert.That(Check(120000).CanDeploy, Is.True);
            Assert.That(Check(120001).CanDeploy, Is.False);
        }

        [Test]
        public void TwoShortShaftsCannotSubstituteForOneFullHeightShaft()
        {
            var hull = new Bastion("Shafts", 4, 3);
            var shaft = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.TwoDeckCargoShaft);
            Assert.That(hull.TryInstallModule(shaft, new GridPosition(0, 0)).IsSuccess, Is.True);
            Assert.That(hull.TryInstallModule(shaft, new GridPosition(2, 1)).IsSuccess, Is.True);
            Assert.That(Has(BastionDesignValidator.Assess(hull), BastionDesignIssueCode.MissingShaft), Is.True);
            var full = new ModuleDefinition("tall.shaft", shaft.NameLocalizationKey, shaft.Category, shaft.Type,
                new GridSize(1, 3), 1, 1, 100, 60, 25, 0, 0, 0, shaft.CrewRequirement, null);
            Assert.That(hull.TryInstallModule(full, new GridPosition(3, 0)).IsSuccess, Is.True);
            var catalog = new ModuleDefinitionCatalog(new[] { shaft, full });
            Assert.That(BastionDesignValidator.Assess(hull, catalog: catalog).CanApply, Is.True);
        }

        [Test]
        public void DisconnectedMaskAndOversizedPreviewDoNotPassAsValidDesigns()
        {
            var mask = new BastionHullMask(3, 1, new[] { default(GridPosition), new GridPosition(2, 0) });
            var hull = new Bastion("Split", 3, 1, mask);
            var split = BastionDesignValidator.Assess(hull, profile: ArmorSlopeProfile.Square);
            Assert.That(split.Contour.Profile, Is.EqualTo(ArmorSlopeProfile.Square));
            Assert.That(split.CanApply, Is.False);
            Assert.That(Has(split, BastionDesignIssueCode.DisconnectedHull), Is.True);
            var large = BastionDesignValidator.Assess(new Bastion("Large", int.MaxValue, 1));
            Assert.That(large.CanApply, Is.False);
            Assert.That(large.Issues.Single().ContourCode, Is.EqualTo(ArmorContourIssueCode.PreviewTooLarge));
        }

        [Test]
        public void DuplicatedCatalogIdentityCannotConcealAChangedGenerator()
        {
            var source = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.StandardGeneratorRoom);
            var altered = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.MassKg, source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption, source.ActivePowerConsumption,
                source.HeatGeneration, source.CrewRequirement, new[] { new PowerGenerationFeatureDefinition(999, 18) });
            var hull = new Bastion("Generator", 2, 1);
            Assert.That(hull.TryInstallModule(altered, default).IsSuccess, Is.True);
            var report = BastionDesignValidator.Assess(hull);
            Assert.That(report.CanApply, Is.False);
            Assert.That(Has(report, BastionDesignIssueCode.DefinitionMismatch), Is.True);
        }
    }
}
