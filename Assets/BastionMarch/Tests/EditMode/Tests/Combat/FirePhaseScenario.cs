using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    // One instance per test. Construction does not open a budget or execute a phase.
    internal sealed class FirePhaseScenario
    {
        internal BattleTurnCoordinator Battle { get; private set; }
        internal Shooter First { get; set; }
        internal Shooter Second { get; set; }
        internal BattleParticipant Target { get; set; }

        internal FirePhaseScenario()
        {
            First = CreateShooter(new Guid("10000000-0000-0000-0000-000000000001"), 100m, BattleFacing.Right);
            Second = CreateShooter(new Guid("10000000-0000-0000-0000-000000000002"), 300m, BattleFacing.Left);
            Target = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Target", new BattlePosition(500m, 0m),
                new BattleGeometry(20m, 10m, BattleFacing.Right)).WithMovementLimits(new BattleMovementLimits(100m, 50m, 0m));
        }

        internal BattleSpatialPhaseResult ResolveFire(params BattleFireSourceRequest[] sources) =>
            ResolveFireAt(Battle.CurrentTime, Array.Empty<BattleMoveRequest>(), sources);

        internal BattleSpatialPhaseResult ResolveFireAt(BattleTimeSnapshot time, BattleMoveRequest[] moves,
            BattleFireSourceRequest[] sources, BattleBrigadeTransferRequest[] transfers = null) =>
            Battle.TryResolveSpatialPhaseWithFire(time, moves, Array.Empty<BattleParticipant>(), Array.Empty<Guid>(),
                transfers ?? Array.Empty<BattleBrigadeTransferRequest>(), Array.Empty<BattleExternalEncounterRequest>(), sources);

        internal void AssertPhasePowerRejected(BattleTimeSnapshot time, Guid participantId)
        {
            var result = Battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>());
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PhasePowerBudgetIncompatible));
            Assert.That(result.FailedParticipantId, Is.EqualTo(participantId));
        }

        internal void Start(bool openBudgets = true, Action<BastionTurnSession> plan = null)
        {
            StartPlanning();
            plan?.Invoke(First.Local);
            Assert.That(Battle.TryConfirmPlanning(Battle.CurrentTime, out _), Is.True);
            if (openBudgets)
                OpenBudgets();
        }

        internal void StartPlanning(BrigadeWorkProfileCatalog profiles = null, BattleParticipant additionalParticipant = null,
            int actionPhaseCount = TurnCycle.DefaultActionPhaseCount, ulong randomSeed = 0UL)
        {
            var participants = new[] { First.Participant, Second.Participant, Target };
            if (additionalParticipant != null)
                participants = participants.Concat(new[] { additionalParticipant }).ToArray();
            Battle = new BattleTurnCoordinator(new BattleSpace(participants),
                profiles ?? InitialBrigadeWorkProfiles.CreateCatalog(), actionPhaseCount, randomSeed);
            Assert.That(Battle.TryGetLocalSession(First.Participant.Id, out First.Local), Is.True);
            Assert.That(Battle.TryGetLocalSession(Second.Participant.Id, out Second.Local), Is.True);
        }

        internal void OpenBudgets()
        {
            Assert.That(Battle.TryOpenPhaseGridEnergyBudget(Battle.CurrentTime, First.Participant.Id, out First.Budget), Is.True);
            Assert.That(Battle.TryOpenPhaseGridEnergyBudget(Battle.CurrentTime, Second.Participant.Id, out Second.Budget), Is.True);
        }

        internal BattleFirePlanEntry Entry(Shooter shooter, BattleFireOrder order = null) =>
            new BattleFirePlanEntry(shooter.Mapping, order ?? Order(shooter));

        internal void ConfirmFire(params BattleFirePlanEntry[] entries)
        {
            Assert.That(Battle.TryConfirmPlanningWithFire(Battle.CurrentTime, entries, out var failure, out var failedId), Is.True);
            Assert.That(failure, Is.EqualTo(BattleFirePlanningFailureReason.None));
            Assert.That(failedId, Is.Null);
        }

        internal void RejectPlan(BattleFirePlanningFailureReason expected, params BattleFirePlanEntry[] entries)
        {
            var time = Battle.CurrentTime;
            var space = Battle.Space;
            Assert.That(Battle.TryConfirmPlanningWithFire(time, entries, out var failure, out var failedId), Is.False);
            Assert.That(failure, Is.EqualTo(expected));
            Assert.That(failedId.HasValue, Is.True);
            Assert.That(Battle.ConfirmedFirePlan, Is.Null);
            Assert.That(First.Local.ConfirmedPlan, Is.Null);
            Assert.That(Second.Local.ConfirmedPlan, Is.Null);
            AssertUnchanged(time, space);
        }

        internal BattleFireSourceRequest[] ConfirmedSources() => Battle.CreateConfirmedFireSources(Battle.CurrentTime,
            new Dictionary<Guid, PhaseGridEnergyBudget> { { First.Participant.Id, First.Budget }, { Second.Participant.Id, Second.Budget } }).ToArray();

        internal BattleFirePhaseResult Assess(params BattleFireSourceRequest[] sources) => Battle.AssessFirePhase(Battle.CurrentTime,
            Array.Empty<BattleMoveRequest>(), sources, Array.Empty<BattleBrigadeTransferRequest>());

        internal BattleFireOrder Order(Shooter source, Guid? id = null, BattleAimTarget aim = null, int turn = 1, int phase = 1) => new BattleFireOrder(source.Participant.Id,
            new WeaponActionResourceRequest(id ?? Guid.NewGuid(), source.Gun.Id, "main", brigadeId: source.Crew.Id),
            aim ?? BattleAimTarget.AtParticipant(Target.Id, new BattlePosition(5m, 5m)), turn, phase, new BattlePosition(15m, 5m));

        internal static BattleFireSourceRequest Source(Shooter shooter, params BattleFireOrder[] orders) =>
            new BattleFireSourceRequest(shooter.Mapping, shooter.Budget, orders);

        internal void AssertUnchanged(BattleTimeSnapshot time, BattleSpace space)
        {
            Assert.That(Battle.CurrentTime, Is.SameAs(time));
            Assert.That(Battle.Space, Is.SameAs(space));
            Assert.That(Battle.IsFaulted, Is.False);
            Assert.That(First.Local.LastPhaseResult, Is.Null);
            Assert.That(Second.Local.LastPhaseResult, Is.Null);
            Assert.That(First.Mount.RecordedShotCount, Is.Zero);
            Assert.That(Second.Mount.RecordedShotCount, Is.Zero);
        }

        internal static Shooter CreateShooter(Guid id, decimal x, BattleFacing facing, bool magazine = false,
            WeaponDeliveryProfile deliveryProfile = null, WeaponDeliveryMode deliveryMode = WeaponDeliveryMode.InstantBeam,
            WeaponImpactProfile impactProfile = null, WeaponAimSector aimSector = null,
            WeaponAimModes aimModes = WeaponAimModes.PointAndArea, int aimingPhases = 0,
            WeaponAccuracyProfile accuracyProfile = null, bool exteriorWeapon = false, bool configureAnchor = true,
            bool portWeapon = false, int roundsPerShot = 100)
        {
            var bastion = new Bastion(id, "Shooter", 4, 1);
            Install(bastion, 0, new PowerGenerationFeatureDefinition(300, 0));
            var weapon = new WeaponMountFeatureDefinition("main", "test.weapon",
                deliveryProfile?.Mode ?? deliveryMode, 5, 0, aimingPhases, 1, 1, 100,
                magazine: magazine ? new WeaponMagazineDefinition("caliber.test", "test-box", 2000, roundsPerShot) : null,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid, deliveryProfile: deliveryProfile,
                impactProfile: impactProfile, aimSector: aimSector, aimModes: aimModes,
                accuracyProfile: accuracyProfile);
            var features = new List<IModuleFeatureDefinition> { weapon };
            if (exteriorWeapon)
                features.Add(new ExteriorSocketFeatureDefinition("roof",
                    portWeapon ? ExteriorSocketFunction.WeaponPort : ExteriorSocketFunction.WeaponMount,
                    new GridPosition(0, 0), GridDirection.Up, "main",
                    configureAnchor ? new ExteriorWeaponLaunchAnchor(0.5m, portWeapon ? 0.5m : 1.5m) : null));
            var gun = Install(bastion, 1, features.ToArray());
            if (exteriorWeapon)
            {
                var face = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
                var binding = new BastionExteriorSocketBinding(gun.Id, "roof", face);
                if (portWeapon)
                {
                    var opening = new BastionExteriorOpening(Guid.NewGuid(), face,
                        BastionExteriorOpeningType.WeaponPort, 0.2m, 0.8m, binding);
                    Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
                }
                else
                {
                    var empty = Array.Empty<BastionAttachmentLocalBounds>();
                    var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, empty, empty, empty, binding);
                    Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
                }
            }
            var crew = new Brigade(1, BrigadeType.Gunner, 2, 6);
            Assert.That(bastion.TryAddBrigade(crew), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(crew.Id, gun.Id).IsSuccess, Is.True);
            Assert.That(gun.TryGetWeaponMount("main", out var mount), Is.True);
            if (magazine)
            {
                var ammo = new AmmunitionDefinition("ammo.test", "caliber.test", 0.003m, 12, 1);
                var package = new AmmoPackageDefinition("package.test", ammo, 2000, 8,
                    fullPackageMassGrams: 28000, fullPackageCost: 2200, feedFormatId: "test-box");
                Assert.That(mount.Magazine.TryInstallFullPackage(package), Is.True);
            }
            Assert.That(mount.TryBeginPreparation(), Is.True);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(x, 0m), new BattleGeometry(40m, 10m, facing));
            return new Shooter { Participant = participant, Gun = gun, Mount = mount, Crew = crew,
                Mapping = new BastionBattleGridMapping(participant, 10m, 10m, default) };
        }

        internal static ModuleInstance Install(Bastion bastion, int x, params IModuleFeatureDefinition[] features)
        {
            var original = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.fire.phase", "test.fire.phase", original.Category, original.Type,
                new GridSize(1, 1), original.MassKg, original.Cost, original.MaxDurability,
                original.DamagedDurabilityThreshold, original.CriticalDurabilityThreshold, 10, 10, 0, original.CrewRequirement, features);
            var placed = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(placed.IsSuccess, Is.True);
            placed.Module.SetPowerMode(ModulePowerMode.Active);
            return placed.Module;
        }

        internal sealed class Shooter
        {
            public BattleParticipant Participant;
            public ModuleInstance Gun;
            public WeaponMountState Mount;
            public Brigade Crew;
            public BastionBattleGridMapping Mapping;
            public BastionTurnSession Local;
            public PhaseGridEnergyBudget Budget;
        }

        internal static void ReplaceTestAmmunition(WeaponMagazineState magazine,
            WeaponDeliveryProfile profile, string suffix, WeaponImpactProfile impactProfile = null,
            WeaponAccuracyProfile accuracyProfile = null)
        {
            if (magazine.RemainingRounds > 0)
                Assert.That(magazine.TryConsumeRounds(magazine.RemainingRounds), Is.True);
            var original = magazine.InstalledPackage;
            var ammo = new AmmunitionDefinition("ammo.test." + suffix, original.Ammunition.CompatibilityKey,
                0.003m, 12, 1, profile, impactProfile, accuracyProfile);
            var package = new AmmoPackageDefinition("package.test." + suffix, ammo, 2000, 8,
                28000, 2200, original.FeedFormatId);
            Assert.That(magazine.TryInstallFullPackage(package), Is.True);
        }

        internal static void AssertPublishedInjuryCannotBeApplied(Brigade crew, CrewBrigadeInjuryAssessment assessment)
        {
            var before = (crew.CurrentPersonnel, crew.LightlyWoundedPersonnel, crew.SeverelyWoundedPersonnel, crew.Morale);
            var error = Assert.Throws<InvalidOperationException>(() => crew.ApplyInjuryAssessment(assessment));
            Assert.That(error.Message, Does.Contain("owning battle session"));
            Assert.That((crew.CurrentPersonnel, crew.LightlyWoundedPersonnel, crew.SeverelyWoundedPersonnel, crew.Morale),
                Is.EqualTo(before));
        }
    }
}
