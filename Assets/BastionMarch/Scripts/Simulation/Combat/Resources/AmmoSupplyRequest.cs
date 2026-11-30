using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// One explicitly authorized, whole-package transfer in a prepared batch.
    /// Route permission and throughput belong to a future supply network.
    /// </summary>
    public sealed class AmmoSupplyRequest
    {
        public Guid RequestId { get; }
        public AmmoStorageState Source { get; }
        public WeaponMagazineState Destination { get; }
        public AmmoPackageDefinition Package { get; }

        public AmmoSupplyRequest(
            Guid requestId,
            AmmoStorageState source,
            WeaponMagazineState destination,
            AmmoPackageDefinition package)
        {
            if (requestId == Guid.Empty)
                throw new ArgumentException("Request id is required.", nameof(requestId));
            RequestId = requestId;
            Source = source ?? throw new ArgumentNullException(nameof(source));
            Destination = destination ?? throw new ArgumentNullException(nameof(destination));
            Package = package ?? throw new ArgumentNullException(nameof(package));
        }
    }
}
