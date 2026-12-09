using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleExteriorWeaponPathStatus
    {
        ClearGeometry,
        AttachmentNotFound,
        IncompatibleAttachment,
        DegeneratePath,
        StartInHull,
        HullContact,
        AttachmentObstruction
    }

    /// <summary>
    /// Conservative finite straight-path check for a bound exterior weapon.
    /// The caller supplies the launch point; this does not certify muzzle
    /// placement, weapon identity, readiness or permission to fire.
    /// </summary>
    public static class BattleExteriorWeaponPathQuery
    {
        public static BattleExteriorWeaponPathStatus Assess(BattleParticipant participant,
            Guid moduleId, Guid attachmentId, BattlePosition start, BattlePosition end)
        {
            var transform = new BattleBastionGeometryTransform(participant);
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id is required.", nameof(moduleId));
            if (attachmentId == Guid.Empty)
                throw new ArgumentException("Attachment id is required.", nameof(attachmentId));

            var bastion = participant.Bastion;
            if (!bastion.TryGetExteriorAttachment(attachmentId, out var attachment))
                return BattleExteriorWeaponPathStatus.AttachmentNotFound;
            var binding = attachment.SocketBinding;
            if (binding == null || binding.ModuleId != moduleId ||
                !attachment.MountingFaces.Contains(binding.Face) ||
                BastionExteriorSocketCompatibility.Assess(bastion, moduleId, binding.SocketKey,
                    ExteriorSocketFunction.WeaponMount, binding.Face) != BastionExteriorSocketCompatibilityResult.Compatible)
                return BattleExteriorWeaponPathStatus.IncompatibleAttachment;
            if (start == end)
                return BattleExteriorWeaponPathStatus.DegeneratePath;

            // Use the actual mask rather than the rectangular envelope. The
            // boundary is included, so a launch on the hull is not exterior.
            foreach (var cell in bastion.HullMask.EnumerateCells())
            {
                var cellBounds = transform.ToBattleBounds(new BastionAttachmentLocalBounds(
                    cell.X, cell.Deck, (decimal)cell.X + 1m, (decimal)cell.Deck + 1m));
                if (cellBounds.Contains(start))
                    return BattleExteriorWeaponPathStatus.StartInHull;
            }

            if (BattleBastionBoundaryContactQuery.Assess(participant, start, end).Count != 0)
                return BattleExteriorWeaponPathStatus.HullContact;

            foreach (var contact in BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, start, end))
            {
                // The selected attachment is NOT generally exempt. Only a
                // point contact at launch is allowed, e.g. at its muzzle face.
                if (contact.AttachmentId == attachmentId && contact.EntryFraction == 0d && contact.ExitFraction == 0d)
                    continue;
                return BattleExteriorWeaponPathStatus.AttachmentObstruction;
            }
            return BattleExteriorWeaponPathStatus.ClearGeometry;
        }
    }
}
