using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// One intended weapon action supplied directly
    /// by the Bastion power grid.
    /// Energy demand comes from the weapon definition.
    /// Does not authorize or execute a shot.
    /// </summary>
    public sealed class WeaponDirectGridPulseRequest
    {
        public Guid RequestId { get; }

        public Guid WeaponModuleId { get; }

        public string MountKey { get; }

        public WeaponDirectGridPulseRequest(
            Guid requestId,
            Guid weaponModuleId,
            string mountKey)
        {
            if (requestId == Guid.Empty)
                throw new ArgumentException(
                    "Request id is required.",
                    nameof(requestId));

            if (weaponModuleId == Guid.Empty)
                throw new ArgumentException(
                    "Weapon module is required.",
                    nameof(weaponModuleId));

            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException(
                    "Mount key is required.",
                    nameof(mountKey));

            RequestId = requestId;
            WeaponModuleId = weaponModuleId;
            MountKey = mountKey;
        }
    }
}