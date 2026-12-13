using System;

namespace BastionMarch.Simulation.Modules.Features
{
    /// <summary>Explicit game-space capacity of personnel shelter. Does not
    /// imply immunity, a casualty probability or armor resistance.</summary>
    public sealed class CrewShelterFeatureDefinition : IModuleFeatureDefinition
    {
        public int PersonnelCapacity { get; }

        public CrewShelterFeatureDefinition(int personnelCapacity)
        {
            if (personnelCapacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(personnelCapacity));

            PersonnelCapacity = personnelCapacity;
        }
    }
}
