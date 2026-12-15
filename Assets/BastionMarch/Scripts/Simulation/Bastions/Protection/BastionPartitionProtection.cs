using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions.Protection
{
    // Owns historical state by canonical edge. Bastion decides whether an edge
    // is currently exposed and whether construction changes are permitted.
    internal sealed class BastionPartitionProtection
    {
        internal ArmorLayerDefinition Definition { get; private set; }
        private readonly Dictionary<GridBoundarySegment, ArmorLayerState> _armorDamage = new();
        private readonly Dictionary<GridBoundarySegment, ArmorLayerState> _reinforcements = new();
        private readonly Dictionary<GridBoundarySegment, BattleInteriorIsolationState> _isolation = new();

        internal bool TryConfigureIsolation(GridBoundarySegment boundary, BattleInteriorIsolationState declaredState)
        {
            if (_isolation.ContainsKey(boundary))
                return false;
            _isolation.Add(boundary, declaredState);
            return true;
        }

        internal bool TryGetIsolation(GridBoundarySegment boundary, out BattleInteriorIsolationState declaredState) =>
            _isolation.TryGetValue(boundary, out declaredState);

        internal bool TryConfigureArmor(ArmorLayerDefinition definition)
        {
            if (Definition != null)
                return false;
            Definition = definition;
            return true;
        }

        internal bool TryGetArmor(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            state = null;
            if (Definition == null)
                return false;
            if (!_armorDamage.TryGetValue(boundary, out state))
                state = new ArmorLayerState(Definition);
            return true;
        }

        internal bool TryApplyArmorDamage(GridBoundarySegment boundary, long amount, out ArmorLayerState state)
        {
            if (!TryGetArmor(boundary, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            if (!state.IsIntact)
                _armorDamage[boundary] = state;
            return true;
        }

        internal bool TryInstallReinforcement(GridBoundarySegment boundary, ArmorLayerDefinition definition)
        {
            if (_reinforcements.ContainsKey(boundary))
                return false;
            _reinforcements.Add(boundary, new ArmorLayerState(definition));
            return true;
        }

        internal bool TryGetReinforcement(GridBoundarySegment boundary, out ArmorLayerState state) =>
            _reinforcements.TryGetValue(boundary, out state);

        internal bool TryApplyReinforcementDamage(GridBoundarySegment boundary, long amount, out ArmorLayerState state)
        {
            if (!TryGetReinforcement(boundary, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            _reinforcements[boundary] = state;
            return true;
        }

        internal bool TryRemoveReinforcement(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            if (!_reinforcements.TryGetValue(boundary, out state))
                return false;
            return _reinforcements.Remove(boundary);
        }
    }
}
