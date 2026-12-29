using System;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    public enum RoofEquipmentKind
    {
        CrewedTurret, // Includes partially automated turrets.
        FullyAutomatedTurret,
        Antenna,
        Radar,
        MachineGun,
        FixedAirDefense
    }

    public enum RoofPlacementResult
    {
        Available,
        InvalidFootprint,
        NotOnRoof,
        MountingZoneOccupied,
        OpeningConflict,
        AxisOnCellBoundary,
        MissingGunneryStation,
        MissingTurretSockets,
        SocketOccupied,
        HatchBlocked
    }

    /// <summary>
    /// Construction preview for a new exterior installation. The bottom of its
    /// mounting zone rests on the roof. Does not reserve space, cut a hatch,
    /// establish a crew route or check operational readiness.
    /// </summary>
    public static class BastionRoofPlacement
    {
        public static RoofPlacementResult Assess(Bastion bastion, RoofEquipmentKind kind,
            BastionAttachmentLocalBounds mountingZone)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (!Enum.IsDefined(typeof(RoofEquipmentKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (!mountingZone.IsValid || mountingZone.MinX % 0.5m != 0m ||
                mountingZone.MaxX % 0.5m != 0m || mountingZone.MinDeck % 1m != 0m)
                return RoofPlacementResult.InvalidFootprint;
            if (!HasRoofSupport(bastion.HullMask, mountingZone))
                return RoofPlacementResult.NotOnRoof;

            if (bastion.ExteriorAttachments.Any(item => item.MountingZones.Any(mountingZone.OverlapsArea)))
                return RoofPlacementResult.MountingZoneOccupied;

            int deck = (int)mountingZone.MinDeck - 1;
            foreach (var opening in bastion.ExteriorOpenings)
            {
                var face = opening.Face;
                if (face.Direction == GridDirection.Up && face.Cell.Deck == deck &&
                    opening.StartOffset < mountingZone.MaxX - face.Cell.X &&
                    opening.EndOffset > mountingZone.MinX - face.Cell.X)
                    return RoofPlacementResult.OpeningConflict;
            }

            if (kind != RoofEquipmentKind.CrewedTurret)
                return RoofPlacementResult.Available;

            decimal axis = (mountingZone.MinX + mountingZone.MaxX) / 2m;
            if (axis % 1m == 0m)
                return RoofPlacementResult.AxisOnCellBoundary;
            var support = new BastionHullFace(new GridPosition((int)axis, deck), GridDirection.Up);
            return AssessCrewAccess(bastion, support);
        }

        private static bool HasRoofSupport(BastionHullMask mask, BastionAttachmentLocalBounds zone)
        {
            if (zone.MinX < 0m || zone.MaxX > mask.Width || zone.MinDeck < 1m || zone.MinDeck > mask.DeckCount)
                return false;
            return mask.HasOpenHorizontalSpan((int)zone.MinX, (int)decimal.Ceiling(zone.MaxX),
                (int)zone.MinDeck - 1, GridDirection.Up);
        }

        private static RoofPlacementResult AssessCrewAccess(Bastion bastion, BastionHullFace face)
        {
            if (!bastion.TryGetModuleAt(face.Cell, out var module) ||
                module.Definition.Type != ModuleType.WeaponPlatform ||
                module.Definition.Category != ModuleCategory.Combat ||
                !module.Definition.CrewRequirement.TryGetRequirement(WorkType.Gunnery, out var job) ||
                job.MaximumUsefulPersonnel == 0)
                return RoofPlacementResult.MissingGunneryStation;

            // Both the turret base and the crew hatch with its ladder need
            // separate, unreserved sockets on this exact face of the station.
            var sockets = module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>();
            foreach (var function in new[] { ExteriorSocketFunction.WeaponMount, ExteriorSocketFunction.InfantryHatch })
            {
                var matches = sockets.Where(socket => socket.Function == function &&
                    BastionExteriorSocketCompatibility.Assess(bastion, module.Id, socket.SocketKey, function, face)
                        == BastionExteriorSocketCompatibilityResult.Compatible).ToArray();
                if (matches.Length == 0)
                    return RoofPlacementResult.MissingTurretSockets;
                if (matches.All(socket => bastion.IsExteriorSocketReserved(module.Id, socket.SocketKey)))
                    return RoofPlacementResult.SocketOccupied;
            }

            if (bastion.TryGetAdditionalArmorPlate(face, out _) ||
                (bastion.TryGetEmergencySeal(face, out var seal) && !seal.IsDestroyed))
                return RoofPlacementResult.HatchBlocked;
            return RoofPlacementResult.Available;
        }
    }
}
