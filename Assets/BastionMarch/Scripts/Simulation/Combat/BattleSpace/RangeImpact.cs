using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public readonly struct RangeImpactPlate
    {
        public BastionHullFace Face { get; }
        public Guid? ModuleId { get; }
        public long Before { get; }
        public long Remaining { get; }
        public long Damage => Before-Remaining;
        public bool Penetrated { get; }

        internal RangeImpactPlate(BastionHullFace face, Guid? moduleId, long before, long remaining, bool penetrated)
        {
            Face = face;
            ModuleId = moduleId;
            Before = before;
            Remaining = remaining;
            Penetrated = penetrated;
        }
    }

    public readonly struct RangeImpactModule
    {
        public Guid ModuleId { get; }
        public GridPosition Position { get; }
        public int Before { get; }
        public int After { get; }
        public int Damage => Before-After;
        public bool Ignited { get; }

        internal RangeImpactModule(ModuleInstance module, int before, bool ignited)
        {
            ModuleId = module.Id;
            Position = module.Position;
            Before = before;
            After = module.CurrentDurability;
            Ignited = ignited;
        }
    }

    /// <summary>One confirmed contact. The primary plate is first. A module spanning
    /// several struck cells has a single change of durability. Fire in later phases
    /// is recorded separately. Internal damage is visible to the owning side only.</summary>
    public sealed class RangeImpact
    {
        public RangeWeapon Weapon { get; }
        public BattlePosition Point { get; }
        public IReadOnlyList<RangeImpactPlate> Plates { get; }
        public IReadOnlyList<RangeImpactModule> Modules { get; }
        public BastionHullFace Face => Plates[0].Face;
        public long PlateDamage => Plates[0].Damage;
        public long PlateRemaining => Plates[0].Remaining;
        public bool Penetrated => Plates[0].Penetrated;
        public Guid? ModuleId => Modules.Count == 0 ? null : Modules[0].ModuleId;
        public int Damage { get; }
        public bool Ignited { get; }
        public int Heat { get; }
        public bool BurnThrough { get; }

        internal RangeImpact(RangeWeapon weapon, BattlePosition point, List<RangeImpactPlate> plates,
            List<RangeImpactModule> modules, int heat, bool burnThrough)
        {
            Weapon = weapon;
            Point = point;
            Plates = plates.AsReadOnly();
            Modules = modules.AsReadOnly();
            Damage = modules.Sum(m => m.Damage);
            Ignited = modules.Any(m => m.Ignited);
            Heat = heat;
            BurnThrough = burnThrough;
        }
    }

    public sealed partial class GunneryBattery
    {
        private RangeImpactResolver _effects;
        private RangeImpactResolver Effects => _effects ??=
            new RangeImpactResolver(Equipment, Layout.Crew, _control);

        public RangeFireReport Fires => _effects?.Fires ?? RangeFireReport.Empty;
        public int HeatAt(BastionHullFace face) => _effects?.HeatAt(face) ?? 0;

        internal RangeImpact Impact(BastionHullFace face, BattlePosition point, RangeWeapon weapon)
        {
            if (!Mobile && weapon != RangeWeapon.Standard)
                throw new InvalidOperationException("Special armament requires the maneuver range.");
            return Effects.Apply(face, point, weapon);
        }

        private void AdvanceFires(int tick)
        {
            if (Mobile) Effects.AdvanceFires(tick);
        }

        private void PublishFires()
        {
            if (Mobile) Effects.PublishFires();
        }
    }
}
