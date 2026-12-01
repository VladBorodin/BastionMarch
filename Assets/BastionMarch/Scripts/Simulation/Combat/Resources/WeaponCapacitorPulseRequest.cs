using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// One intended energy pulse from a weapon. For a LocalAccumulator weapon,
    /// Link is null. For a SharedAccumulator weapon, Link identifies a
    /// connected accumulator in a different module of the same Bastion.
    /// Does not authorize a shot by itself.
    /// </summary>
    public sealed class WeaponCapacitorPulseRequest
    {
        public Guid RequestId { get; }
        public Guid WeaponModuleId { get; }
        public string MountKey { get; }
        public WeaponCapacitorLink Link { get; }

        public WeaponCapacitorPulseRequest(
            Guid requestId,
            Guid weaponModuleId,
            string mountKey,
            WeaponCapacitorLink link = null)
        {
            if (requestId == Guid.Empty)
                throw new ArgumentException("Request id is required.", nameof(requestId));
            if (weaponModuleId == Guid.Empty)
                throw new ArgumentException("Weapon module is required.", nameof(weaponModuleId));
            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException("Mount key is required.", nameof(mountKey));
            RequestId = requestId;
            WeaponModuleId = weaponModuleId;
            MountKey = mountKey;
            Link = link;
        }
    }
}
