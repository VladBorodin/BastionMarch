using System;
using System.Linq;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    public enum BastionWeaponExteriorConnectionStatus
    {
        Connected,
        ModuleNotFound,
        WeaponMountNotFound,
        SocketNotConfigured,
        ExteriorElementMissing
    }

    /// <summary>Structural connection snapshot, not a firing permission.</summary>
    public sealed class BastionWeaponExteriorConnection
    {
        public BastionWeaponExteriorConnectionStatus Status { get; }
        public ExteriorSocketFeatureDefinition Socket { get; }
        public BastionExteriorAttachment Attachment { get; }
        public BastionExteriorOpening Opening { get; }

        internal BastionWeaponExteriorConnection(BastionWeaponExteriorConnectionStatus status,
            ExteriorSocketFeatureDefinition socket = null, BastionExteriorAttachment attachment = null,
            BastionExteriorOpening opening = null)
        {
            Status = status;
            Socket = socket;
            Attachment = attachment;
            Opening = opening;
        }
    }

    /// <summary>Resolve the one explicitly configured socket of an installed
    /// weapon mount. Never choose a different weapon's port or turret.</summary>
    public static class BastionWeaponExteriorConnectionQuery
    {
        public static BastionWeaponExteriorConnection Assess(Bastion bastion, Guid moduleId, string mountKey)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id is required.", nameof(moduleId));
            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException("Weapon mount key is required.", nameof(mountKey));
            if (!bastion.TryGetModule(moduleId, out var module))
                return new BastionWeaponExteriorConnection(BastionWeaponExteriorConnectionStatus.ModuleNotFound);
            if (!module.TryGetWeaponMount(mountKey, out _))
                return new BastionWeaponExteriorConnection(BastionWeaponExteriorConnectionStatus.WeaponMountNotFound);

            var socket = module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>()
                .SingleOrDefault(item => string.Equals(item.WeaponMountKey, mountKey, StringComparison.Ordinal));
            if (socket == null)
                return new BastionWeaponExteriorConnection(BastionWeaponExteriorConnectionStatus.SocketNotConfigured);

            if (socket.Function == ExteriorSocketFunction.WeaponMount)
            {
                var attachment = bastion.ExteriorAttachments.SingleOrDefault(item =>
                    item.SocketBinding != null && item.SocketBinding.Matches(moduleId, socket.SocketKey));
                if (attachment != null)
                    return new BastionWeaponExteriorConnection(BastionWeaponExteriorConnectionStatus.Connected, socket, attachment);
            }
            else if (socket.Function == ExteriorSocketFunction.WeaponPort)
            {
                var opening = bastion.ExteriorOpenings.SingleOrDefault(item => item.Type == BastionExteriorOpeningType.WeaponPort &&
                    item.SocketBinding != null && item.SocketBinding.Matches(moduleId, socket.SocketKey));
                if (opening != null)
                    return new BastionWeaponExteriorConnection(BastionWeaponExteriorConnectionStatus.Connected, socket, opening: opening);
            }

            return new BastionWeaponExteriorConnection(BastionWeaponExteriorConnectionStatus.ExteriorElementMissing, socket);
        }
    }
}
