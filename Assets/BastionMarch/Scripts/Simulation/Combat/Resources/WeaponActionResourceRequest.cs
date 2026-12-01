using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Resource demand of one intended weapon action.
    /// Does not authorize or execute a shot.
    /// </summary>
    public sealed class WeaponActionResourceRequest
    {
        public Guid RequestId { get; }

        public Guid WeaponModuleId { get; }

        public string MountKey { get; }

        public int? RequestedRounds { get; }

        public WeaponCapacitorLink CapacitorLink { get; }

        public WeaponActionResourceRequest(
            Guid requestId,
            Guid weaponModuleId,
            string mountKey,
            int? requestedRounds = null,
            WeaponCapacitorLink capacitorLink = null)
        {
            if (requestId == Guid.Empty)
                throw new ArgumentException(
                    "Request id is required.", nameof(requestId));

            if (weaponModuleId == Guid.Empty)
                throw new ArgumentException(
                    "Weapon module id is required.",
                    nameof(weaponModuleId));

            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException(
                    "Mount key is required.", nameof(mountKey));

            if (requestedRounds.HasValue &&
                requestedRounds.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedRounds));
            }

            RequestId = requestId;
            WeaponModuleId = weaponModuleId;
            MountKey = mountKey;
            RequestedRounds = requestedRounds;
            CapacitorLink = capacitorLink;
        }
    }
}