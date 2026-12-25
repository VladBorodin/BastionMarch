using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Crew
{
    /// <summary>
    /// Снимок текущего оперативного положения бригады.
    /// Принадлежность бригады бастиону и её физическое
    /// размещение являются разными состояниями.
    /// </summary>
    public sealed class BrigadeOperationalState
    {
        public Guid BrigadeId { get; }

        public Guid? CurrentModuleId { get; }

        public CargoShaftLandingAddress? LadderLanding { get; }

        public GridPosition? EmptyCompartment { get; }

        public bool IsDeployed =>
            CurrentModuleId.HasValue || LadderLanding.HasValue || EmptyCompartment.HasValue;

        public bool IsWorking { get; }

        public Guid? ExternalParticipantId { get; }
        public bool IsExternal => ExternalParticipantId.HasValue;

        public BrigadeOperationalState(
            Guid brigadeId,
            Guid? currentModuleId,
            bool isWorking,
            Guid? externalParticipantId = null,
            CargoShaftLandingAddress? ladderLanding = null,
            GridPosition? emptyCompartment = null)
        {
            if (brigadeId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Brigade id cannot be empty.",
                    nameof(brigadeId));
            }

            if (isWorking &&
                !currentModuleId.HasValue)
            {
                throw new ArgumentException(
                    "A brigade cannot work without being deployed.",
                    nameof(isWorking));
            }

            if (ladderLanding.HasValue &&
                (ladderLanding.Value.ShaftModuleId == Guid.Empty || currentModuleId.HasValue))
                throw new ArgumentException("Landing placement must be exclusive and valid.", nameof(ladderLanding));

            if (emptyCompartment.HasValue && (currentModuleId.HasValue || ladderLanding.HasValue ||
                emptyCompartment.Value.X < 0 || emptyCompartment.Value.Deck < 0))
                throw new ArgumentException("Empty compartment placement must be exclusive and valid.", nameof(emptyCompartment));

            if (externalParticipantId == Guid.Empty ||
                (externalParticipantId.HasValue && (currentModuleId.HasValue || ladderLanding.HasValue || emptyCompartment.HasValue)))
                throw new ArgumentException("External placement must be exclusive and have a nonempty id.", nameof(externalParticipantId));

            BrigadeId = brigadeId;
            CurrentModuleId = currentModuleId;
            LadderLanding = ladderLanding;
            EmptyCompartment = emptyCompartment;
            IsWorking = isWorking;
            ExternalParticipantId = externalParticipantId;
        }
    }
}