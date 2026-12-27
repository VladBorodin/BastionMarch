using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable, side-specific disclosed observations at a supplied turn/phase.
    /// No authoritative BattleSpace, Bastion, module or crew references are accepted.
    /// Collection and authorization of observations belong to the future intel producer.
    /// </summary>
    public sealed class BattleIntelSnapshot
    {
        private readonly Dictionary<Guid, BattleIntelContact> _contactsById = new();
        private readonly Dictionary<Guid, BattleIntelAreaObservation> _areasById = new();
        private readonly Dictionary<Guid, BattleIntelThreatObservation> _threatsById = new();
        private readonly Dictionary<Guid, BattleIntelCombatEventObservation> _eventsById = new();
        private readonly Dictionary<Guid, BattleIntelStructureObservation> _structuresById = new();

        public Guid ObserverSideId { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public IReadOnlyList<BattleIntelContact> Contacts { get; }
        public IReadOnlyList<BattleIntelAreaObservation> Areas { get; }
        public IReadOnlyList<BattleIntelThreatObservation> Threats { get; }
        public IReadOnlyList<BattleIntelCombatEventObservation> CombatEvents { get; }
        public IReadOnlyList<BattleIntelStructureObservation> Structures { get; }

        // Preserve the original point-contact-only contract.
        public BattleIntelSnapshot(Guid observerSideId, int turnNumber, int actionPhase,
            IEnumerable<BattleIntelContact> contacts)
            : this(observerSideId, turnNumber, actionPhase, contacts, Array.Empty<BattleIntelAreaObservation>())
        {
        }

        public BattleIntelSnapshot(Guid observerSideId, int turnNumber, int actionPhase,
            IEnumerable<BattleIntelContact> contacts, IEnumerable<BattleIntelAreaObservation> areas)
            : this(observerSideId, turnNumber, actionPhase, contacts, areas,
                Array.Empty<BattleIntelThreatObservation>(), Array.Empty<BattleIntelCombatEventObservation>())
        {
        }

        public BattleIntelSnapshot(Guid observerSideId, int turnNumber, int actionPhase,
            IEnumerable<BattleIntelContact> contacts, IEnumerable<BattleIntelAreaObservation> areas,
            IEnumerable<BattleIntelThreatObservation> threats, IEnumerable<BattleIntelCombatEventObservation> combatEvents)
            : this(observerSideId, turnNumber, actionPhase, contacts, areas, threats, combatEvents,
                Array.Empty<BattleIntelStructureObservation>())
        {
        }

        public BattleIntelSnapshot(Guid observerSideId, int turnNumber, int actionPhase,
            IEnumerable<BattleIntelContact> contacts, IEnumerable<BattleIntelAreaObservation> areas,
            IEnumerable<BattleIntelThreatObservation> threats, IEnumerable<BattleIntelCombatEventObservation> combatEvents,
            IEnumerable<BattleIntelStructureObservation> structures)
        {
            if (observerSideId == Guid.Empty)
                throw new ArgumentException("Observer side id cannot be empty.", nameof(observerSideId));

            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));

            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(actionPhase));

            if (contacts == null)
                throw new ArgumentNullException(nameof(contacts));

            if (areas == null)
                throw new ArgumentNullException(nameof(areas));

            if (threats == null)
                throw new ArgumentNullException(nameof(threats));

            if (combatEvents == null)
                throw new ArgumentNullException(nameof(combatEvents));
            if (structures == null)
                throw new ArgumentNullException(nameof(structures));


            ObserverSideId = observerSideId;
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;

            foreach (BattleIntelContact contact in contacts)
            {
                if (contact == null)
                    throw new ArgumentException("Contacts cannot contain null.", nameof(contacts));

                if (contact.ObservedTurnNumber > turnNumber ||
                    (contact.ObservedTurnNumber == turnNumber && contact.ObservedActionPhase > actionPhase))
                    throw new ArgumentException("Contact observation cannot be in the future.", nameof(contacts));

                if (_contactsById.ContainsKey(contact.ParticipantId))
                    throw new ArgumentException("Duplicate contact participant id.", nameof(contacts));

                _contactsById.Add(contact.ParticipantId, contact);
            }

            Contacts = Array.AsReadOnly(_contactsById.Values.OrderBy(contact => contact.ParticipantId).ToArray());

            foreach (BattleIntelAreaObservation area in areas)
            {
                if (area == null)
                    throw new ArgumentException("Areas cannot contain null.", nameof(areas));

                if (area.ObservedTurnNumber > turnNumber ||
                    (area.ObservedTurnNumber == turnNumber && area.ObservedActionPhase > actionPhase))
                    throw new ArgumentException("Area observation cannot be in the future.", nameof(areas));

                if (_areasById.ContainsKey(area.AreaId))
                    throw new ArgumentException("Duplicate intel area id.", nameof(areas));

                _areasById.Add(area.AreaId, area);
            }

            // Area ids and participant ids belong to independent namespaces.
            // Overlapping bounds or ids never synthesize a point contact.
            Areas = Array.AsReadOnly(_areasById.Values.OrderBy(area => area.AreaId).ToArray());

            foreach (var threat in threats)
            {
                if (threat == null)
                    throw new ArgumentException("Threat observations cannot contain null.", nameof(threats));
                if (threat.ObservedTurnNumber > turnNumber ||
                    (threat.ObservedTurnNumber == turnNumber && threat.ObservedActionPhase > actionPhase))
                    throw new ArgumentException("Threat observation cannot be in the future.", nameof(threats));
                if (_threatsById.ContainsKey(threat.TrackId))
                    throw new ArgumentException("Duplicate threat track id.", nameof(threats));

                _threatsById.Add(threat.TrackId, threat);
            }

            foreach (var observation in combatEvents)
            {
                if (observation == null)
                    throw new ArgumentException("Combat event observations cannot contain null.", nameof(combatEvents));
                if (observation.ObservedTurnNumber > turnNumber ||
                    (observation.ObservedTurnNumber == turnNumber && observation.ObservedActionPhase > actionPhase))
                    throw new ArgumentException("Combat event observation cannot be in the future.", nameof(combatEvents));
                if (_eventsById.ContainsKey(observation.EventId))
                    throw new ArgumentException("Duplicate combat event report id.", nameof(combatEvents));

                _eventsById.Add(observation.EventId, observation);
            }

            Threats = Array.AsReadOnly(_threatsById.Values.OrderBy(threat => threat.TrackId).ToArray());
            CombatEvents = Array.AsReadOnly(_eventsById.Values.OrderBy(observation => observation.ObservedTurnNumber)
                .ThenBy(observation => observation.ObservedActionPhase).ThenBy(observation => observation.EventId).ToArray());

            foreach (var structure in structures)
            {
                if (structure == null)
                    throw new ArgumentException("Structure observations cannot contain null.", nameof(structures));
                if (structure.ObservedTurnNumber.HasValue &&
                    (structure.ObservedTurnNumber.Value > turnNumber ||
                     (structure.ObservedTurnNumber.Value == turnNumber && structure.ObservedActionPhase.Value > actionPhase)))
                    throw new ArgumentException("Structure observation cannot be in the future.", nameof(structures));
                if (_structuresById.ContainsKey(structure.ParticipantId))
                    throw new ArgumentException("Duplicate disclosed structure participant id.", nameof(structures));

                _structuresById.Add(structure.ParticipantId, structure);
            }
            // A structural report is neither a spatial contact nor evidence of
            // present occupancy. The producer selects/merges knowledge, not View.
            Structures = Array.AsReadOnly(_structuresById.Values.OrderBy(item => item.ParticipantId).ToArray());
        }

        public bool TryGetStructure(Guid participantId, out BattleIntelStructureObservation structure) =>
            _structuresById.TryGetValue(participantId, out structure);

        public bool TryGetContact(Guid participantId, out BattleIntelContact contact)
        {
            return _contactsById.TryGetValue(participantId, out contact);
        }

        public bool TryGetArea(Guid areaId, out BattleIntelAreaObservation area)
        {
            return _areasById.TryGetValue(areaId, out area);
        }

        public bool TryGetThreat(Guid trackId, out BattleIntelThreatObservation threat)
        {
            return _threatsById.TryGetValue(trackId, out threat);
        }

        public bool TryGetCombatEvent(Guid eventId, out BattleIntelCombatEventObservation observation)
        {
            return _eventsById.TryGetValue(eventId, out observation);
        }

        public BattleIntelAimEstimate Estimate(BattleAimTarget target)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));

            if (target.Kind == BattleAimKind.WorldPoint)
                return new BattleIntelAimEstimate(BattleIntelAimStatus.WorldIntent, point: target.Point);

            if (target.Kind == BattleAimKind.WorldArea)
                return new BattleIntelAimEstimate(BattleIntelAimStatus.WorldIntent, area: target.Area);

            if (!TryGetContact(target.ParticipantId.Value, out BattleIntelContact contact))
                return new BattleIntelAimEstimate(BattleIntelAimStatus.UnknownContact);

            BattleGeometry geometry = contact.ObservedGeometry;

            if (geometry == null)
                return new BattleIntelAimEstimate(BattleIntelAimStatus.GeometryUnknown, observation: contact);

            BattlePosition localPoint = target.Point.Value;

            if (!geometry.ContainsLocalPoint(localPoint))
                return new BattleIntelAimEstimate(BattleIntelAimStatus.PointOutsideKnownEnvelope, observation: contact);

            try
            {
                BattlePosition point = geometry.ToBattlePosition(contact.ObservedPosition, localPoint);
                bool isCurrent = contact.ObservedTurnNumber == TurnNumber && contact.ObservedActionPhase == ActionPhase;
                BattleIntelAimStatus status = isCurrent
                    ? BattleIntelAimStatus.CurrentObservation : BattleIntelAimStatus.LastKnownObservation;

                return new BattleIntelAimEstimate(status, point: point, observation: contact);
            }
            catch (OverflowException)
            {
                return new BattleIntelAimEstimate(BattleIntelAimStatus.CoordinateOverflow, observation: contact);
            }
        }
    }
}
