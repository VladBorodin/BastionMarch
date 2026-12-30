using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Local combat drill for the tracked convoy battery. One Apply per
    /// confirmed contact, in owner-defined order. No targeting or RNG here.
    /// The public constructor claims a fresh roster for isolated exercises.
    /// The live range keeps its resolver private and owns the only clock.
    /// </summary>
    public sealed partial class RangeImpactResolver
    {
        private readonly FirstMarchBattery _battery;
        private readonly FirstMarchCrew _crew;
        private readonly DamageControl _control;
        private Bastion Hull => _battery.Hull;
        public DamageControlReport Repair => _control.Last;

        private static readonly WeaponImpactProfile Standard = new(42,0,0);
        private static readonly WeaponImpactProfile Piercing = new(110,0,0);
        private static readonly WeaponImpactProfile Explosive = new(0,132,0,explosiveRadius:4);
        private static readonly WeaponImpactProfile Incendiary = new(0,0,32);
        private static readonly WeaponImpactProfile Pulse = new(0,0,48);
        private static readonly WeaponImpactProfile Sustained = new(0,0,30);
        private static readonly WeaponImpactProfile Plasma = new(0,0,118);
        private static readonly WeaponImpactProfile Burst = new(8,0,0);

        public static WeaponImpactProfile Profile(RangeWeapon weapon) => weapon switch
        {
            RangeWeapon.Standard => Standard,
            RangeWeapon.Piercing => Piercing,
            RangeWeapon.HighExplosive => Explosive,
            RangeWeapon.Incendiary => Incendiary,
            RangeWeapon.Laser => Pulse,
            RangeWeapon.ContinuousLaser => Sustained,
            RangeWeapon.Plasma => Plasma,
            RangeWeapon.MachineGun => Burst,
            _ => throw new ArgumentOutOfRangeException(nameof(weapon))
        };

        public RangeImpactResolver(FirstMarchBattery battery, FirstMarchCrew crew)
            : this(battery, crew, null) { }

        internal RangeImpactResolver(FirstMarchBattery battery, FirstMarchCrew crew, DamageControl control)
        {
            _battery = battery ?? throw new ArgumentNullException(nameof(battery));
            _crew = crew ?? throw new ArgumentNullException(nameof(crew));
            if (!battery.Convoy || battery.Chassis != MarchChassis.Tracked)
                throw new ArgumentException("Expected a tracked convoy battery.", nameof(battery));
            _control = control ?? new DamageControl(battery,crew);
        }

        public const int BurnThreshold = 30;
        public const int CoolingPerPhase = 3;
        private readonly Dictionary<BastionHullFace,int> _heat = new();
        private readonly HashSet<BastionHullFace> _heated = new();
        public int HeatAt(BastionHullFace face) => _heat.TryGetValue(face, out int units) ? units : 0;

        private void Cool()
        {
            if (_heat.Count == 0) return;
            foreach (var face in _heat.Keys.ToArray())
            {
                if (_heated.Contains(face)) continue;
                int next = _heat[face]-CoolingPerPhase;
                if (next <= 0) _heat.Remove(face);
                else _heat[face] = next;
            }
            _heated.Clear();
        }

        private sealed class Dose
        {
            internal readonly ModuleInstance Module;
            internal int Damage;
            internal int Fire;
            internal Dose(ModuleInstance module) => Module = module;
        }

        public RangeImpact Apply(BastionHullFace face, BattlePosition point, RangeWeapon weapon)
        {
            var profile = Profile(weapon);
            Hull.EnsureTurnSessionAvailable();
            if (_pending != null) throw new InvalidOperationException("The phase is closing.");
            if (!Hull.TryGetBaseArmor(face, out var armor))
                throw new ArgumentException("Expected an exterior plate.", nameof(face));
            var plates = new List<RangeImpactPlate>(3);
            var doses = new List<Dose>(3);
            bool burn = false;
            void DoseAt(GridPosition cell, long units, int fire = 0)
            {
                if (units <= 0 || !Hull.TryGetModuleAt(cell,out var module)) return;
                var dose = doses.FirstOrDefault(d => d.Module == module);
                if (dose == null) doses.Add(dose = new Dose(module));
                dose.Damage += (int)units;
                dose.Fire = Math.Max(dose.Fire, fire);
            }

            long Transmit(BastionHullFace panel, ArmorDirectedImpactKind kind, long units)
            {
                if (!Hull.TryGetBaseArmor(panel,out var layer))
                    throw new InvalidOperationException("The exterior plate is missing.");
                var result = ArmorDirectedContactCalculator.Assess(layer,kind,units);
                long passed = ThroughSeal(panel,result.ResidualUnits);
                Record(panel,layer,result.IntegrityLoss,passed>0,plates);
                return passed;
            }

            switch (weapon)
            {
                case RangeWeapon.Standard:
                    // Legacy spall: an empty cell admits a single downward search.
                    // A plate hit and a module hit may coexist without penetration.
                    var cell = face.Cell;
                    if (!Hull.TryGetModuleAt(cell,out var post) && cell.Deck>0)
                        Hull.TryGetModuleAt(new GridPosition(cell.X,cell.Deck-1),out post);
                    if (HazardsEnabled)
                    {
                        // The reinforced drill distinguishes behind-plate spall,
                        // the strike opening a hole and a strike already inside.
                        int severity = armor.IsDestroyed ? 65 : armor.CurrentIntegrity < profile.KineticUnits
                            ? 35 : armor.IsIntact ? 8 : 18;
                        long dose = ThroughSeal(face,Math.Max(1,(post?.Definition.MaxDurability ?? 100)*severity/100));
                        Record(face,armor,profile.KineticUnits,armor.CurrentIntegrity < profile.KineticUnits && dose > 0,plates);
                        if (post != null) DoseAt(post.Position,dose);
                        break;
                    }
                    Record(face,armor,profile.KineticUnits,armor.IsDestroyed,plates);
                    if (post != null)
                    {
                        int percent = armor.IsDestroyed ? 59 : armor.CurrentIntegrity < 75 ? 45 : 39;
                        DoseAt(post.Position,Math.Max(1,post.Definition.MaxDurability*percent/100));
                    }
                    break;
                case RangeWeapon.Piercing:
                    long residual = Transmit(face,ArmorDirectedImpactKind.Kinetic,profile.KineticUnits);
                    long first = Hull.TryGetModuleAt(face.Cell,out var front)
                        ? Math.Min(front.CurrentDurability,residual*2/3) : 0;
                    DoseAt(face.Cell,first);
                    // Two adjacent cells along the inward normal. An empty
                    // cell can transmit the remainder, a gap in the hull cannot.
                    var beyond = new GridPosition(2*face.Cell.X-face.AdjacentCell.X,
                        2*face.Cell.Deck-face.AdjacentCell.Deck);
                    if (Hull.HullMask.Contains(beyond) && Hull.TryGetModuleAt(beyond,out var back) && back != front)
                        DoseAt(beyond,ThroughPartition(new GridBoundarySegment(face.Cell,beyond),residual-first));
                    break;
                case RangeWeapon.HighExplosive:
                case RangeWeapon.Plasma:
                    // Reserve two side portions before applying the centre.
                    // A missing neighboring plate never increases central damage.
                    bool plasma = weapon == RangeWeapon.Plasma;
                    var channel = plasma ? ArmorDirectedImpactKind.Thermal : ArmorDirectedImpactKind.Kinetic;
                    long side = plasma ? 28 : 38;
                    long total = plasma ? profile.ThermalUnits : profile.ExplosiveUnits;
                    DoseAt(face.Cell,Transmit(face,channel,total-2*side),plasma ? 3 : 0);
                    foreach (var panel in AdjacentPlates(face,profile.ExplosiveRadius ?? 4m))
                        DoseAt(panel.Cell,Transmit(panel,channel,side));
                    break;
                case RangeWeapon.Incendiary:
                    DoseAt(face.Cell,Transmit(face,ArmorDirectedImpactKind.Thermal,profile.ThermalUnits),6);
                    break;
                case RangeWeapon.Laser:
                case RangeWeapon.ContinuousLaser:
                    // Reserve part of each pulse on this particular face. Only
                    // when enough heat accumulates is that portion spent.
                    int deposit = weapon == RangeWeapon.Laser ? 12 : 10;
                    int heat = HeatAt(face)+deposit;
                    burn = heat >= BurnThreshold;
                    int released = burn ? BurnThreshold : 0;
                    _heat[face] = heat-released;
                    _heated.Add(face);
                    DoseAt(face.Cell,Transmit(face,ArmorDirectedImpactKind.Thermal,
                        profile.ThermalUnits-deposit+released),burn ? 4 : 0);
                    break;
                case RangeWeapon.MachineGun:
                    DoseAt(face.Cell,Transmit(face,ArmorDirectedImpactKind.Kinetic,profile.KineticUnits));
                    break;
            }

            var modules = new List<RangeImpactModule>(doses.Count);
            foreach (var dose in doses)
            {
                int before = dose.Module.CurrentDurability;
                dose.Module.ApplyDamage(dose.Damage);
                if (HazardsEnabled && plates[0].Penetrated && before-dose.Module.CurrentDurability >= 30)
                    _spall.Add(dose.Module);
                bool ignited = dose.Fire > 0 && dose.Module.CurrentDurability > 0;
                if (ignited) Ignite(dose.Module,dose.Fire);
                modules.Add(new RangeImpactModule(dose.Module,before,ignited));
            }
            return new RangeImpact(weapon,point,plates,modules,HeatAt(face),burn);
        }

        // A temporary closure has a finite reserve against the residual
        // effect, not the resistance or the hit points of a new plate.
        private long ThroughSeal(BastionHullFace face, long units)
        {
            if (!HazardsEnabled || units <= 0 ||
                !Hull.TryGetEmergencySeal(face,out var seal) || seal.IsDestroyed) return units;
            long absorbed = Math.Min(units,seal.CurrentIntegrity);
            if (!Hull.TryApplyEmergencySealDamage(face,absorbed,out _))
                throw new InvalidOperationException("The emergency seal changed during a confirmed hit.");
            return units-absorbed;
        }

        private void Record(BastionHullFace face, ArmorLayerState before, long damage, bool penetrated,
            List<RangeImpactPlate> plates)
        {
            if (!Hull.TryApplyBaseArmorDamage(face,Math.Min(damage,before.CurrentIntegrity),out var after))
                throw new InvalidOperationException("Range armour could not record a confirmed hit.");
            Hull.TryGetModuleAt(face.Cell,out var module);
            plates.Add(new RangeImpactPlate(face,module?.Id,before.CurrentIntegrity,after.CurrentIntegrity,penetrated));
        }

        private long ThroughPartition(GridBoundarySegment partition, long units)
        {
            if (Hull.TryGetPartitionReinforcement(partition,out var extra))
            {
                var hit = ArmorDirectedContactCalculator.Assess(extra,ArmorDirectedImpactKind.Kinetic,units);
                if (!Hull.TryApplyPartitionReinforcementDamage(partition,hit.IntegrityLoss,out _))
                    throw new InvalidOperationException("Reinforcement is unavailable.");
                units = hit.ResidualUnits;
            }
            if (!Hull.TryGetPartitionArmor(partition,out var armor)) return units;
            var result = ArmorDirectedContactCalculator.Assess(armor,ArmorDirectedImpactKind.Kinetic,units);
            if (!Hull.TryApplyPartitionArmorDamage(partition,result.IntegrityLoss,out _))
                throw new InvalidOperationException("Partition is unavailable.");
            return result.ResidualUnits;
        }

        // A step in the contour may move the neighboring plate onto a
        // different deck. Only the nearest parallel plate on each side counts.
        private IEnumerable<BastionHullFace> AdjacentPlates(BastionHullFace face, decimal radius)
        {
            bool roof = face.Direction == GridDirection.Up || face.Direction == GridDirection.Down;
            foreach (int side in new[] {-1,1})
            {
                BastionHullFace? nearest = null;
                decimal best = radius*radius;
                foreach (var candidate in Hull.HullMask.EnumerateExteriorFaces())
                {
                    if (candidate.Direction != face.Direction) continue;
                    int dx = candidate.Cell.X-face.Cell.X, dy = candidate.Cell.Deck-face.Cell.Deck;
                    if ((roof ? dx : dy) != side) continue;
                    int distance = 9*dx*dx + 4*dy*dy;
                    if (distance > best || nearest.HasValue && distance == best) continue;
                    nearest = candidate;
                    best = distance;
                }
                if (nearest.HasValue) yield return nearest.Value;
            }
        }
    }
}
