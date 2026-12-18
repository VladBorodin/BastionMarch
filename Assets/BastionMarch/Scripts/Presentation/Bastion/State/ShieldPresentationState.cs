using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// One installed module's shield, its stored charge and configured local geometry.
    /// All its edges share this charge. A Bastion-only capture has no authoritative
    /// current phase maintenance grant and cannot assert active protection.
    /// </summary>
    public sealed class ShieldPresentationState
    {
        public Guid BastionId { get; }
        public Guid ModuleId { get; }
        public bool SupportsGlobal { get; }
        public bool SupportsLocal => LocalEmitterCell.HasValue;
        public GridPosition? LocalEmitterCell { get; }
        public ShieldCoverageMode Mode { get; }
        public GridDirection? Direction { get; }
        public ShieldSetupStage Stage { get; }
        public int SetupActionPhases { get; }
        public int SetupPhasesRemaining { get; }
        public long MaximumCharge { get; }
        public long CurrentCharge { get; }
        public long ActivationCharge { get; }
        public bool IsDepleted => CurrentCharge == 0L;

        /// <summary>Conditional domain readiness only; not a power/geometry assessment.</summary>
        public bool IsFieldActiveIfPowered { get; }

        /// <summary>
        /// False when the stored field cannot activate even if powered.
        /// Null when readiness alone cannot establish the phase grant.
        /// A Bastion-only capture never returns true.
        /// </summary>
        public bool? IsFieldActive => IsFieldActiveIfPowered ? (bool?)null : false;

        public BattleShieldGeometryStatus GeometryStatus { get; }
        public IReadOnlyList<ShieldBoundaryPresentationState> Boundaries { get; }

        internal ShieldPresentationState(Guid bastionId, ModuleInstance module, BattleShieldGeometryResult geometry)
        {
            if (module == null)
                throw new ArgumentNullException(nameof(module));
            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));
            var shield = module.Shield;
            if (shield == null || geometry.ParticipantId != bastionId || geometry.ModuleId != module.Id ||
                !ReferenceEquals(geometry.Shield, shield))
                throw new ArgumentException("Field geometry must match the installed shield state.", nameof(geometry));

            BastionId = bastionId;
            ModuleId = module.Id;
            SupportsGlobal = shield.Definition.SupportsGlobal;
            if (shield.Definition.LocalEmitterOffset.HasValue)
            {
                var offset = shield.Definition.LocalEmitterOffset.Value;
                LocalEmitterCell = new GridPosition(checked(module.Position.X + offset.X),
                    checked(module.Position.Deck + offset.Deck));
            }
            Mode = shield.Mode;
            Direction = shield.Direction;
            Stage = shield.Stage;
            SetupActionPhases = shield.Definition.SetupActionPhases;
            SetupPhasesRemaining = shield.SetupPhasesRemaining;
            MaximumCharge = shield.Field.Definition.MaxCharge;
            CurrentCharge = shield.Field.CurrentCharge;
            ActivationCharge = shield.Definition.ActivationCharge;
            IsFieldActiveIfPowered = shield.IsFieldActive(true);
            GeometryStatus = geometry.Status;
            Boundaries = Array.AsReadOnly(geometry.Boundaries.Select(boundary =>
                new ShieldBoundaryPresentationState(boundary)).ToArray());
        }
    }
}
