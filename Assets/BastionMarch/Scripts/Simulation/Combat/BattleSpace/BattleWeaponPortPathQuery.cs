using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleWeaponPortPathStatus
    {
        ClearGeometry,
        OpeningNotFound,
        IncompatibleOpening,
        StartOutsideModule,
        DoesNotCrossOpening,
        OtherBoundaryContact,
        AttachmentObstruction
    }

    /// <summary>
    /// Conservative geometry-only test of a finite path from inside a module
    /// through its explicitly bound weapon port. Does not authorize a shot,
    /// certify an open cover, or resolve weapon identity, range or damage.
    /// </summary>
    public static class BattleWeaponPortPathQuery
    {
        public static BattleWeaponPortPathStatus Assess(BattleParticipant participant,
            Guid moduleId, Guid openingId, BattlePosition start, BattlePosition end)
        {
            var transform = new BattleBastionGeometryTransform(participant);
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id is required.", nameof(moduleId));
            if (openingId == Guid.Empty)
                throw new ArgumentException("Opening id is required.", nameof(openingId));

            var bastion = participant.Bastion;
            if (!bastion.TryGetExteriorOpening(openingId, out var opening))
                return BattleWeaponPortPathStatus.OpeningNotFound;
            var binding = opening.SocketBinding;
            if (opening.Type != BastionExteriorOpeningType.WeaponPort || binding == null ||
                binding.ModuleId != moduleId || binding.Face != opening.Face ||
                BastionExteriorSocketCompatibility.Assess(bastion, moduleId, binding.SocketKey,
                    ExteriorSocketFunction.WeaponPort, opening.Face) != BastionExteriorSocketCompatibilityResult.Compatible ||
                !bastion.TryGetModuleAt(opening.Face.Cell, out var module))
                return BattleWeaponPortPathStatus.IncompatibleOpening;

            // Module footprints are rectangular. Use world coordinates so the
            // same strict interior test works for either facing and cell scale.
            var a = transform.ToBattlePoint(module.Position.X, module.Position.Deck);
            var b = transform.ToBattlePoint((decimal)module.Position.X + module.Definition.Size.Width,
                (decimal)module.Position.Deck + module.Definition.Size.Height);
            var bounds = new BattleBounds(new BattlePosition(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
                new BattlePosition(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
            if (start.X <= bounds.Min.X || start.X >= bounds.Max.X ||
                start.Y <= bounds.Min.Y || start.Y >= bounds.Max.Y)
                return BattleWeaponPortPathStatus.StartOutsideModule;

            var interval = transform.ToBattleSegment(BastionLocalBoundarySegment.FromOpening(opening));
            // A mere touch, endpoint or motion along the port is insufficient.
            if (!BattleBoundaryIntersection.TryIntersect(start, end, interval, out var exit) ||
                exit.Kind != BattleBoundaryContactKind.Crossing)
                return BattleWeaponPortPathStatus.DoesNotCrossOpening;

            // The one intended face is exempt geometrically; all other
            // boundaries (including re-entry and corner touches) remain candidates.
            var contacts = BattleBastionBoundaryContactQuery.Assess(participant, start, end);
            if (!contacts.Any(item => item.ExteriorFace.HasValue && item.ExteriorFace.Value == opening.Face &&
                    item.Contact.Kind == BattleBoundaryContactKind.Crossing &&
                    item.ExteriorOpenings.Any(port => port.Opening.Id == openingId &&
                        port.Contact.Kind == BattleBoundaryContactKind.Crossing)))
                return BattleWeaponPortPathStatus.DoesNotCrossOpening;
            if (contacts.Any(item => !item.ExteriorFace.HasValue || item.ExteriorFace.Value != opening.Face))
                return BattleWeaponPortPathStatus.OtherBoundaryContact;

            if (BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, start, end).Count != 0)
                return BattleWeaponPortPathStatus.AttachmentObstruction;
            return BattleWeaponPortPathStatus.ClearGeometry;
        }
    }
}
