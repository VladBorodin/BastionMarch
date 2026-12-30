using System;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Equipment carried for inspection. Roof reservations and crew
    /// access are real. No combat firing capability is inferred from a mesh.</summary>
    public static class ConvoyEquipment
    {
        public const string BankId = "convoy.reserve";
        public const string PumpId = "convoy.foam";
        public const string RelayId = "convoy.director";

        internal static ModuleDefinitionCatalog Extend(ModuleDefinitionCatalog catalog)
        {
            ModuleDefinition Cabinet(string id, ModuleCategory category, int mass, int power,
                params IModuleFeatureDefinition[] features) =>
                new(id, "module." + id, category, ModuleType.CommandPost, new GridSize(1,1),
                    mass, mass / 10, 100, 60, 25, 1, power, power, new CrewRequirement(0,0,0), features);
            return new ModuleDefinitionCatalog(catalog.All.Concat(new[]
            {
                Cabinet(BankId, ModuleCategory.Power, 6000, 1,
                    new EnergyAccumulatorFeatureDefinition("reserve", 120, 12, 30)),
                Cabinet(PumpId, ModuleCategory.Maintenance, 4000, 2),
                Cabinet(RelayId, ModuleCategory.Combat, 0, 5)
            }));
        }
    }

    public sealed partial class FirstMarchBattery
    {
        public bool RemoteTurret => Convoy && (Chassis == MarchChassis.Wheeled || Chassis == MarchChassis.Gravity);
        public ModuleInstance TurretPost => At(10, 3,
            RemoteTurret ? ConvoyEquipment.RelayId : ModuleDefinitionIds.CrewedTurretStation);
        public ModuleInstance Reserve => At(9, 3, ConvoyEquipment.BankId);
        public ModuleInstance FirePump => At(11, 3, ConvoyEquipment.PumpId);
        public BastionExteriorAttachment RoofGun { get; private set; }
        public BastionExteriorAttachment Radar { get; private set; }
        public BastionExteriorAttachment Flak { get; private set; }

        private void FitConvoy()
        {
            Place(ConvoyEquipment.BankId, 9, 3);
            Place(RemoteTurret ? ConvoyEquipment.RelayId : ModuleDefinitionIds.CrewedTurretStation, 10, 3);
            Place(ConvoyEquipment.PumpId, 11, 3);
            var axis = new BastionHullFace(TurretPost.Position, GridDirection.Up);
            var seat = RemoteTurret ? null : new BastionExteriorSocketBinding(TurretPost.Id, "turret", axis);
            RoofGun = MountRoof(RemoteTurret ? RoofEquipmentKind.FullyAutomatedTurret :
                RoofEquipmentKind.CrewedTurret, 9.5m, 11.5m, 1.15m, seat);
            if (!RemoteTurret)
                Require(Hull.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), axis,
                    BastionExteriorOpeningType.Hatch, .31m, .69m,
                    new BastionExteriorSocketBinding(TurretPost.Id, "ladder", axis))));
            Radar = MountRoof(RoofEquipmentKind.Radar, 5.5m, 6.5m, 1.55m);
            Flak = MountRoof(RoofEquipmentKind.FixedAirDefense, 11.5m, 12m, .86m);
        }

        private BastionExteriorAttachment MountRoof(RoofEquipmentKind kind, decimal from, decimal to,
            decimal height, BastionExteriorSocketBinding socket = null)
        {
            var zone = new BastionAttachmentLocalBounds(from, 4, to, 4 + height);
            Require(BastionRoofPlacement.Assess(Hull, kind, zone) == RoofPlacementResult.Available);
            var faces = Enumerable.Range((int)from, (int)Math.Ceiling(to) - (int)from)
                .Select(x => new BastionHullFace(new GridPosition(x,3), GridDirection.Up));
            var bounds = new[] { zone };
            var mount = new BastionExteriorAttachment(Guid.NewGuid(), faces, bounds, bounds, bounds, socket);
            Require(Hull.TryInstallExteriorAttachment(mount));
            return mount;
        }
    }
}
