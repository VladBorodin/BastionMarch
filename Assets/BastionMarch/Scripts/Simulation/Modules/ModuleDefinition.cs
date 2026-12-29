using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Modules
{
    public sealed class ModuleDefinition
    {
        public string Id { get; }
        public string NameLocalizationKey { get; }

        public ModuleCategory Category { get; }
        public ModuleType Type { get; }

        public GridSize Size { get; }

        /// <summary>
        /// Brigade locations inside this module need an explicit deck. The
        /// legacy module-only placement and connectivity APIs cannot safely
        /// represent travel through a cargo shaft.
        /// </summary>
        public bool RequiresDeckAwareTraversal => Type == ModuleType.CargoShaft;

        /// <summary>Construction limit units; zero for non-shield modules.</summary>
        public int ShieldInstallationCost { get; }

        public int MassKg { get; }
        public int Cost { get; }

        public int MaxDurability { get; }
        public int DamagedDurabilityThreshold { get; }
        public int CriticalDurabilityThreshold { get; }

        public int IdlePowerConsumption { get; }
        public int ActivePowerConsumption { get; }
        public int HeatGeneration { get; }

        public CrewRequirement CrewRequirement { get; }

        public IReadOnlyList<IModuleFeatureDefinition> Features { get; }

        public ModuleDefinition(
            string id,
            string nameLocalizationKey,
            ModuleCategory category,
            ModuleType type,
            GridSize size,
            int massKg,
            int cost,
            int maxDurability,
            int damagedDurabilityThreshold,
            int criticalDurabilityThreshold,
            int idlePowerConsumption,
            int activePowerConsumption,
            int heatGeneration,
            CrewRequirement crewRequirement,
            IEnumerable<IModuleFeatureDefinition> features)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException(
                    "Module id cannot be empty.",
                    nameof(id));
            }

            if (string.IsNullOrWhiteSpace(nameLocalizationKey))
            {
                throw new ArgumentException(
                    "Module name cannot be empty.",
                    nameof(nameLocalizationKey));
            }

            // A default GridSize bypasses its parameterized constructor.
            // Validate before a definition can enter a placement index.
            if (size.Width <= 0 || size.Height <= 0 ||
                (long)size.Width * size.Height > int.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(size),
                    "Module footprint must contain a positive, representable number of cells.");
            }

            if (type == ModuleType.CargoShaft && (size.Width != 1 || size.Height < 2))
                throw new ArgumentOutOfRangeException(nameof(size),
                    "A cargo shaft must occupy exactly one column and at least two continuous decks.");

            if (massKg < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(massKg));
            }

            if (cost < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cost));
            }

            if (maxDurability <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDurability));
            }

            if (criticalDurabilityThreshold < 0 ||
                criticalDurabilityThreshold > damagedDurabilityThreshold)
            {
                throw new ArgumentException(
                    "Critical threshold must be between zero and damaged threshold.");
            }

            if (damagedDurabilityThreshold > maxDurability)
            {
                throw new ArgumentException(
                    "Damaged threshold cannot exceed maximum durability.");
            }

            if (idlePowerConsumption < 0 ||
                activePowerConsumption < idlePowerConsumption)
            {
                throw new ArgumentException(
                    "Active power consumption cannot be lower than idle consumption.");
            }

            if (heatGeneration < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(heatGeneration));
            }

            Id = id;
            NameLocalizationKey = nameLocalizationKey;
            Category = category;
            Type = type;
            Size = size;
            MassKg = massKg;
            Cost = cost;

            MaxDurability = maxDurability;
            DamagedDurabilityThreshold = damagedDurabilityThreshold;
            CriticalDurabilityThreshold = criticalDurabilityThreshold;

            IdlePowerConsumption = idlePowerConsumption;
            ActivePowerConsumption = activePowerConsumption;
            HeatGeneration = heatGeneration;

            CrewRequirement = crewRequirement ??
                throw new ArgumentNullException(nameof(crewRequirement));

            var featureList = features == null
                ? new List<IModuleFeatureDefinition>()
                : features.ToList();

            if (featureList.OfType<CrewShelterFeatureDefinition>().Count() > 1)
                throw new ArgumentException("Only one crew shelter profile per module is supported.", nameof(features));

            var shields = featureList.OfType<ShieldModuleFeatureDefinition>().ToArray();
            if (shields.Length > 1)
                throw new ArgumentException("Only one shield field per module is supported.", nameof(features));
            if (shields.Length == 1)
            {
                if (activePowerConsumption <= 0)
                    throw new ArgumentException("Shield modules require active power consumption.", nameof(activePowerConsumption));
                // Derive the cost from the occupied footprint, not a mutable mode
                // or an independently supplied value that could bypass the limit.
                switch ((long)size.Width * size.Height)
                {
                    case 1: ShieldInstallationCost = 3; break;
                    case 2: ShieldInstallationCost = 4; break;
                    case 4: ShieldInstallationCost = 6; break;
                    default: throw new ArgumentException("Shield modules must occupy one, two or four cells.", nameof(size));
                }
                var offset = shields[0].LocalEmitterOffset;
                if (offset.HasValue && (offset.Value.X >= size.Width || offset.Value.Deck >= size.Height))
                    throw new ArgumentException("Shield emitter must lie within its module.", nameof(features));
            }

            var exteriorKeys = new HashSet<string>(StringComparer.Ordinal);
            var linkedWeaponKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var socket in featureList.OfType<ExteriorSocketFeatureDefinition>())
            {
                if (!exteriorKeys.Add(socket.SocketKey))
                    throw new ArgumentException("Duplicate exterior socket key.", nameof(features));
                if (!socket.IsOnPerimeter(size))
                    throw new ArgumentException("Exterior socket must lie on the module perimeter.", nameof(features));
                if (socket.WeaponMountKey == null)
                    continue;
                if (!linkedWeaponKeys.Add(socket.WeaponMountKey))
                    throw new ArgumentException("A weapon mount can reference only one exterior socket.", nameof(features));
                if (featureList.OfType<WeaponMountFeatureDefinition>().Count(mount =>
                    string.Equals(mount.MountKey, socket.WeaponMountKey, StringComparison.Ordinal)) != 1)
                    throw new ArgumentException("Exterior socket must reference exactly one weapon mount in the same module.", nameof(features));
            }

            var motors = featureList.OfType<PropulsionFeatureDefinition>().ToArray();
            if (motors.Any(motor => motor.RunningGear != null))
            {
                var sockets = featureList.OfType<ExteriorSocketFeatureDefinition>()
                    .Where(socket => socket.Function == ExteriorSocketFunction.RunningGearMount).ToArray();
                if (motors.Length != 1 || type != ModuleType.MachineRoom ||
                    size.Width != motors[0].RunningGear.DriveSize.Width ||
                    size.Height != motors[0].RunningGear.DriveSize.Height ||
                    sockets.Length != 1 || sockets[0].Direction != GridDirection.Down)
                    throw new ArgumentException("A drive needs its matching room footprint, one motor and one bottom socket.",
                        nameof(features));
            }

            Features = new ReadOnlyCollection<IModuleFeatureDefinition>(
                featureList);
        }

        public bool TryGetFeature<TFeature>(out TFeature feature)
            where TFeature : class, IModuleFeatureDefinition
        {
            feature = Features.OfType<TFeature>().FirstOrDefault();
            return feature != null;
        }

        public IReadOnlyList<TFeature> GetFeatures<TFeature>()
            where TFeature : class, IModuleFeatureDefinition
        {
            return Features
                .OfType<TFeature>()
                .ToArray();
        }
    }
}
