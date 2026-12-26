using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Immutable own-side battle read model from one completed coordinator
    /// boundary. It contains neither authority tokens nor live domain entities.
    /// Foreign observations will have a separate intel-only projection.
    /// </summary>
    public sealed class OwnedBattlePresentationState
    {
        public Guid ViewingSideId { get; }
        public BattlePhasePresentationState Phase { get; }
        public IReadOnlyList<OwnedBattleBastionState> Bastions { get; }
        public OwnedExternalParticipantRosterState ExternalRoster { get; }

        private OwnedBattlePresentationState(Guid viewingSideId, BattlePhasePresentationState phase,
            List<OwnedBattleBastionState> bastions, OwnedExternalParticipantRosterState externalRoster)
        {
            ViewingSideId = viewingSideId;
            Phase = phase;
            Bastions = bastions.AsReadOnly();
            ExternalRoster = externalRoster;
        }

        public bool TryGetBastion(Guid participantId, out OwnedBattleBastionState state)
        {
            foreach (var bastion in Bastions)
            {
                if (bastion.ParticipantId != participantId)
                    continue;

                state = bastion;
                return true;
            }

            state = null;
            return false;
        }

        /// <summary>
        /// Capture on the simulation thread between coordinator operations.
        /// Own bastions are taken from the current spatial roster. Non-grid
        /// participants must be designated explicitly by the caller's roster;
        /// unknown, foreign or geometrically unconfigured IDs disclose nothing.
        /// </summary>
        public static OwnedBattlePresentationState Capture(BattleTurnCoordinator coordinator,
            Guid viewingSideId, IEnumerable<Guid> externalParticipantIds)
        {
            if (coordinator == null)
                throw new ArgumentNullException(nameof(coordinator));
            if (viewingSideId == Guid.Empty)
                throw new ArgumentException("Viewing side id cannot be empty.", nameof(viewingSideId));
            if (externalParticipantIds == null)
                throw new ArgumentNullException(nameof(externalParticipantIds));

            // Freeze the caller's designation before reading the simulation.
            // Repeated selectors do not imply repeated world membership.
            var externalIds = new HashSet<Guid>(externalParticipantIds);
            if (coordinator.IsFaulted)
                throw new InvalidOperationException("Cannot capture a faulted battle.");

            var time = coordinator.CurrentTime;
            var space = coordinator.Space;
            var bastions = new List<OwnedBattleBastionState>();
            var external = new List<BattleParticipant>();

            // The domain roster already has a stable order by participant ID.
            foreach (var participant in space.Participants)
            {
                // Check ownership before accessing any internal Bastion data.
                if (participant.SideId != viewingSideId)
                    continue;

                if (participant.Bastion != null)
                {
                    if (!coordinator.TryGetLocalSession(participant.Id, out var session) ||
                        session.Cycle.TurnNumber != time.TurnNumber || session.Cycle.Stage != time.Stage ||
                        session.Cycle.ActionPhaseCount != time.ActionPhaseCount ||
                        session.Cycle.CurrentActionPhase != time.CurrentActionPhase)
                        throw new InvalidOperationException("Own local session is missing or not aligned with the battle clock.");

                    bastions.Add(new OwnedBattleBastionState(participant, session));
                }
                else if (externalIds.Contains(participant.Id))
                    external.Add(participant);
            }

            var roster = OwnedExternalParticipantRosterState.Capture(viewingSideId, external);
            var phase = new BattlePhasePresentationState(time);

            // Detect a changed/faulted boundary rather than publish a mixed
            // snapshot. This is not a concurrent Simulation API.
            if (coordinator.IsFaulted || !ReferenceEquals(time, coordinator.CurrentTime) ||
                !ReferenceEquals(space, coordinator.Space))
                throw new InvalidOperationException("Battle boundary changed during capture.");

            return new OwnedBattlePresentationState(viewingSideId, phase, bastions, roster);
        }
    }
}
