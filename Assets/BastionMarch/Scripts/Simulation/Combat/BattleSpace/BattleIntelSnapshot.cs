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

        public Guid ObserverSideId { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public IReadOnlyList<BattleIntelContact> Contacts { get; }
        public IReadOnlyList<BattleIntelAreaObservation> Areas { get; }

        // Preserve the original point-contact-only contract.
        public BattleIntelSnapshot(Guid observerSideId, int turnNumber, int actionPhase,
            IEnumerable<BattleIntelContact> contacts)
            : this(observerSideId, turnNumber, actionPhase, contacts, Array.Empty<BattleIntelAreaObservation>())
        {
        }

        public BattleIntelSnapshot(Guid observerSideId, int turnNumber, int actionPhase,
            IEnumerable<BattleIntelContact> contacts, IEnumerable<BattleIntelAreaObservation> areas)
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
        }

        public bool TryGetContact(Guid participantId, out BattleIntelContact contact)
        {
            return _contactsById.TryGetValue(participantId, out contact);
        }

        public bool TryGetArea(Guid areaId, out BattleIntelAreaObservation area)
        {
            return _areasById.TryGetValue(areaId, out area);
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
