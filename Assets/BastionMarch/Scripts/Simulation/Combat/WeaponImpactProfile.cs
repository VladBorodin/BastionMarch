using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable, abstract game effect components. Values describe one round,
    /// or one action for ammunition-free weapons. They are not damage results,
    /// physical energy, penetration or resource costs.
    /// </summary>
    public sealed class WeaponImpactProfile
    {
        public long KineticUnits { get; }
        public long ExplosiveUnits { get; }
        public long ThermalUnits { get; }
        // Explicit game-space radius. Missing is not a default or a zero-size effect.
        public decimal? ExplosiveRadius { get; }
        // Optional explicit accounting metadata, not an additional effect.
        public BattleInteriorEffectBudget InteriorEffectBudget { get; }
        // Opt-in game rule for a completed instantaneous beam only.
        public bool AppliesTerminalBeamModuleEffect { get; }

        // Opt-in equipment effect from the reserved origin fragment share only.
        public bool AppliesOriginFragmentModuleEffect { get; }

        // Separate opt-in: reserve and resolve neighboring fragment protection.
        public bool ResolvesNeighborFragmentProtection { get; }

        // Separate opt-in: spend only the reached neighbor fragment remainder.
        public bool AppliesNeighborFragmentModuleEffect { get; }

        // Explicit game rule for delivery of reserved interior pressure shares.
        public bool ResolvesInteriorPressureDelivery { get; }

        // Separate opt-in: spend only confirmed interior pressure shares.
        public bool AppliesInteriorPressureModuleEffect { get; }

        public BattleInteriorPressureCrewProfile PressureCrewProfile { get; }
        public BattleInteriorFragmentCrewProfile FragmentCrewProfile { get; }
        public BattleTerminalBeamCrewProfile TerminalBeamCrewProfile { get; }
        public bool AppliesPressureCrewEffects { get; }
        public bool AppliesFragmentCrewEffects { get; }
        public bool AppliesTerminalBeamCrewEffects { get; }

        public WeaponImpactProfile(long kineticUnits, long explosiveUnits, long thermalUnits,
            decimal? explosiveRadius = null, BattleInteriorEffectBudget interiorEffectBudget = null,
            bool appliesTerminalBeamModuleEffect = false, bool appliesOriginFragmentModuleEffect = false,
            bool resolvesNeighborFragmentProtection = false, bool appliesNeighborFragmentModuleEffect = false,
            bool resolvesInteriorPressureDelivery = false, bool appliesInteriorPressureModuleEffect = false,
            BattleInteriorPressureCrewProfile pressureCrewProfile = null,
            BattleInteriorFragmentCrewProfile fragmentCrewProfile = null,
            BattleTerminalBeamCrewProfile terminalBeamCrewProfile = null,
            bool appliesPressureCrewEffects = false, bool appliesFragmentCrewEffects = false,
            bool appliesTerminalBeamCrewEffects = false)
        {
            if (kineticUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(kineticUnits));
            if (explosiveUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(explosiveUnits));
            if (thermalUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(thermalUnits));
            if (kineticUnits == 0 && explosiveUnits == 0 && thermalUnits == 0)
                throw new ArgumentException("At least one game effect component must be positive.");
            if (explosiveRadius.HasValue && explosiveRadius.Value <= 0m)
                throw new ArgumentOutOfRangeException(nameof(explosiveRadius));
            if (explosiveRadius.HasValue && explosiveUnits == 0L)
                throw new ArgumentException("An explosive radius requires an explosive component.", nameof(explosiveRadius));

            if (interiorEffectBudget != null && (explosiveUnits == 0L ||
                interiorEffectBudget.TotalUnits != explosiveUnits))
                throw new ArgumentException("Interior allocation must match a positive area budget.", nameof(interiorEffectBudget));

            if (appliesTerminalBeamModuleEffect && (kineticUnits != 0L || explosiveUnits != 0L || thermalUnits == 0L))
                throw new ArgumentException("Terminal beam module effect requires a thermal-only game profile.", nameof(appliesTerminalBeamModuleEffect));

            if (appliesOriginFragmentModuleEffect && (interiorEffectBudget == null ||
                interiorEffectBudget.FragmentUnits == 0L))
                throw new ArgumentException("Origin fragment module effect requires a positive explicit fragment budget.", nameof(appliesOriginFragmentModuleEffect));

            if (resolvesNeighborFragmentProtection && !appliesOriginFragmentModuleEffect)
                throw new ArgumentException("Neighbor fragment protection requires the origin fragment rule.", nameof(resolvesNeighborFragmentProtection));

            if (appliesNeighborFragmentModuleEffect && !resolvesNeighborFragmentProtection)
                throw new ArgumentException("Neighbor fragment module effect requires resolved neighbor protection.", nameof(appliesNeighborFragmentModuleEffect));

            if (resolvesInteriorPressureDelivery && (interiorEffectBudget == null || interiorEffectBudget.PressureUnits == 0L))
                throw new ArgumentException("Interior pressure delivery requires a positive explicit pressure budget.", nameof(resolvesInteriorPressureDelivery));

            if (appliesInteriorPressureModuleEffect && !resolvesInteriorPressureDelivery)
                throw new ArgumentException("Interior pressure module effect requires resolved pressure delivery.", nameof(appliesInteriorPressureModuleEffect));

            if (pressureCrewProfile != null && !resolvesInteriorPressureDelivery)
                throw new ArgumentException("Pressure crew planning requires resolved pressure delivery.", nameof(pressureCrewProfile));

            if (fragmentCrewProfile != null && !appliesOriginFragmentModuleEffect)
                throw new ArgumentException("Fragment crew planning requires the resolved origin fragment rule.", nameof(fragmentCrewProfile));
            // Combined channels require both commits: the second plan must
            // observe the living composition after the first committed effect.
            if (fragmentCrewProfile != null && pressureCrewProfile != null &&
                (!appliesPressureCrewEffects || !appliesFragmentCrewEffects))
                throw new ArgumentException("Combined crew channels require ordered phase application.", nameof(fragmentCrewProfile));

            if (terminalBeamCrewProfile != null && !appliesTerminalBeamModuleEffect)
                throw new ArgumentException("Terminal beam crew planning requires the terminal module effect.", nameof(terminalBeamCrewProfile));

            if (appliesPressureCrewEffects && pressureCrewProfile == null)
                throw new ArgumentException("Pressure crew application requires a crew profile.", nameof(appliesPressureCrewEffects));

            if (appliesFragmentCrewEffects && fragmentCrewProfile == null)
                throw new ArgumentException("Fragment crew application requires a crew profile.", nameof(appliesFragmentCrewEffects));
            if (appliesTerminalBeamCrewEffects && terminalBeamCrewProfile == null)
                throw new ArgumentException("Terminal beam crew application requires a crew profile.", nameof(appliesTerminalBeamCrewEffects));

            AppliesFragmentCrewEffects = appliesFragmentCrewEffects;
            AppliesTerminalBeamCrewEffects = appliesTerminalBeamCrewEffects;
            AppliesPressureCrewEffects = appliesPressureCrewEffects;
            TerminalBeamCrewProfile = terminalBeamCrewProfile;
            FragmentCrewProfile = fragmentCrewProfile;
            PressureCrewProfile = pressureCrewProfile;
            KineticUnits = kineticUnits;
            ExplosiveUnits = explosiveUnits;
            ThermalUnits = thermalUnits;
            ExplosiveRadius = explosiveRadius;
            InteriorEffectBudget = interiorEffectBudget;
            AppliesTerminalBeamModuleEffect = appliesTerminalBeamModuleEffect;
            AppliesOriginFragmentModuleEffect = appliesOriginFragmentModuleEffect;
            ResolvesNeighborFragmentProtection = resolvesNeighborFragmentProtection;
            AppliesNeighborFragmentModuleEffect = appliesNeighborFragmentModuleEffect;
            ResolvesInteriorPressureDelivery = resolvesInteriorPressureDelivery;
            AppliesInteriorPressureModuleEffect = appliesInteriorPressureModuleEffect;
        }
    }
}
