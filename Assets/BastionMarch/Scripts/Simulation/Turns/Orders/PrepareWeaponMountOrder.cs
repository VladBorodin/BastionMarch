using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Turns.Orders
{
    /// <summary>
    /// Приказ на одну Action Phase подготовки
    /// или наведения конкретной установки.
    ///
    /// Сам приказ не изменяет состояние оружия.
    /// </summary>
    public sealed class PrepareWeaponMountOrder : BrigadeTurnOrder
    {
        public const int PreparationRequiredPhases = 1;

        public Guid ModuleId { get; }

        public string MountKey { get; }
        public BattleAimTarget Target { get; }

        public PrepareWeaponMountOrder(
            Guid orderId,
            Guid brigadeId,
            Guid moduleId,
            string mountKey, BattleAimTarget target = null)
            : base(orderId, PreparationRequiredPhases, brigadeId)
        {
            if (moduleId == Guid.Empty)
                throw new ArgumentException(
                    "Module id cannot be empty.",
                    nameof(moduleId));

            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException(
                    "Mount key is required.",
                    nameof(mountKey));

            ModuleId = moduleId;
            MountKey = mountKey;
            Target = target;
        }
    }
}
