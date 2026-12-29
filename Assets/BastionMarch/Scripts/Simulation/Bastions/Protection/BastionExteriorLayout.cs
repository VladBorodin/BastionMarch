using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions.Protection
{
    // One owner for installed exterior elements, their shared socket reservation
    // and opening protection. The aggregate supplies current structural checks.
    internal sealed class BastionExteriorLayout
    {
        private readonly Dictionary<Guid, BastionExteriorAttachment> _exteriorAttachments = new();

        internal int ExteriorAttachmentCount => _exteriorAttachments.Count;
        internal IReadOnlyList<BastionExteriorAttachment> ExteriorAttachments =>
            Array.AsReadOnly(_exteriorAttachments.Values.OrderBy(attachment => attachment.Id).ToArray());

        internal bool TryInstallExteriorAttachment(BastionExteriorAttachment attachment,
            Func<BastionHullFace, bool> isExteriorFace,
            Func<BastionExteriorSocketBinding, ExteriorSocketFunction, bool> isSocketCompatible)
        {
            if (_exteriorAttachments.ContainsKey(attachment.Id) ||
                attachment.MountingFaces.Any(face => !isExteriorFace(face)))
                return false;

            if (attachment.SocketBinding != null &&
                (!attachment.MountingFaces.Contains(attachment.SocketBinding.Face) ||
                 !CanReserveExteriorSocket(attachment.SocketBinding, attachment.RequiredSocketFunction, isSocketCompatible)))
                return false;

            if (attachment.Kind.IsRunningGear() &&
                (_exteriorOpenings.Values.Any(opening => attachment.MountingFaces.Contains(opening.Face)) ||
                 _exteriorAttachments.Values.Any(existing => existing.Kind.IsRunningGear() &&
                    (existing.SocketBinding.ModuleId == attachment.SocketBinding.ModuleId ||
                     existing.MountingFaces.Any(face => attachment.MountingFaces.Contains(face))))))
                return false;

            // Reservations are explicit and independent of contact or fire geometry.
            foreach (var existing in _exteriorAttachments.Values)
                foreach (var zone in attachment.MountingZones)
                    foreach (var occupied in existing.MountingZones)
                        if (zone.OverlapsArea(occupied))
                            return false;

            _exteriorAttachments.Add(attachment.Id, attachment);
            return true;
        }

        internal bool TryGetExteriorAttachment(Guid id, out BastionExteriorAttachment attachment) =>
            _exteriorAttachments.TryGetValue(id, out attachment);

        internal bool TryRemoveExteriorAttachment(Guid id, out BastionExteriorAttachment attachment)
        {
            if (!_exteriorAttachments.TryGetValue(id, out attachment))
                return false;
            return _exteriorAttachments.Remove(id);
        }

        private readonly Dictionary<Guid, BastionExteriorOpening> _exteriorOpenings = new();

        // A missing entry is unresolved legacy protection, not an open hole.
        private readonly Dictionary<Guid, BastionExteriorOpeningProtection> _exteriorOpeningProtection = new();

        internal bool HasOpeningProtection(Guid openingId) => _exteriorOpeningProtection.ContainsKey(openingId);

        internal bool TryConfigureExteriorOpeningProtection(Guid openingId,
            ArmorLayerDefinition coverDefinition, bool initiallyOpen)
        {
            if (_exteriorOpeningProtection.ContainsKey(openingId) ||
                !TryGetExteriorOpening(openingId, out var opening))
                return false;
            var cover = coverDefinition == null ? null : new ArmorLayerState(coverDefinition);
            _exteriorOpeningProtection.Add(openingId,
                new BastionExteriorOpeningProtection(opening, cover, initiallyOpen));
            return true;
        }

        internal bool TryGetExteriorOpeningProtection(Guid openingId, out BastionExteriorOpeningProtection protection) =>
            _exteriorOpeningProtection.TryGetValue(openingId, out protection);

        internal bool TrySetExteriorOpeningCoverOpen(Guid openingId, bool isOpen)
        {
            if (!TryGetExteriorOpeningProtection(openingId, out var protection) ||
                protection.Cover == null || protection.Cover.IsDestroyed)
                return false;
            _exteriorOpeningProtection[openingId] = protection.WithOpen(isOpen);
            return true;
        }

        // Damage to a cover across the opening, not damage to a retracted
        // cover elsewhere. Accept only already calculated integrity loss.
        internal bool TryApplyExteriorOpeningCoverDamage(Guid openingId, long amount,
            out BastionExteriorOpeningProtection protection)
        {
            protection = null;
            if (!TryGetExteriorOpeningProtection(openingId, out var current) ||
                current.Status != BastionExteriorOpeningProtectionStatus.Closed)
                return false;
            protection = current.WithDamage(amount);
            _exteriorOpeningProtection[openingId] = protection;
            return true;
        }

        internal bool HasOpeningOnFace(BastionHullFace face) =>
            _exteriorOpenings.Values.Any(opening => opening.Face == face);

        internal int ExteriorOpeningCount => _exteriorOpenings.Count;

        internal IReadOnlyList<BastionExteriorOpening> ExteriorOpenings =>
            Array.AsReadOnly(_exteriorOpenings.Values
                .OrderBy(opening => opening.Face.Cell.Deck)
                .ThenBy(opening => opening.Face.Cell.X)
                .ThenBy(opening => opening.Face.Direction)
                .ThenBy(opening => opening.StartOffset)
                .ThenBy(opening => opening.Id).ToArray());

        internal bool TryInstallExteriorOpening(BastionExteriorOpening opening,
            Func<BastionHullFace, bool> canInstallOnFace,
            Func<BastionExteriorSocketBinding, ExteriorSocketFunction, bool> isSocketCompatible)
        {
            if (_exteriorOpenings.ContainsKey(opening.Id) || !canInstallOnFace(opening.Face) ||
                _exteriorOpenings.Values.Any(existing => existing.Overlaps(opening)) ||
                _exteriorAttachments.Values.Any(existing => existing.Kind.IsRunningGear() &&
                    existing.MountingFaces.Contains(opening.Face)))
                return false;

            if (opening.SocketBinding != null &&
                (opening.SocketBinding.Face != opening.Face ||
                 !CanReserveExteriorSocket(opening.SocketBinding, opening.Type.ToSocketFunction(), isSocketCompatible)))
                return false;

            _exteriorOpenings.Add(opening.Id, opening);
            return true;
        }

        internal bool TryGetExteriorOpening(Guid id, out BastionExteriorOpening opening) =>
            _exteriorOpenings.TryGetValue(id, out opening);

        internal IReadOnlyList<BastionExteriorOpening> GetExteriorOpenings(BastionHullFace face) =>
            Array.AsReadOnly(_exteriorOpenings.Values.Where(opening => opening.Face == face)
                .OrderBy(opening => opening.StartOffset).ThenBy(opening => opening.Id).ToArray());

        internal bool TryRemoveExteriorOpening(Guid id, out BastionExteriorOpening opening)
        {
            if (!_exteriorOpenings.TryGetValue(id, out opening))
                return false;
            _exteriorOpeningProtection.Remove(id);
            return _exteriorOpenings.Remove(id);
        }

        // Reservations are derived from installed elements, never duplicated in a registry.
        internal bool IsExteriorSocketReserved(Guid moduleId, string socketKey) =>
            _exteriorAttachments.Values.Any(item => item.SocketBinding != null &&
                item.SocketBinding.Matches(moduleId, socketKey)) ||
            _exteriorOpenings.Values.Any(item => item.SocketBinding != null &&
                item.SocketBinding.Matches(moduleId, socketKey));

        private bool CanReserveExteriorSocket(BastionExteriorSocketBinding binding, ExteriorSocketFunction function,
            Func<BastionExteriorSocketBinding, ExteriorSocketFunction, bool> isSocketCompatible) =>
            !IsExteriorSocketReserved(binding.ModuleId, binding.SocketKey) && isSocketCompatible(binding, function);

        internal bool HasExteriorSocketBindings(Guid moduleId) =>
            _exteriorAttachments.Values.Any(item => item.SocketBinding?.ModuleId == moduleId) ||
            _exteriorOpenings.Values.Any(item => item.SocketBinding?.ModuleId == moduleId);

        internal bool HasRunningGear(Guid driveId, BastionExteriorAttachmentKind kind) =>
            _exteriorAttachments.Values.Any(item => item.Kind == kind && item.SocketBinding?.ModuleId == driveId);
    }
}
