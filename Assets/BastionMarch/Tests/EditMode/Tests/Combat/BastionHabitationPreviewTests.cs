using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BastionHabitationPreviewTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ReferenceLayoutsExposeDifferentSpaceWithoutCreatingBerths(bool mobile)
        {
            var hull = new ReferenceBattery(mobile).Hull;
            var count = hull.ModuleCount;
            var nominal = hull.CalculateCrewCapacity().NominalSupportedPersonnel;
            BastionHabitationPreview At(int x, int deck) =>
                BastionHabitationPreview.Assess(hull, new GridPosition(x, deck));

            Assert.That(At(0, 1).IsCandidate, Is.EqualTo(!mobile));
            Assert.That(At(0, 1).Restrictions, Is.EqualTo(mobile
                ? HabitationRestriction.CheckInsulation : HabitationRestriction.None));
            if (mobile)
                Assert.That(At(4, 0).Space, Is.EqualTo(HabitationSpace.EquipmentOnly));
            else
                Assert.That(At(4, 0).Restrictions, Is.EqualTo(HabitationRestriction.AdjacentOrdnance));
            Assert.That(At(4, 1).Restrictions, Is.EqualTo(
                HabitationRestriction.CheckInsulation | HabitationRestriction.CheckServiceAccess));
            Assert.That(At(1, 1).Space, Is.EqualTo(HabitationSpace.ExistingQuarters));
            Assert.That(At(2, 1).Restrictions, Is.EqualTo(HabitationRestriction.CheckInsulation));
            foreach (int deck in new[] { 0, 1 })
                foreach (int x in new[] { 3, 5, 6, 7 })
                    Assert.That(At(x, deck).Space, Is.EqualTo(HabitationSpace.EquipmentOnly));

            int Candidates() => hull.HullMask.EnumerateCells()
                .Count(cell => BastionHabitationPreview.Assess(hull, cell).IsCandidate);
            Assert.That(Candidates(), Is.EqualTo(mobile ? 0 : 1));
            Assert.That(Candidates(), Is.EqualTo(mobile ? 0 : 1));
            Assert.That(hull.ModuleCount, Is.EqualTo(count));
            Assert.That(hull.CalculateCrewCapacity().NominalSupportedPersonnel, Is.EqualTo(nominal));
            Assert.That(hull.BrigadeCount, Is.Zero);
        }

        [Test]
        public void EmptyInteriorMayProvideDepthWithoutAnAccommodationModule()
        {
            var cells = new[] { default(GridPosition), new GridPosition(0, 1), new GridPosition(1, 1) };
            var hull = new Bastion("Mask", 2, 2, new BastionHullMask(2, 2, cells));
            var post = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.CrewedTurretStation);
            Assert.That(hull.TryInstallModule(post, cells[2]).IsSuccess, Is.True);
            Assert.That(BastionHabitationPreview.Assess(hull, cells[0]).IsCandidate, Is.True, "Diagonal");
            Assert.That(BastionHabitationPreview.Assess(hull, cells[1]).IsCandidate, Is.False, "Shared face");
            Assert.That(BastionHabitationPreview.Assess(hull, new GridPosition(1, 0)).Space,
                Is.EqualTo(HabitationSpace.OutsideHull));
            Assert.That(BastionHabitationPreview.Assess(hull, new GridPosition(0, -1)).Space,
                Is.EqualTo(HabitationSpace.OutsideHull));
            Assert.That(hull.CalculateCrewCapacity().NominalSupportedPersonnel, Is.Zero);
        }

        [Test]
        public void DifferentNeighborRisksAccumulateAndRemovalReopensOnlyThatSide()
        {
            var catalog = GameModuleDefinitions.CreateCatalog();
            var hull = new Bastion("Neighbor", 4, 1);
            var motor = hull.TryInstallModule(catalog.GetRequired(ModuleDefinitionIds.TrackedMachineRoom), default);
            var store = hull.TryInstallModule(catalog.GetRequired(ModuleDefinitionIds.StandardAmmoStorage),
                new GridPosition(2, 0));
            Assert.That(motor.IsSuccess && store.IsSuccess, Is.True);
            BastionHabitationPreview Check() => BastionHabitationPreview.Assess(hull, new GridPosition(1, 0));
            var original = Check();
            Assert.That(original.Restrictions, Is.EqualTo(
                HabitationRestriction.AdjacentOrdnance | HabitationRestriction.CheckInsulation));
            Assert.That(hull.TryRemoveModule(store.Module.Id, out _), Is.True);
            Assert.That(Check().Restrictions, Is.EqualTo(HabitationRestriction.CheckInsulation));
            Assert.That(hull.TryRemoveModule(motor.Module.Id, out _), Is.True);
            Assert.That(Check().IsCandidate, Is.True);
            Assert.That(original.IsCandidate, Is.False);
        }
    }
}
