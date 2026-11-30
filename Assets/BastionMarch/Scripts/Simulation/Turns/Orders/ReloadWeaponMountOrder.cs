using System;

namespace BastionMarch.Simulation.Turns.Orders
{
    /// <summary>
    /// Приказ расчёту выполнить один шаг
    /// перезарядки конкретной установки.
    /// </summary>
    public sealed class ReloadWeaponMountOrder : BrigadeTurnOrder
    {
        public const int ReloadRequiredPhases = 1;

        public Guid ModuleId { get; }

        public string MountKey { get; }

        public ReloadWeaponMountOrder(
            Guid orderId,
            Guid brigadeId,
            Guid moduleId,
            string mountKey)
            : base(orderId, ReloadRequiredPhases, brigadeId)
        {
            if (moduleId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Module id cannot be empty.",
                    nameof(moduleId));
            }

            if (string.IsNullOrWhiteSpace(mountKey))
            {
                throw new ArgumentException(
                    "Mount key is required.",
                    nameof(mountKey));
            }

            ModuleId = moduleId;
            MountKey = mountKey;
        }
    }
}
