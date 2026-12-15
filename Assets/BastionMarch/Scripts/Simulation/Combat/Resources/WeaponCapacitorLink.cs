using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// An explicitly configured electrical connection from a shared capacitor
    /// module to one weapon mount. Not a cargo route or a power-grid graph.
    /// Future damage simulation may update IsConnected.
    /// </summary>
    public sealed class WeaponCapacitorLink
    {
        public Guid SourceModuleId { get; }
        public string AccumulatorKey { get; }
        public Guid WeaponModuleId { get; }
        public string MountKey { get; }
        public bool IsConnected { get; private set; }
        private bool _isHistorical;

        public WeaponCapacitorLink(
            Guid sourceModuleId,
            string accumulatorKey,
            Guid weaponModuleId,
            string mountKey,
            bool isConnected = true)
        {
            if (sourceModuleId == Guid.Empty)
                throw new ArgumentException("Source module is required.", nameof(sourceModuleId));
            if (weaponModuleId == Guid.Empty)
                throw new ArgumentException("Weapon module is required.", nameof(weaponModuleId));
            if (sourceModuleId == weaponModuleId)
                throw new ArgumentException("Use LocalAccumulator for an integrated breech capacitor.", nameof(sourceModuleId));
            if (string.IsNullOrWhiteSpace(accumulatorKey))
                throw new ArgumentException("Accumulator key is required.", nameof(accumulatorKey));
            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException("Mount key is required.", nameof(mountKey));

            SourceModuleId = sourceModuleId;
            AccumulatorKey = accumulatorKey;
            WeaponModuleId = weaponModuleId;
            MountKey = mountKey;
            IsConnected = isConnected;
        }

        // A committed launch retains the connection as it was at execution.
        // Never freeze the live link used by the confirmed firing intention.
        internal WeaponCapacitorLink CaptureHistory() => new WeaponCapacitorLink(
            SourceModuleId, AccumulatorKey, WeaponModuleId, MountKey, IsConnected)
            { _isHistorical = true };

        /// <summary>Changes a live connection. Historical copies reject changes.</summary>
        public bool TrySetConnected(bool connected)
        {
            if (_isHistorical || IsConnected == connected)
                return false;
            IsConnected = connected;
            return true;
        }
    }
}
