using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions.Crew
{
    // Owns the roster and all placement indexes, including updates to module
    // membership mirrors. Bastion validates geometry, permissions and commands.
    // The roster ownership token remains the original Bastion instance.
    internal sealed class BastionCrewPlacement
    {
        private readonly Dictionary<Guid, Brigade> _brigadesById = new();
        // One authoritative position per brigade. Existing room-only queries
        // are projections, not a second index.
        private readonly Dictionary<Guid, BrigadeTraversalPosition> _positionsByBrigadeId = new();
        private readonly Dictionary<Guid, Guid> _externalParticipantIdByBrigadeId = new();
        private readonly HashSet<Guid> _workingBrigadeIds = new();

        internal int BrigadeCount => _brigadesById.Count;
        internal IReadOnlyCollection<Brigade> Brigades => _brigadesById.Values.ToArray();

        internal bool TryAddBrigade(Brigade brigade, object rosterOwner)
        {
            if (_brigadesById.ContainsKey(brigade.Id))
                return false;
            if (!brigade.TryClaimRoster(rosterOwner))
                return false;
            _brigadesById.Add(brigade.Id, brigade);
            return true;
        }

        internal bool TryGetBrigade(Guid brigadeId, out Brigade brigade) =>
            _brigadesById.TryGetValue(brigadeId, out brigade);

        // The facade has checked that the brigade is not external and cleared
        // its placement (or a stale placement) before removing the roster entry.
        internal void RemoveRegisteredBrigade(Brigade brigade, object rosterOwner)
        {
            _brigadesById.Remove(brigade.Id);
            brigade.ReleaseRoster(rosterOwner);
        }

        internal bool HasLocation(Guid brigadeId) => _positionsByBrigadeId.ContainsKey(brigadeId);

        internal bool TryGetPosition(Guid brigadeId, out BrigadeTraversalPosition position) =>
            _positionsByBrigadeId.TryGetValue(brigadeId, out position);

        internal bool TryGetLocation(Guid brigadeId, out Guid moduleId)
        {
            if (TryGetPosition(brigadeId, out var position) && position.ModuleId.HasValue)
            {
                moduleId = position.ModuleId.Value;
                return true;
            }

            moduleId = Guid.Empty;
            return false;
        }

        internal bool HasBrigadesOnShaft(Guid shaftId) =>
            _positionsByBrigadeId.Values.Any(position => position.LadderLanding.HasValue &&
                position.LadderLanding.Value.ShaftModuleId == shaftId);

        internal bool HasAnyNonModulePlacement =>
            _positionsByBrigadeId.Values.Any(position => !position.ModuleId.HasValue);

        internal bool HasBrigadesInEmptyFootprint(GridPosition origin, GridSize size) =>
            _positionsByBrigadeId.Values.Any(position => position.EmptyCompartment.HasValue &&
                position.EmptyCompartment.Value.X >= origin.X &&
                position.EmptyCompartment.Value.Deck >= origin.Deck &&
                (long)position.EmptyCompartment.Value.X < (long)origin.X + size.Width &&
                (long)position.EmptyCompartment.Value.Deck < (long)origin.Deck + size.Height);

        internal bool IsWorking(Guid brigadeId) => _workingBrigadeIds.Contains(brigadeId);

        internal bool IsExternal(Guid brigadeId) => _externalParticipantIdByBrigadeId.ContainsKey(brigadeId);

        internal bool HasExternalParticipant(Guid participantId) =>
            _externalParticipantIdByBrigadeId.ContainsValue(participantId);

        internal bool TryGetExternalParticipant(Guid brigadeId, out Guid participantId) =>
            _externalParticipantIdByBrigadeId.TryGetValue(brigadeId, out participantId);

        internal BrigadeOperationalResult PlaceBrigadeInModule(Brigade brigade, ModuleInstance module)
        {
            if (!module.AddOccupyingBrigade(brigade.Id))
                throw new InvalidOperationException("Module occupancy state is inconsistent.");
            _positionsByBrigadeId.Add(brigade.Id, BrigadeTraversalPosition.InModule(module.Id));
            return BrigadeOperationalResult.Success(brigade, module);
        }

        internal BrigadeOperationalResult StartWork(Brigade brigade, ModuleInstance module)
        {
            if (!module.StartBrigadeWork(brigade.Id))
                throw new InvalidOperationException("Module work state is inconsistent.");
            _workingBrigadeIds.Add(brigade.Id);
            return BrigadeOperationalResult.Success(brigade, module);
        }

        internal BrigadeOperationalResult StopWork(Brigade brigade, ModuleInstance module)
        {
            module.StopBrigadeWork(brigade.Id);
            _workingBrigadeIds.Remove(brigade.Id);
            return BrigadeOperationalResult.Success(brigade, module);
        }

        internal void MoveBrigade(Guid brigadeId, ModuleInstance source, ModuleInstance target)
        {
            if (!target.AddOccupyingBrigade(brigadeId))
                throw new InvalidOperationException("Target occupancy state is inconsistent.");

            if (!source.RemoveOccupyingBrigade(brigadeId))
            {
                target.RemoveOccupyingBrigade(brigadeId);
                throw new InvalidOperationException("Source occupancy state changed during move.");
            }

            _workingBrigadeIds.Remove(brigadeId);
            _positionsByBrigadeId[brigadeId] = BrigadeTraversalPosition.InModule(target.Id);
        }

        internal void MoveAddressed(Guid brigadeId, BrigadeTraversalPosition from, BrigadeTraversalPosition to,
            ModuleInstance source, ModuleInstance target)
        {
            if (!TryGetPosition(brigadeId, out var current) || !current.Equals(from) ||
                from.ModuleId != source?.Id || to.ModuleId != target?.Id)
                throw new InvalidOperationException("Addressed movement source or target changed.");

            if (target != null && !target.AddOccupyingBrigade(brigadeId))
                throw new InvalidOperationException("Target occupancy state is inconsistent.");
            if (source != null && !source.RemoveOccupyingBrigade(brigadeId))
            {
                target?.RemoveOccupyingBrigade(brigadeId);
                throw new InvalidOperationException("Source occupancy state changed during movement.");
            }

            _workingBrigadeIds.Remove(brigadeId);
            _positionsByBrigadeId[brigadeId] = to;
        }

        internal void ClearPlacement(Guid brigadeId, ModuleInstance module)
        {
            module.StopBrigadeWork(brigadeId);
            module.RemoveOccupyingBrigade(brigadeId);
            ClearStalePlacement(brigadeId);
        }

        internal void ClearStalePlacement(Guid brigadeId)
        {
            _workingBrigadeIds.Remove(brigadeId);
            _positionsByBrigadeId.Remove(brigadeId);
        }

        internal BrigadeOperationalResult SendOutside(Brigade brigade, ModuleInstance module, Guid participantId)
        {
            ClearPlacement(brigade.Id, module);
            _externalParticipantIdByBrigadeId.Add(brigade.Id, participantId);
            return BrigadeOperationalResult.Success(brigade, module);
        }

        internal BrigadeOperationalResult ReturnFromOutside(Brigade brigade, ModuleInstance module)
        {
            var result = PlaceBrigadeInModule(brigade, module);
            _externalParticipantIdByBrigadeId.Remove(brigade.Id);
            return result;
        }

        internal bool CompleteExternalLoss(Guid brigadeId) => _externalParticipantIdByBrigadeId.Remove(brigadeId);

        internal bool TryGetOperationalState(Guid brigadeId, out BrigadeOperationalState state)
        {
            if (!_brigadesById.ContainsKey(brigadeId))
            {
                state = null;
                return false;
            }

            Guid? currentModuleId = TryGetLocation(brigadeId, out var moduleId) ? moduleId : (Guid?)null;
            Guid? externalParticipantId = TryGetExternalParticipant(brigadeId, out var participantId)
                ? participantId : (Guid?)null;
            TryGetPosition(brigadeId, out var position);
            state = new BrigadeOperationalState(brigadeId, currentModuleId, IsWorking(brigadeId),
                externalParticipantId, position.LadderLanding, position.EmptyCompartment);
            return true;
        }
    }
}
