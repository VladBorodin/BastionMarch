using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    public enum ShieldCoverageMode { Unconfigured, Global, Local }
    public enum ShieldSetupStage { Unconfigured, SettingUp, Charging, Ready }

    /// <summary>Immutable proposal state of one installed shield. Callers must
    /// validate phase ownership, commit once and pay energy before accepting a step.</summary>
    public sealed class ShieldModuleState
    {
        public ShieldModuleFeatureDefinition Definition { get; }
        public ShieldFieldState Field { get; }
        public ShieldCoverageMode Mode { get; }
        public GridDirection? Direction { get; }
        public ShieldSetupStage Stage { get; }
        public int SetupPhasesRemaining { get; }

        public ShieldModuleState(ShieldModuleFeatureDefinition definition)
            : this(definition ?? throw new ArgumentNullException(nameof(definition)),
                new ShieldFieldState(definition.Field), ShieldCoverageMode.Unconfigured,
                null, ShieldSetupStage.Unconfigured, 0) { }

        private ShieldModuleState(ShieldModuleFeatureDefinition definition, ShieldFieldState field,
            ShieldCoverageMode mode, GridDirection? direction, ShieldSetupStage stage, int remaining)
        {
            Definition = definition;
            Field = field;
            Mode = mode;
            Direction = direction;
            Stage = stage;
            SetupPhasesRemaining = remaining;
        }

        public bool IsFieldActive(bool hasMaintenancePower) =>
            hasMaintenancePower && Stage == ShieldSetupStage.Ready && !Field.IsDepleted;

        public bool TryRequestConfiguration(BastionHullMask hull, GridPosition moduleOrigin,
            ShieldCoverageMode mode, GridDirection? direction, out ShieldModuleState next)
        {
            if (hull == null)
                throw new ArgumentNullException(nameof(hull));
            next = this;
            if (!hull.Contains(moduleOrigin))
                return false;
            if (mode == ShieldCoverageMode.Global)
            {
                if (!Definition.SupportsGlobal || direction.HasValue)
                    return false;
            }
            else if (mode == ShieldCoverageMode.Local)
            {
                if (!Definition.SupportsLocal || !direction.HasValue)
                    return false;
                var offset = Definition.LocalEmitterOffset.Value;
                long x = (long)moduleOrigin.X + offset.X;
                long deck = (long)moduleOrigin.Deck + offset.Deck;
                if (x >= hull.Width || deck >= hull.DeckCount ||
                    !BastionLocalShieldCoverage.TryGetFaces(hull,
                        new GridPosition((int)x, (int)deck), direction.Value, out _))
                    return false;
            }
            else
                return false;

            if (Mode == mode && Direction == direction)
                return true; // Idempotent request; no additional loss or progress.
            if (Stage == ShieldSetupStage.SettingUp)
                return false; // Finish the current setup before choosing another target.

            long loss = Mode == ShieldCoverageMode.Unconfigured ? 0 :
                Math.Min(Field.CurrentCharge, Definition.ReconfigurationChargeLoss);
            next = new ShieldModuleState(Definition, Field.WithCharge(Field.CurrentCharge - loss),
                mode, direction, ShieldSetupStage.SettingUp, Definition.SetupActionPhases);
            return true;
        }

        // A pure single-phase proposal. No recharge during setup; its final
        // step can activate immediately if enough charge was retained.
        public ShieldModuleState AssessPhase(bool hasMaintenancePower, long availableEnergy, out long energyUsed)
        {
            if (availableEnergy < 0)
                throw new ArgumentOutOfRangeException(nameof(availableEnergy));
            energyUsed = 0;
            if (!hasMaintenancePower || Stage == ShieldSetupStage.Unconfigured)
                return this;
            if (Stage == ShieldSetupStage.SettingUp)
            {
                int remaining = SetupPhasesRemaining - 1;
                var stage = remaining > 0 ? ShieldSetupStage.SettingUp : ActivationStage(Field);
                return new ShieldModuleState(Definition, Field, Mode, Direction, stage, remaining);
            }
            var recovery = ShieldFieldCalculator.AssessRecovery(Field, true, availableEnergy);
            energyUsed = recovery.EnergyUsed;
            var nextStage = Stage == ShieldSetupStage.Ready ? Stage : ActivationStage(recovery.After);
            return new ShieldModuleState(Definition, recovery.After, Mode, Direction, nextStage, 0);
        }

        // Only the contact owner may commit a fresh, already assessed loss.
        internal ShieldModuleState ApplyDirectedContact(ShieldDirectedContactResult contact)
        {
            if (contact == null)
                throw new ArgumentNullException(nameof(contact));
            if (Stage != ShieldSetupStage.Ready || !contact.HasMaintenancePower ||
                !ReferenceEquals(Field, contact.Before))
                throw new InvalidOperationException("Shield changed during contact resolution.");
            if (contact.ChargeSpent == 0)
                return this;
            // Total depletion requires charging back to the activation threshold.
            // A nonempty weakened field remains ready, as before.
            var stage = contact.After.IsDepleted ? ShieldSetupStage.Charging : ShieldSetupStage.Ready;
            return new ShieldModuleState(Definition, contact.After, Mode, Direction, stage, 0);
        }

        private ShieldSetupStage ActivationStage(ShieldFieldState field) =>
            field.CurrentCharge >= Definition.ActivationCharge ? ShieldSetupStage.Ready : ShieldSetupStage.Charging;
    }
}
