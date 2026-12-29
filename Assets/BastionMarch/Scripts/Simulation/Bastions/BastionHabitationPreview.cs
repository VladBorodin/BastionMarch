using System;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    public enum HabitationSpace
    {
        OutsideHull,
        EquipmentOnly,
        Unclassified,
        ExistingQuarters,
        SharedDepth
    }

    [Flags]
    public enum HabitationRestriction
    {
        None = 0,
        AdjacentOrdnance = 1,
        CheckInsulation = 2,
        CheckServiceAccess = 4
    }

    /// <summary>
    /// Construction preview for a single address. Evaluates equipment and shared faces only.
    /// Never installs rooms, grants beds, or changes the live ventilation/crew calculation.
    /// </summary>
    public readonly struct BastionHabitationPreview
    {
        public HabitationSpace Space { get; }
        public HabitationRestriction Restrictions { get; }
        public bool IsCandidate => Space == HabitationSpace.SharedDepth && Restrictions == HabitationRestriction.None;

        private BastionHabitationPreview(HabitationSpace space, HabitationRestriction restrictions = HabitationRestriction.None)
        {
            Space = space;
            Restrictions = restrictions;
        }

        public static BastionHabitationPreview Assess(Bastion hull, GridPosition cell)
        {
            if (hull == null)
                throw new ArgumentNullException(nameof(hull));
            if (!hull.IsHullCell(cell))
                return new BastionHabitationPreview(HabitationSpace.OutsideHull);

            var space = HabitationSpace.SharedDepth;
            var restrictions = HabitationRestriction.None;
            if (hull.TryGetModuleAt(cell, out var module))
            {
                var definition = module.Definition;
                if (IsOrdnance(definition) || IsMachinery(definition) || definition.Type == ModuleType.CargoShaft)
                    return new BastionHabitationPreview(HabitationSpace.EquipmentOnly);

                if (definition.TryGetFeature<CrewAccommodationFeatureDefinition>(out _))
                    space = HabitationSpace.ExistingQuarters;
                else if (definition.Type == ModuleType.Ventilation || definition.Type == ModuleType.RepairBay)
                    restrictions |= HabitationRestriction.CheckServiceAccess;
                else
                    return new BastionHabitationPreview(HabitationSpace.Unclassified);
            }

            // Examine every shared face. A warning on one side must not mask a hazard on another.
            void Inspect(int x, int deck)
            {
                var neighbor = new GridPosition(x, deck);
                if (!hull.IsHullCell(neighbor) || !hull.TryGetModuleAt(neighbor, out var other))
                    return;

                if (IsOrdnance(other.Definition))
                    restrictions |= HabitationRestriction.AdjacentOrdnance;
                if (IsMachinery(other.Definition) || other.Definition.Type == ModuleType.RepairBay)
                    restrictions |= HabitationRestriction.CheckInsulation;
            }

            Inspect(cell.X - 1, cell.Deck);
            Inspect(cell.X + 1, cell.Deck);
            Inspect(cell.X, cell.Deck - 1);
            Inspect(cell.X, cell.Deck + 1);
            return new BastionHabitationPreview(space, restrictions);
        }

        private static bool IsOrdnance(ModuleDefinition definition) =>
            definition.Type == ModuleType.WeaponPlatform || definition.Type == ModuleType.AmmoStorage ||
            definition.TryGetFeature<WeaponMountFeatureDefinition>(out _) ||
            definition.TryGetFeature<AmmoStorageFeatureDefinition>(out _);

        private static bool IsMachinery(ModuleDefinition definition) =>
            definition.Type == ModuleType.MachineRoom || definition.Type == ModuleType.GeneratorRoom ||
            definition.TryGetFeature<PropulsionFeatureDefinition>(out _) ||
            definition.TryGetFeature<PowerGenerationFeatureDefinition>(out _);
    }
}
