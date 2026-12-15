using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Power
{
    [TestFixture]
    public sealed class BastionPowerDistributionTests
    {
        private ModuleDefinitionCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog =
                InitialModuleDefinitions.CreateCatalog();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RepeatedPreviewPreservesModesAndMatchesCommittedGrants(bool generatorDestroyed)
        {
            var bastion = new Bastion("Preview contract", 16, 1);
            var generator = bastion.TryInstallModule(_catalog.GetRequired(
                ModuleDefinitionIds.StandardGeneratorRoom), new GridPosition(0, 0));
            Assert.That(generator.IsSuccess, Is.True);
            generator.Module.SetPowerMode(ModulePowerMode.Active);
            var consumers = new ModuleInstance[4];
            for (int i = 0; i < consumers.Length; i++)
            {
                var placed = bastion.TryInstallModule(_catalog.GetRequired(
                    ModuleDefinitionIds.StandardRepairBay), new GridPosition(2 + i * 2, 0));
                Assert.That(placed.IsSuccess, Is.True);
                consumers[i] = placed.Module;
                consumers[i].SetPowerMode(ModulePowerMode.Active);
                consumers[i].SetPowerPriority(PowerPriority.Normal);
            }
            var offline = bastion.TryInstallModule(_catalog.GetRequired(
                ModuleDefinitionIds.StandardRepairBay), new GridPosition(10, 0));
            Assert.That(offline.IsSuccess, Is.True);
            offline.Module.SetPowerMode(ModulePowerMode.Offline);
            var occupied = bastion.TryInstallModule(_catalog.GetRequired(
                ModuleDefinitionIds.StandardRepairBay), new GridPosition(12, 0));
            Assert.That(occupied.IsSuccess, Is.True);
            occupied.Module.SetPowerMode(ModulePowerMode.Active);
            occupied.Module.SetControlState(ModuleControlState.Occupied);
            if (generatorDestroyed)
                generator.Module.ApplyDamage(generator.Module.CurrentDurability);

            var modules = bastion.Modules.OrderBy(module => module.Id).ToArray();
            var before = modules.Select(module => (module.RequestedPowerMode, module.EffectivePowerMode)).ToArray();
            var first = bastion.PreviewPowerDistribution();
            var second = bastion.PreviewPowerDistribution();
            CollectionAssert.AreEqual(before,
                modules.Select(module => (module.RequestedPowerMode, module.EffectivePowerMode)).ToArray());
            Assert.That(first.GrossPowerGeneration, Is.EqualTo(generatorDestroyed ? 0L : 40L));
            Assert.That(first.TotalRequestedDemand, Is.EqualTo(generatorDestroyed ? 48L : 50L));
            Assert.That(first.TotalGrantedDemand, Is.EqualTo(generatorDestroyed ? 0L : 38L));
            Assert.That(first.HasLoadShedding, Is.True);
            Assert.That(first.Allocations.Any(item => item.ModuleId == occupied.Module.Id), Is.False);
            Assert.That(first.Allocations.Any(item => item.ModuleId == generator.Module.Id), Is.EqualTo(!generatorDestroyed));
            Assert.That(first.Allocations.Single(item => item.ModuleId == offline.Module.Id).EffectiveMode,
                Is.EqualTo(ModulePowerMode.Offline));
            var ordered = consumers.OrderBy(module => module.Id).ToArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                var allocation = first.Allocations.Single(item => item.ModuleId == ordered[i].Id);
                Assert.That(allocation.EffectiveMode, Is.EqualTo(!generatorDestroyed && i < 3
                    ? ModulePowerMode.Active : ModulePowerMode.Offline));
            }

            var committed = bastion.ResolvePowerDistribution();
            foreach (var result in new[] { second, committed })
            {
                Assert.That(result.GrossPowerGeneration, Is.EqualTo(first.GrossPowerGeneration));
                Assert.That(result.TotalRequestedDemand, Is.EqualTo(first.TotalRequestedDemand));
                Assert.That(result.TotalGrantedDemand, Is.EqualTo(first.TotalGrantedDemand));
                Assert.That(result.PowerReserve, Is.EqualTo(first.PowerReserve));
                Assert.That(result.UnservedDemand, Is.EqualTo(first.UnservedDemand));
                Assert.That(result.HasLoadShedding, Is.EqualTo(first.HasLoadShedding));
                CollectionAssert.AreEqual(first.Allocations.Select(item => (item.ModuleId, item.RequestedMode,
                    item.EffectiveMode, item.Priority, item.RequestedDemand, item.GrantedDemand, item.WasReduced)).ToArray(),
                    result.Allocations.Select(item => (item.ModuleId, item.RequestedMode, item.EffectiveMode,
                        item.Priority, item.RequestedDemand, item.GrantedDemand, item.WasReduced)).ToArray());
            }
            foreach (var module in modules)
            {
                var allocation = first.Allocations.SingleOrDefault(item => item.ModuleId == module.Id);
                Assert.That(module.EffectivePowerMode, Is.EqualTo(allocation == null
                    ? ModulePowerMode.Offline : allocation.EffectiveMode));
            }
            CollectionAssert.AreEqual(before.Select(item => item.RequestedPowerMode).ToArray(),
                modules.Select(module => module.RequestedPowerMode).ToArray());
        }

        [Test]
        public void PreviewGrantsStandbyAndZeroDemandWithoutApplyingModes()
        {
            var bastion = new Bastion("Standby and zero demand", 10, 1);
            var generator = bastion.TryInstallModule(_catalog.GetRequired(
                ModuleDefinitionIds.StandardGeneratorRoom), new GridPosition(0, 0));
            Assert.That(generator.IsSuccess, Is.True);
            generator.Module.SetPowerMode(ModulePowerMode.Active);
            for (int i = 0; i < 3; i++)
            {
                var repair = bastion.TryInstallModule(_catalog.GetRequired(
                    ModuleDefinitionIds.StandardRepairBay), new GridPosition(2 + i * 2, 0));
                Assert.That(repair.IsSuccess, Is.True);
                repair.Module.SetPowerMode(ModulePowerMode.Active);
                repair.Module.SetPowerPriority(PowerPriority.Critical);
            }
            var source = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var machine = bastion.TryInstallModule(source, new GridPosition(8, 0));
            var mechanicalDefinition = new ModuleDefinition("test.zero-power", source.NameLocalizationKey,
                source.Category, source.Type, new GridSize(1, 1), 0, 0, 100, 60, 25,
                0, 0, 0, source.CrewRequirement, null);
            var mechanical = bastion.TryInstallModule(mechanicalDefinition, new GridPosition(9, 0));
            Assert.That(machine.IsSuccess && mechanical.IsSuccess, Is.True);
            machine.Module.SetPowerMode(ModulePowerMode.Active);
            machine.Module.SetPowerPriority(PowerPriority.Normal);
            mechanical.Module.SetPowerMode(ModulePowerMode.Active);
            mechanical.Module.SetPowerPriority(PowerPriority.Low);

            var preview = bastion.PreviewPowerDistribution();
            Assert.That(preview.GrossPowerGeneration, Is.EqualTo(40L));
            Assert.That(preview.TotalRequestedDemand, Is.EqualTo(42L));
            Assert.That(preview.TotalGrantedDemand, Is.EqualTo(39L));
            var standby = preview.Allocations.Single(item => item.ModuleId == machine.Module.Id);
            var zero = preview.Allocations.Single(item => item.ModuleId == mechanical.Module.Id);
            Assert.That(standby.EffectiveMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(standby.GrantedDemand, Is.EqualTo(1));
            Assert.That(zero.EffectiveMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(zero.GrantedDemand, Is.Zero);
            Assert.That(machine.Module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            var committed = bastion.ResolvePowerDistribution();
            Assert.That(committed.TotalGrantedDemand, Is.EqualTo(preview.TotalGrantedDemand));
            Assert.That(machine.Module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(machine.Module.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(mechanical.Module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            var balance = bastion.CalculateOperationalPowerBalance();
            Assert.That(balance.AvailablePowerGeneration, Is.EqualTo(40L));
            Assert.That(balance.CurrentPowerDemand, Is.EqualTo(39L));
        }

        [Test]
        public void ManualOfflineModuleRemainsOffline()
        {
            var bastion = new Bastion(
                name: "Ручное управление",
                width: 8,
                deckCount: 3);

            ModulePlacementResult generator =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardGeneratorRoom),
                    new GridPosition(0, 0));

            ModulePlacementResult repairBay =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardRepairBay),
                    new GridPosition(2, 0));

            generator.Module.SetPowerMode(
                ModulePowerMode.Active);

            repairBay.Module.SetPowerMode(
                ModulePowerMode.Offline);

            BastionPowerDistributionResult result =
                bastion.ResolvePowerDistribution();

            Assert.That(
                repairBay.Module.RequestedPowerMode,
                Is.EqualTo(ModulePowerMode.Offline));

            Assert.That(
                repairBay.Module.EffectivePowerMode,
                Is.EqualTo(ModulePowerMode.Offline));

            Assert.That(
                result.TotalGrantedDemand,
                Is.EqualTo(2));
        }

        [Test]
        public void CriticalConsumerIsPoweredBeforeLowPriorityConsumer()
        {
            var bastion = new Bastion(
                name: "Приоритетная сеть",
                width: 12,
                deckCount: 3);

            ModulePlacementResult generator =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardGeneratorRoom),
                    new GridPosition(0, 0));

            ModulePlacementResult criticalRepairBay =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardRepairBay),
                    new GridPosition(2, 0));

            ModulePlacementResult normalRepairBayOne =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardRepairBay),
                    new GridPosition(4, 0));

            ModulePlacementResult normalRepairBayTwo =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardRepairBay),
                    new GridPosition(6, 0));

            ModulePlacementResult lowPriorityRepairBay =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardRepairBay),
                    new GridPosition(8, 0));

            generator.Module.SetPowerMode(ModulePowerMode.Active);

            criticalRepairBay.Module.SetPowerMode(
                ModulePowerMode.Active);

            normalRepairBayOne.Module.SetPowerMode(
                ModulePowerMode.Active);

            normalRepairBayTwo.Module.SetPowerMode(
                ModulePowerMode.Active);

            lowPriorityRepairBay.Module.SetPowerMode(
                ModulePowerMode.Active);

            criticalRepairBay.Module.SetPowerPriority(
                PowerPriority.Critical);

            lowPriorityRepairBay.Module.SetPowerPriority(
                PowerPriority.Low);

            BastionPowerDistributionResult result =
                bastion.ResolvePowerDistribution();

            Assert.That(
                criticalRepairBay.Module.EffectivePowerMode,
                Is.EqualTo(ModulePowerMode.Active));

            Assert.That(
                lowPriorityRepairBay.Module.EffectivePowerMode,
                Is.EqualTo(ModulePowerMode.Offline));

            Assert.That(result.HasLoadShedding, Is.True);
        }

        [Test]
        public void RestoredManualRequestAllowsModuleToReceivePower()
        {
            var bastion = new Bastion(
                name: "Повторный запуск",
                width: 8,
                deckCount: 3);

            ModulePlacementResult generator =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardGeneratorRoom),
                    new GridPosition(0, 0));

            ModulePlacementResult repairBay =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.StandardRepairBay),
                    new GridPosition(2, 0));

            generator.Module.SetPowerMode(
                ModulePowerMode.Active);

            repairBay.Module.SetPowerMode(
                ModulePowerMode.Offline);

            bastion.ResolvePowerDistribution();

            repairBay.Module.SetPowerMode(
                ModulePowerMode.Active);

            bastion.ResolvePowerDistribution();

            Assert.That(
                repairBay.Module.RequestedPowerMode,
                Is.EqualTo(ModulePowerMode.Active));

            Assert.That(
                repairBay.Module.EffectivePowerMode,
                Is.EqualTo(ModulePowerMode.Active));
        }
    }
}