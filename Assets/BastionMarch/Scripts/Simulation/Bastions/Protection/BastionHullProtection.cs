using System.Collections.Generic;

namespace BastionMarch.Simulation.Bastions.Protection
{
    // Owns the protective stack by hull face. Bastion checks topology,
    // construction permissions and the other components before writing.
    internal sealed class BastionHullProtection
    {
        internal ArmorLayerDefinition BaseArmorDefinition { get; private set; }
        // Untouched faces share the definition, not mutable integrity.
        private readonly Dictionary<BastionHullFace, ArmorLayerState> _baseArmorDamage = new();
        private readonly Dictionary<BastionHullFace, ArmorLayerState> _additionalArmorPlates = new();
        // A temporary seal is not a layer of armor.
        private readonly Dictionary<BastionHullFace, BastionEmergencySealState> _emergencySeals = new();

        internal bool TryConfigureBaseArmor(ArmorLayerDefinition definition)
        {
            if (BaseArmorDefinition != null)
                return false;
            BaseArmorDefinition = definition;
            return true;
        }

        internal bool TryGetBaseArmor(BastionHullFace face, out ArmorLayerState state)
        {
            state = null;
            if (BaseArmorDefinition == null)
                return false;
            if (!_baseArmorDamage.TryGetValue(face, out state))
                state = new ArmorLayerState(BaseArmorDefinition);
            return true;
        }

        internal bool TryApplyBaseArmorDamage(BastionHullFace face, long amount, out ArmorLayerState state)
        {
            if (!TryGetBaseArmor(face, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            if (!state.IsIntact)
                _baseArmorDamage[face] = state;
            return true;
        }

        internal int AdditionalArmorPlateCount => _additionalArmorPlates.Count;

        internal bool HasAdditionalArmorPlate(BastionHullFace face) => _additionalArmorPlates.ContainsKey(face);

        internal bool TryInstallAdditionalArmorPlate(BastionHullFace face, ArmorLayerDefinition definition)
        {
            if (HasAdditionalArmorPlate(face))
                return false;
            _additionalArmorPlates.Add(face, new ArmorLayerState(definition));
            return true;
        }

        internal bool TryGetAdditionalArmorPlate(BastionHullFace face, out ArmorLayerState state) =>
            _additionalArmorPlates.TryGetValue(face, out state);

        internal bool TryApplyAdditionalArmorDamage(BastionHullFace face, long amount, out ArmorLayerState state)
        {
            if (!TryGetAdditionalArmorPlate(face, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            _additionalArmorPlates[face] = state;
            return true;
        }

        internal bool TryRemoveAdditionalArmorPlate(BastionHullFace face, out ArmorLayerState state)
        {
            if (!TryGetAdditionalArmorPlate(face, out state))
                return false;
            return _additionalArmorPlates.Remove(face);
        }

        internal bool TryGetEmergencySeal(BastionHullFace face, out BastionEmergencySealState state) =>
            _emergencySeals.TryGetValue(face, out state);

        internal bool TryInstallEmergencySeal(BastionHullFace face, long maxIntegrity,
            BastionArmorBreachSnapshot breach, out BastionEmergencySealState state)
        {
            state = null;
            // A face with a declared opening needs interval-specific repair rules.
            if (!breach.IsBreached || breach.HasOpening || breach.IsEmergencySealed)
                return false;
            state = new BastionEmergencySealState(maxIntegrity);
            _emergencySeals[face] = state;
            return true;
        }

        internal bool TryApplyEmergencySealDamage(BastionHullFace face, long amount,
            out BastionEmergencySealState state)
        {
            state = null;
            if (!TryGetEmergencySeal(face, out var current) || current.IsDestroyed)
                return false;
            state = current.WithIntegrityDamage(amount);
            _emergencySeals[face] = state;
            return true;
        }
    }
}
