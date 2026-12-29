using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Modules
{
    [TestFixture]
    public sealed class StandardArmamentDefinitionsTests
    {
        [TestCase("weapon-platform.projectile", "projectile", "module.weapon_platform.projectile.name")]
        [TestCase("weapon-platform.beam", "beam", "module.weapon_platform.beam.name")]
        public void PlatformLinksFrontSocketToItsOwnCrewedMount(string id, string key, string nameKey)
        {
            var module = GameModuleDefinitions.CreateCatalog().GetRequired(id);
            Assert.That(module.NameLocalizationKey, Is.EqualTo(nameKey));
            Assert.That(module.Type, Is.EqualTo(ModuleType.WeaponPlatform));
            Assert.That(module.Size.CellCount, Is.EqualTo(1));
            var mount = module.GetFeatures<WeaponMountFeatureDefinition>().Single();
            Assert.That(mount.MountKey, Is.EqualTo(key));
            Assert.That(mount.WeaponTypeId, Is.EqualTo("weapon." + key + ".standard"));
            Assert.That(mount.RequiredGunners, Is.EqualTo(3));
            var job = module.CrewRequirement.WorkRequirements.Single();
            Assert.That(job.WorkType, Is.EqualTo(WorkType.Gunnery));
            Assert.That(job.MinimumPersonnel, Is.EqualTo(1));
            Assert.That(job.OptimalPersonnel, Is.EqualTo(mount.RequiredGunners));
            Assert.That(job.MaximumUsefulPersonnel, Is.EqualTo(mount.RequiredGunners));
            Assert.That(mount.AimSector.CenterDegrees, Is.Zero);
            Assert.That(mount.AimSector.HalfWidthDegrees, Is.EqualTo(45m));
            Assert.That(mount.AccuracyProfile.BaseDeviationDegrees, Is.Zero);

            var socket = module.GetFeatures<ExteriorSocketFeatureDefinition>().Single();
            Assert.That(socket.SocketKey, Is.EqualTo("front"));
            Assert.That(socket.Function, Is.EqualTo(ExteriorSocketFunction.WeaponMount));
            Assert.That(socket.WeaponMountKey, Is.EqualTo(mount.MountKey));
            Assert.That(socket.Direction, Is.EqualTo(GridDirection.Right));
            Assert.That(socket.LaunchAnchor.X, Is.EqualTo(1.5m));
            Assert.That(socket.LaunchAnchor.Deck, Is.EqualTo(0.5m));
        }

        [Test]
        public void PackageOverridesFlightButEachGunStartsWithItsOwnEmptyMagazine()
        {
            var module = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.ProjectileWeaponPlatform);
            var first = new ModuleInstance(module, default).WeaponMounts.Single();
            var second = new ModuleInstance(module, default).WeaponMounts.Single();
            var gun = first.Definition;
            Assert.That(gun.EnergySupplyMode, Is.EqualTo(WeaponEnergySupplyMode.None));
            Assert.That(gun.Magazine.DefaultRoundsPerAction, Is.EqualTo(2));
            Assert.That(gun.DeliveryMode, Is.EqualTo(WeaponDeliveryMode.DirectProjectile));
            Assert.That(gun.DeliveryProfile.MaximumRange, Is.EqualTo(150m));
            Assert.That(gun.ImpactProfile.KineticUnits, Is.EqualTo(2));

            var package = StandardArmamentDefinitions.CreateProjectilePackage();
            Assert.That(package.Id, Is.EqualTo("package.projectile.standard"));
            Assert.That(package.Ammunition.Id, Is.EqualTo("ammunition.projectile.standard"));
            Assert.That(package.PackageVolumeUnits, Is.EqualTo(8));
            Assert.That(package.Ammunition.DeliveryProfile.Mode, Is.EqualTo(gun.DeliveryMode));
            Assert.That(package.Ammunition.DeliveryProfile.MaximumRange, Is.EqualTo(110m));
            Assert.That(package.Ammunition.DeliveryProfile.TravelDistancePerPhase, Is.EqualTo(30m));
            Assert.That(package.Ammunition.ImpactProfile, Is.Null);
            Assert.That(package.Ammunition.AccuracyProfile, Is.Null);
            Assert.That(first.Magazine.IsLoaded, Is.False);
            Assert.That(first.Magazine.TryInstallFullPackage(package), Is.True);
            Assert.That(first.Magazine.RemainingRounds, Is.EqualTo(8));
            Assert.That(second.Magazine.IsLoaded, Is.False);
        }

        [Test]
        public void BeamConsumesGridImpulseWithoutMagazineOrLocalAccumulator()
        {
            var module = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.BeamWeaponPlatform);
            var instance = new ModuleInstance(module, default);
            var mount = instance.WeaponMounts.Single();
            Assert.That(mount.Magazine, Is.Null);
            Assert.That(instance.EnergyAccumulators, Is.Empty);
            Assert.That(mount.Definition.DeliveryMode, Is.EqualTo(WeaponDeliveryMode.InstantBeam));
            Assert.That(mount.Definition.DeliveryProfile.MaximumRange, Is.EqualTo(150m));
            Assert.That(mount.Definition.ImpactProfile.ThermalUnits, Is.EqualTo(2));
            Assert.That(mount.Definition.EnergySupplyMode, Is.EqualTo(WeaponEnergySupplyMode.DirectGrid));
            Assert.That(mount.Definition.EnergyPerShot, Is.EqualTo(1));
            Assert.That(mount.Definition.CooldownPhases, Is.EqualTo(2));
        }
    }
}
