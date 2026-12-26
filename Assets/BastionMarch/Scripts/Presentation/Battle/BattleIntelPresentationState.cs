using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Side-scoped read model of the observations actually supplied by a
    /// trusted intel producer. Neither capture nor aim estimation takes a
    /// BattleSpace or an authoritative participant. Missing contacts mean
    /// unknown, not absent/destroyed. The source reference phase is explicit:
    /// a delayed snapshot must not be interpreted as current to the live battle.
    /// </summary>
    public sealed class BattleIntelPresentationState
    {
        // The source is already immutable and contains only disclosed intel.
        // Retain it privately to use Simulation's single estimate algorithm,
        // never the authoritative BattleAimTarget.Resolve path.
        private readonly BattleIntelSnapshot _intel;
        private readonly Dictionary<Guid, ObservedBattleContactState> _byId;
        private readonly Dictionary<Guid, ObservedBattleAreaState> _areasById;

        public Guid ViewingSideId { get; }
        public int ReferenceTurnNumber { get; }
        public int ReferenceActionPhase { get; }
        public IReadOnlyList<ObservedBattleContactState> Contacts { get; }
        public IReadOnlyList<ObservedBattleAreaState> Areas { get; }

        private BattleIntelPresentationState(BattleIntelSnapshot intel)
        {
            _intel = intel;
            ViewingSideId = intel.ObserverSideId;
            ReferenceTurnNumber = intel.TurnNumber;
            ReferenceActionPhase = intel.ActionPhase;

            var contacts = intel.Contacts.Select(contact => new ObservedBattleContactState(contact,
                ReferenceTurnNumber, ReferenceActionPhase)).ToArray();
            Contacts = Array.AsReadOnly(contacts);
            _byId = contacts.ToDictionary(contact => contact.ParticipantId);

            var areas = intel.Areas.Select(area => new ObservedBattleAreaState(area,
                ReferenceTurnNumber, ReferenceActionPhase)).ToArray();
            Areas = Array.AsReadOnly(areas);
            _areasById = areas.ToDictionary(area => area.AreaId);
        }

        /// <summary>
        /// Reject accidental cross-side projection; authorization and the
        /// provenance of the source observations remain the producer's job.
        /// </summary>
        public static BattleIntelPresentationState Capture(Guid viewingSideId, BattleIntelSnapshot intel)
        {
            if (viewingSideId == Guid.Empty)
                throw new ArgumentException("Viewing side id cannot be empty.", nameof(viewingSideId));
            if (intel == null)
                throw new ArgumentNullException(nameof(intel));
            if (intel.ObserverSideId != viewingSideId)
                throw new ArgumentException("Intel belongs to another observing side.", nameof(intel));

            return new BattleIntelPresentationState(intel);
        }

        public bool TryGetContact(Guid participantId, out ObservedBattleContactState contact)
        {
            return _byId.TryGetValue(participantId, out contact);
        }

        public bool TryGetArea(Guid areaId, out ObservedBattleAreaState area)
        {
            return _areasById.TryGetValue(areaId, out area);
        }

        public BattleIntelAimPresentationState EstimateAim(BattleAimTarget target)
        {
            var estimate = _intel.Estimate(target);
            ObservedBattleContactState observation = null;
            if (estimate.Observation != null)
                observation = _byId[estimate.Observation.ParticipantId];

            return new BattleIntelAimPresentationState(estimate, observation,
                ReferenceTurnNumber, ReferenceActionPhase);
        }
    }
}
