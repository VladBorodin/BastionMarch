using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class GameRunningGearTests
    {
        private static readonly ModuleDefinitionCatalog Catalog = GameModuleDefinitions.CreateCatalog();

        [Test]
        public void ConstructionCatalogKeepsTheGenericTestEnginesOutOfThePicker()
        {
            Assert.That(Catalog.All.Count, Is.EqualTo(13));
            Assert.That(Catalog.TryGet(ModuleDefinitionIds.SmallMachineRoom, out _), Is.False);
            Assert.That(Catalog.TryGet(ModuleDefinitionIds.LargeMachineRoom, out _), Is.False);
            Assert.That(Catalog.All.Count(item => item.Type == ModuleType.MachineRoom), Is.EqualTo(4));
            Assert.That(Catalog.All.Select(item => item.NameLocalizationKey).Distinct().Count(), Is.EqualTo(13));
            Assert.That(Catalog.GetRequired(ModuleDefinitionIds.TwoDeckCargoShaft).RequiresDeckAwareTraversal, Is.True);
        }

        [TestCase(ModuleDefinitionIds.TrackedMachineRoom, BastionExteriorAttachmentKind.TrackedRunningGear,
            1, 1200, RoadSpeedClass.Slow, TerrainCapability.Standard)]
        [TestCase(ModuleDefinitionIds.WheeledMachineRoom, BastionExteriorAttachmentKind.WheeledRunningGear,
            1, 900, RoadSpeedClass.Fast, TerrainCapability.Limited)]
        [TestCase(ModuleDefinitionIds.WalkingMachineRoom, BastionExteriorAttachmentKind.WalkingRunningGear,
            2, 900, RoadSpeedClass.Unspecified, TerrainCapability.Enhanced)]
        [TestCase(ModuleDefinitionIds.GravityMachineRoom, BastionExteriorAttachmentKind.GravityRunningGear,
            2, 900, RoadSpeedClass.Unspecified, TerrainCapability.Enhanced)]
        public void OneDriveNeedsExactlyItsOwnExteriorUnit(string id, BastionExteriorAttachmentKind kind,
            int cells, int power, RoadSpeedClass speed, TerrainCapability terrain)
        {
            var hull = new Bastion("Drive", 4, 1);
            var drive = Install(hull, id, 0);
            var motor = drive.Definition.GetFeatures<PropulsionFeatureDefinition>().Single();
            Assert.That(motor.HorsePower, Is.EqualTo(power));
            Assert.That(motor.RunningGear.Kind, Is.EqualTo(kind));
            // The previously unrated walker now has an explicit road class.
            if (kind == BastionExteriorAttachmentKind.WalkingRunningGear && speed == RoadSpeedClass.Unspecified)
                speed = RoadSpeedClass.Intermediate;
            Assert.That(motor.RunningGear.RoadSpeed, Is.EqualTo(speed));
            Assert.That(motor.RunningGear.Terrain, Is.EqualTo(terrain));
            Assert.That(drive.Definition.Size.Width, Is.EqualTo(cells));
            Assert.That(drive.Definition.Size.Height, Is.EqualTo(1));
            Install(hull, ModuleDefinitionIds.StandardGeneratorRoom, 2);
            hull.ResolvePowerDistribution();
            Staff(hull, drive, 1);

            Assert.That(Assess(hull).InstalledHorsePower, Is.EqualTo(power));
            Assert.That(Assess(hull).ConnectedHorsePower, Is.Zero);
            Assert.That(Assess(hull).CanMove, Is.False);
            foreach (BastionExteriorAttachmentKind other in Enum.GetValues(typeof(BastionExteriorAttachmentKind)))
            {
                if (other.IsRunningGear() && other != kind)
                    Assert.That(hull.TryInstallExteriorAttachment(Gear(drive, other)), Is.False);
            }
            Assert.That(hull.ExteriorAttachmentCount, Is.Zero);
            var gear = Gear(drive, kind);
            Assert.That(hull.TryInstallExteriorAttachment(gear), Is.True);
            Assert.That(hull.TryInstallExteriorAttachment(Gear(drive, kind)), Is.False);
            Assert.That(hull.ExteriorAttachmentCount, Is.EqualTo(1));
            Assert.That(hull.CalculateDesignStatistics().OccupiedCellCount, Is.EqualTo(cells + 2));
            Assert.That(hull.IsHullCell(new GridPosition(0, -1)), Is.False);
            Assert.That(hull.TryRemoveModule(drive.Id, out _), Is.False);
            Assert.That(Assess(hull).ConnectedHorsePower, Is.EqualTo(power));
            Assert.That(Assess(hull).AvailableHorsePower, Is.EqualTo(power), "Veterans cannot exceed the rated limit");
            Assert.That(hull.TryRemoveExteriorAttachment(gear.Id, out _), Is.True);
            Assert.That(Assess(hull).AvailableHorsePower, Is.Zero);
            Assert.That(hull.TryInstallExteriorAttachment(gear), Is.True);
            Assert.That(Assess(hull).AvailableHorsePower, Is.EqualTo(power));
        }

        [Test]
        public void InvalidDriveDefinitionsFailBeforeEnteringTheCatalog()
        {
            var source = Catalog.GetRequired(ModuleDefinitionIds.WalkingMachineRoom);
            var motor = source.GetFeatures<PropulsionFeatureDefinition>().Single();
            var socket = source.GetFeatures<ExteriorSocketFeatureDefinition>().Single();
            var another = new ExteriorSocketFeatureDefinition("extra", ExteriorSocketFunction.RunningGearMount,
                new GridPosition(1, 0), GridDirection.Down);
            var roof = new ExteriorSocketFeatureDefinition("top", ExteriorSocketFunction.RunningGearMount,
                default, GridDirection.Up);
            ModuleDefinition Create(GridSize size, params IModuleFeatureDefinition[] features) =>
                new ModuleDefinition("probe", "probe", source.Category, source.Type, size, 1, 1,
                    100, 60, 25, 0, 0, 0, source.CrewRequirement, features);

            Assert.Throws<ArgumentException>(() => Create(new GridSize(1, 1), motor, socket));
            Assert.Throws<ArgumentException>(() => Create(new GridSize(1, 2), motor, socket));
            Assert.Throws<ArgumentException>(() => Create(source.Size, motor));
            Assert.Throws<ArgumentException>(() => Create(source.Size, motor, roof));
            Assert.Throws<ArgumentException>(() => Create(source.Size, motor, socket, another));
            Assert.Throws<ArgumentException>(() => Create(source.Size, motor, motor, socket));
        }

        [Test]
        public void LimitCountsOnlyConnectedDrivesAndDistinguishesDamageFromRemoval()
        {
            var battery = new ReferenceBattery(mobile: true);
            var hull = battery.Hull;
            Staff(hull, battery.Drives[0], 1);
            Staff(hull, battery.Drives[1], 2);
            BastionLoadAssessment Load(long kg) => new BastionLoadAssessment(Assess(hull), kg, 100);
            Assert.That(Load(240000).CanCarryNow, Is.True);
            Assert.That(Load(240001).WithinDesignLimit, Is.False);
            var first = battery.Drives[0];
            first.ApplyDamage(first.Definition.MaxDurability);
            var damaged = Load(120001);
            Assert.That(damaged.WithinDesignLimit, Is.True);
            Assert.That(damaged.CurrentLimitKg, Is.EqualTo(120000m));
            Assert.That(damaged.CanCarryNow, Is.False);
            Assert.That(Load(120000).CanCarryNow, Is.True);
            var unit = hull.ExteriorAttachments.Single(item => item.SocketBinding.ModuleId == first.Id);
            Assert.That(hull.TryRemoveExteriorAttachment(unit.Id, out _), Is.True);
            Assert.That(Load(120001).WithinDesignLimit, Is.False);
            Assert.That(Assess(hull).MovementRatio, Is.EqualTo(0.5m));
            Assert.That(damaged.DesignLimitKg, Is.EqualTo(240000m));
            Assert.Throws<ArgumentOutOfRangeException>(() => Load(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionLoadAssessment(Assess(hull), 1000, 0));
        }

        [Test]
        public void LegacyTestMotorIsNotAnAdditionalLoadBearingUnit()
        {
            var hull = new Bastion("Legacy", 1, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var drive = hull.TryInstallModule(definition, default).Module;
            drive.SetPowerMode(ModulePowerMode.Active);
            Staff(hull, drive, 1);
            var propulsion = Assess(hull);
            Assert.That(propulsion.CanMove, Is.True);
            Assert.That(propulsion.ConnectedHorsePower, Is.Zero);
            Assert.That(new BastionLoadAssessment(propulsion, 1, 100).CanCarryNow, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ADownwardFaceNeedsClearanceUnderTheWholeSpan(bool cavity)
        {
            var cells = new BastionHullMask(4, 3).EnumerateCells()
                .Where(c => c.X != 1 || c.Deck == 2 || (cavity && c.Deck == 0))
                .Where(c => c.X != 2 || c.Deck == 2);
            var hull = new Bastion("Step", 4, 3, hullMask: new BastionHullMask(4, 3, cells));
            var drive = Install(hull, ModuleDefinitionIds.WheeledMachineRoom, 2, 2);
            var unit = Gear(drive, BastionExteriorAttachmentKind.WheeledRunningGear, 1, 2);
            Assert.That(unit.MountingFaces.All(hull.HullMask.IsExteriorFace), Is.True);
            Assert.That(hull.TryInstallExteriorAttachment(unit), Is.EqualTo(!cavity));
            Assert.That(hull.IsExteriorSocketReserved(drive.Id, unit.SocketBinding.SocketKey), Is.EqualTo(!cavity));
        }

        [Test]
        public void PoweredMotorWithoutWheelsCannotAdvanceABattlePhase()
        {
            var hull = new Bastion("Detached", 4, 1);
            var drive = Install(hull, ModuleDefinitionIds.WheeledMachineRoom, 0);
            Install(hull, ModuleDefinitionIds.StandardGeneratorRoom, 2);
            hull.ResolvePowerDistribution();
            Staff(hull, drive, 1);
            var vehicle = BattleParticipant.FromBastion(hull, Guid.NewGuid(), default,
                new BattleGeometry(12m, 2m, BattleFacing.Right)).WithMovementLimits(new BattleMovementLimits(10m, 5m, 0m));
            var session = new BattleSession(new BattleSpace(new[] { vehicle }),
                propulsionProfiles: InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            var time = session.CurrentTime;
            var order = new[] { new BattleMoveRequest(vehicle.Id, 10m) };
            var result = session.TryResolveMovementPhase(time, order);
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(session.CurrentTime, Is.SameAs(time));
            Assert.That(session.Space.Participants.Single().Position.X, Is.Zero);
            Assert.That(hull.TryInstallExteriorAttachment(Gear(drive, BastionExteriorAttachmentKind.WheeledRunningGear)), Is.True);
            Assert.That(session.TryResolveMovementPhase(time, order).IsSuccess, Is.True);
            Assert.That(session.Space.Participants.Single().Position.X, Is.EqualTo(10m));
        }

        private static BastionPropulsionAssessment Assess(Bastion hull) =>
            BastionPropulsionAssessment.Calculate(hull, InitialBrigadeWorkProfiles.CreateCatalog());

        private static ModuleInstance Install(Bastion hull, string id, int x, int deck = 0)
        {
            var result = hull.TryInstallModule(Catalog.GetRequired(id), new GridPosition(x, deck));
            Assert.That(result.IsSuccess, Is.True, id);
            result.Module.SetPowerMode(ModulePowerMode.Active);
            return result.Module;
        }

        private static void Staff(Bastion hull, ModuleInstance drive, int number)
        {
            var crew = new Brigade(number, BrigadeType.Mechanic, 3, 3, experience: 100);
            Assert.That(hull.TryAddBrigade(crew), Is.True);
            Assert.That(hull.TryDeployBrigadeToModule(crew.Id, drive.Id).IsSuccess, Is.True);
            Assert.That(hull.TryStartBrigadeWork(crew.Id).IsSuccess, Is.True);
        }

        private static BastionExteriorAttachment Gear(ModuleInstance drive, BastionExteriorAttachmentKind kind,
            int start = 0, int width = 2)
        {
            var socket = drive.Definition.GetFeatures<ExteriorSocketFeatureDefinition>().Single();
            int deck = drive.Position.Deck;
            var faces = Enumerable.Range(start, width).Select(x =>
                new BastionHullFace(new GridPosition(x, deck), GridDirection.Down)).ToArray();
            var zones = new[] { new BastionAttachmentLocalBounds(start, deck - 0.5m, start + width, deck) };
            var binding = new BastionExteriorSocketBinding(drive.Id, socket.SocketKey,
                new BastionHullFace(drive.Position, GridDirection.Down));
            return new BastionExteriorAttachment(Guid.NewGuid(), faces, zones,
                Array.Empty<BastionAttachmentLocalBounds>(), zones, binding, kind);
        }
    }
}
