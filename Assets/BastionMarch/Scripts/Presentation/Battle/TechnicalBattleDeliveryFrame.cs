using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>Stable across flight steps. An order may launch several rounds.</summary>
    public readonly struct TechnicalBattleDeliveryId
    {
        public Guid SourceParticipantId { get; }
        public Guid OrderId { get; }
        public int LaunchTurn { get; }
        public int LaunchPhase { get; }
        public int IndividualIndex { get; }

        internal TechnicalBattleDeliveryId(BattleFireExecutionRecord launch, int index)
        {
            SourceParticipantId = launch.SourceParticipantId;
            OrderId = launch.OrderId;
            LaunchTurn = launch.Action.TurnNumber;
            LaunchPhase = launch.Action.ActionPhase;
            IndividualIndex = index;
        }
    }

    public enum TechnicalBattleDeliveryStatus
    {
        InFlight,
        Completed,
        Stopped,
        PayloadReleased,
        Unresolved
    }

    // Both the flight and the observation have their own clock. Coincident
    // points are not a safe key, even within a single projectile's path.
    public readonly struct TechnicalBattleContactId : IEquatable<TechnicalBattleContactId>
    {
        public TechnicalBattleDeliveryId Delivery { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public BattleProtectionContactKind Kind { get; }
        public int Occurrence { get; }

        public TechnicalBattleContactId(TechnicalBattleDeliveryId delivery, int turnNumber, int actionPhase,
            BattleProtectionContactKind kind, int occurrence)
        {
            Delivery = delivery;
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;
            Kind = kind;
            Occurrence = occurrence;
        }

        public bool Equals(TechnicalBattleContactId other) => Delivery.Equals(other.Delivery) &&
            TurnNumber == other.TurnNumber && ActionPhase == other.ActionPhase &&
            Kind == other.Kind && Occurrence == other.Occurrence;
        public override bool Equals(object obj) => obj is TechnicalBattleContactId other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Delivery, TurnNumber, ActionPhase, Kind, Occurrence);
    }

    public readonly struct TechnicalBattleDeliveryContact
    {
        public TechnicalBattleContactId Id { get; }
        public BattlePosition Point { get; }
        public BattleProtectionContactKind Kind => Id.Kind;

        internal TechnicalBattleDeliveryContact(TechnicalBattleContactId id, BattlePosition point)
        {
            Id = id;
            Point = point;
        }
    }

    /// <summary>One observed phase step. A contact alone does not establish penetration or damage.</summary>
    public sealed class TechnicalBattleDeliveryTrace
    {
        public TechnicalBattleDeliveryId Id { get; }
        public WeaponDeliveryMode Mode { get; }
        public BattlePosition Start { get; }
        public BattlePosition? End { get; }
        public TechnicalBattleDeliveryStatus Status { get; }
        public IReadOnlyList<TechnicalBattleDeliveryContact> Contacts { get; }

        internal TechnicalBattleDeliveryTrace(BattleDeliverySegment segment, BattleDeliveryImpactResolution impact,
            bool active, BattleTimeSnapshot time)
        {
            Id = new TechnicalBattleDeliveryId(segment.Launch, segment.ImpactBefore.IndividualIndex.Value);
            Mode = segment.Launch.Action.DeliveryProfile.Mode;
            Start = segment.Start;
            // Segment.End is a proposal. In particular it can be behind a stopped
            // projectile or completely unverified after an unresolved contact.
            End = impact?.ResolvedEnd;
            var path = impact?.DirectedComponents;
            Status = !End.HasValue ? TechnicalBattleDeliveryStatus.Unresolved :
                active ? TechnicalBattleDeliveryStatus.InFlight :
                path?.Status == BattleDirectedPathStatus.Completed ? TechnicalBattleDeliveryStatus.Completed :
                impact.InteriorPayloadRelease != null || impact.ReleasedAreaEffect != null
                    ? TechnicalBattleDeliveryStatus.PayloadReleased
                    : TechnicalBattleDeliveryStatus.Stopped;

            var contacts = new List<TechnicalBattleDeliveryContact>();
            if (path != null)
            {
                // One boundary may have entries for multiple damage channels.
                // Keep distinct coincident boundaries and each round separate.
                var seen = new HashSet<BattleDeliveryPathContact>();
                var occurrences = new Dictionary<BattleProtectionContactKind, int>();
                foreach (var entry in path.Entries)
                {
                    if (!seen.Add(entry.Contact))
                        continue;
                    var contact = entry.Contact.ProtectionContact;
                    var point = entry.ShieldReaction?.Contact?.BoundaryContact?.Contact.EntryPoint ??
                        contact?.BastionContact?.BoundaryContact?.Contact.EntryPoint;
                    if (contact == null || !point.HasValue)
                        continue;
                    occurrences.TryGetValue(contact.Kind, out int occurrence);
                    occurrences[contact.Kind] = occurrence + 1;
                    var id = new TechnicalBattleContactId(Id, time.TurnNumber, time.CurrentActionPhase.Value,
                        contact.Kind, occurrence);
                    contacts.Add(new TechnicalBattleDeliveryContact(id, point.Value));
                }
            }
            Contacts = contacts.AsReadOnly();
        }
    }

    /// <summary>
    /// Explicit scenario disclosure. Even the endpoint of one's own shot can
    /// reveal hidden geometry. A structure plan never grants this permission.
    /// No participant, target, phase result or live flight reaches the view.
    /// </summary>
    public sealed class TechnicalBattleDeliveryFrame
    {
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public IReadOnlyList<TechnicalBattleDeliveryTrace> Traces { get; }
        public IReadOnlyList<TechnicalBattleDeliveryContact> Contacts { get; }

        private TechnicalBattleDeliveryFrame(BattleTimeSnapshot time, List<TechnicalBattleDeliveryTrace> traces)
        {
            TurnNumber = time.TurnNumber;
            ActionPhase = time.CurrentActionPhase.Value;
            Traces = traces.AsReadOnly();
            var contacts = new List<TechnicalBattleDeliveryContact>();
            foreach (var trace in traces)
                contacts.AddRange(trace.Contacts);
            Contacts = contacts.AsReadOnly();
        }

        internal static TechnicalBattleDeliveryFrame FromOpenRange(BattleTimeSnapshot time,
            BattleSpatialPhaseResult phase, Guid ownParticipantId)
        {
            var traces = new List<TechnicalBattleDeliveryTrace>();
            void Observe(BattleDeliverySegment segment, BattleDeliveryImpactResolution impact, bool active)
            {
                if (segment?.Launch.SourceParticipantId == ownParticipantId &&
                    segment.ImpactBefore?.IndividualIndex != null)
                    traces.Add(new TechnicalBattleDeliveryTrace(segment, impact, active, time));
            }

            foreach (var step in phase.DirectFlightSteps)
                Observe(step.Segment, step.ImpactResolution, step.IsActive);
            foreach (var step in phase.InstantBeamSteps)
                Observe(step.Segment, step.ImpactResolution, false);
            return traces.Count == 0 ? null : new TechnicalBattleDeliveryFrame(time, traces);
        }
    }
}
