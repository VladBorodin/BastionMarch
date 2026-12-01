using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// All-or-nothing resource allocation for one explicitly approved batch.
    /// Allocation uses aggregate stock/charge, not foreach order. A shortage
    /// rejects the entire batch; priorities and supply routes come later.
    ///
    /// Prepare does not mutate the world. TryCommit rechecks its snapshots
    /// BEFORE making any changes. The commit portion is synchronous and must
    /// run on the same simulation thread as all other resource mutations.
    /// </summary>
    public sealed class CombatResourceBatch
    {
        private readonly AmmoSupplyRequest[] _supplies;
        private readonly WeaponResourceSpendRequest[] _spends;
        private readonly SupplySnapshot[] _supplySnapshots;
        private readonly MagazineSnapshot[] _magazineSnapshots;
        private readonly EnergySnapshot[] _energySnapshots;
        private bool _committed;

        public CombatResourceBatchFailureReason FailureReason { get; }
        public bool IsApproved => FailureReason == CombatResourceBatchFailureReason.None;
        public bool IsCommitted => _committed;

        private CombatResourceBatch(
            AmmoSupplyRequest[] supplies,
            WeaponResourceSpendRequest[] spends,
            CombatResourceBatchFailureReason failureReason,
            SupplySnapshot[] supplySnapshots,
            MagazineSnapshot[] magazineSnapshots,
            EnergySnapshot[] energySnapshots)
        {
            _supplies = supplies;
            _spends = spends;
            FailureReason = failureReason;
            _supplySnapshots = supplySnapshots;
            _magazineSnapshots = magazineSnapshots;
            _energySnapshots = energySnapshots;
        }

        public static CombatResourceBatch Prepare(
            IEnumerable<AmmoSupplyRequest> supplies,
            IEnumerable<WeaponResourceSpendRequest> spends)
        {
            if (supplies == null)
                throw new ArgumentNullException(nameof(supplies));
            if (spends == null)
                throw new ArgumentNullException(nameof(spends));

            AmmoSupplyRequest[] transfers = supplies.ToArray();
            WeaponResourceSpendRequest[] consumptions = spends.ToArray();

            if (transfers.Any(request => request == null))
                throw new ArgumentException("Supply request is null.", nameof(supplies));
            if (consumptions.Any(request => request == null))
                throw new ArgumentException("Spend request is null.", nameof(spends));

            Array.Sort(transfers, (a, b) => a.RequestId.CompareTo(b.RequestId));
            Array.Sort(consumptions, (a, b) => a.RequestId.CompareTo(b.RequestId));

            CombatResourceBatch Rejected(CombatResourceBatchFailureReason reason) =>
                new CombatResourceBatch(
                    transfers, consumptions, reason,
                    Array.Empty<SupplySnapshot>(),
                    Array.Empty<MagazineSnapshot>(),
                    Array.Empty<EnergySnapshot>());

            if (transfers.Length == 0 && consumptions.Length == 0)
                return Rejected(CombatResourceBatchFailureReason.EmptyBatch);

            var requestIds = new HashSet<Guid>();
            foreach (AmmoSupplyRequest item in transfers)
            {
                if (!requestIds.Add(item.RequestId))
                    return Rejected(CombatResourceBatchFailureReason.DuplicateRequestId);
            }
            foreach (WeaponResourceSpendRequest item in consumptions)
            {
                if (!requestIds.Add(item.RequestId))
                    return Rejected(CombatResourceBatchFailureReason.DuplicateRequestId);
            }

            // One magazine may be the target of only one action in this batch.
            // In particular, install and consume cannot happen as a hidden
            // two-step action in the same resolution phase.
            var affectedMagazines = new HashSet<WeaponMagazineState>();
            foreach (AmmoSupplyRequest item in transfers)
            {
                if (!affectedMagazines.Add(item.Destination))
                    return Rejected(CombatResourceBatchFailureReason.MagazineContested);
            }
            foreach (WeaponResourceSpendRequest item in consumptions)
            {
                if (item.Magazine != null &&
                    !affectedMagazines.Add(item.Magazine))
                {
                    return Rejected(CombatResourceBatchFailureReason.MagazineContested);
                }
            }

            foreach (AmmoSupplyRequest item in transfers)
            {
                if (!item.Destination.CanInstallFullPackage(item.Package))
                    return Rejected(CombatResourceBatchFailureReason.PackageNotCompatible);
            }

            var stockSnapshots = new List<SupplySnapshot>();
            foreach (var group in transfers.GroupBy(
                item => (item.Source, item.Package.Id)))
            {
                AmmoSupplyRequest first = group.First();
                int currentCount = first.Source.GetFullPackageCount(first.Package.Id);

                if (currentCount == 0)
                    return Rejected(CombatResourceBatchFailureReason.InsufficientPackages);

                if (!first.Source.TryGetStoredFullPackage(
                        first.Package.Id, out AmmoPackageDefinition stored) ||
                    !ReferenceEquals(stored, first.Package) ||
                    group.Any(item => !ReferenceEquals(item.Package, stored)))
                {
                    return Rejected(CombatResourceBatchFailureReason.PackageDefinitionMismatch);
                }

                if (group.Count() > currentCount)
                    return Rejected(CombatResourceBatchFailureReason.InsufficientPackages);

                stockSnapshots.Add(new SupplySnapshot(
                    first.Source, first.Package.Id, currentCount, stored));
            }

            foreach (WeaponResourceSpendRequest item in consumptions)
            {
                if (item.Magazine != null &&
                    !item.Magazine.CanSupplyRounds(item.Rounds))
                {
                    return Rejected(CombatResourceBatchFailureReason.InsufficientRounds);
                }

                if (item.Accumulator != null &&
                    item.EnergyUnits > item.Accumulator.Definition.MaxDischargeUnitsPerAction)
                {
                    return Rejected(CombatResourceBatchFailureReason.DischargeLimitExceeded);
                }
            }

            foreach (var group in consumptions
                .Where(item => item.Accumulator != null)
                .GroupBy(item => item.Accumulator))
            {
                long remaining = group.Key.StoredEnergyUnits;
                foreach (WeaponResourceSpendRequest item in group)
                {
                    if (item.EnergyUnits > remaining)
                        return Rejected(CombatResourceBatchFailureReason.InsufficientEnergy);
                    remaining -= item.EnergyUnits;
                }
            }

            var magazineSnapshots = affectedMagazines
                .Select(magazine => new MagazineSnapshot(magazine))
                .ToArray();
            var energySnapshots = consumptions
                .Where(item => item.Accumulator != null)
                .Select(item => item.Accumulator)
                .Distinct()
                .Select(accumulator => new EnergySnapshot(accumulator))
                .ToArray();

            return new CombatResourceBatch(
                transfers, consumptions, CombatResourceBatchFailureReason.None,
                stockSnapshots.ToArray(), magazineSnapshots, energySnapshots);
        }

        internal CombatResourceBatchFailureReason GetCommitFailureReason()
        {
            if (!IsApproved)
                return FailureReason;

            if (_committed)
                return CombatResourceBatchFailureReason.AlreadyCommitted;

            if (_supplySnapshots.Any(snapshot => !snapshot.Matches()) ||
                _magazineSnapshots.Any(snapshot => !snapshot.Matches()) ||
                _energySnapshots.Any(snapshot => !snapshot.Matches()))
            {
                return CombatResourceBatchFailureReason.StateChanged;
            }

            return CombatResourceBatchFailureReason.None;
        }

        /// <summary>
        /// Return false without ANY resource change if the batch was rejected,
        /// was already committed, or any captured input state has changed.
        /// </summary>
        public bool TryCommit(out CombatResourceBatchFailureReason failureReason)
        {
            failureReason = GetCommitFailureReason();

            if (failureReason != CombatResourceBatchFailureReason.None)
                return false;

            // After collective validation these operations cannot normally fail.
            // There are no callbacks/yields between the checks and the writes.
            // Unexpected failure indicates an invalidated simulation invariant,
            // not a recoverable partial-resource transaction.
            foreach (AmmoSupplyRequest item in _supplies)
            {
                if (!item.Source.TryWithdrawFullPackages(item.Package.Id, 1) ||
                    !item.Destination.TryInstallFullPackage(item.Package))
                {
                    throw new InvalidOperationException(
                        "A prepared ammunition transfer failed during commit.");
                }
            }

            foreach (WeaponResourceSpendRequest item in _spends)
            {
                if (item.Magazine != null &&
                    !item.Magazine.TryConsumeRounds(item.Rounds))
                {
                    throw new InvalidOperationException(
                        "Prepared ammunition consumption failed during commit.");
                }
                if (item.Accumulator != null &&
                    !item.Accumulator.TryDischarge(item.EnergyUnits))
                {
                    throw new InvalidOperationException(
                        "Prepared energy consumption failed during commit.");
                }
            }

            _committed = true;
            failureReason = CombatResourceBatchFailureReason.None;
            return true;
        }

        private sealed class SupplySnapshot
        {
            private readonly AmmoStorageState _store;
            private readonly string _packageId;
            private readonly int _count;
            private readonly AmmoPackageDefinition _definition;

            public SupplySnapshot(AmmoStorageState store, string packageId,
                int count, AmmoPackageDefinition definition)
            {
                _store = store;
                _packageId = packageId;
                _count = count;
                _definition = definition;
            }

            public bool Matches() =>
                _store.GetFullPackageCount(_packageId) == _count &&
                _store.TryGetStoredFullPackage(_packageId, out var current) &&
                ReferenceEquals(current, _definition);
        }

        private sealed class MagazineSnapshot
        {
            private readonly WeaponMagazineState _magazine;
            private readonly AmmoPackageDefinition _installed;
            private readonly int _rounds;

            public MagazineSnapshot(WeaponMagazineState magazine)
            {
                _magazine = magazine;
                _installed = magazine.InstalledPackage;
                _rounds = magazine.RemainingRounds;
            }

            public bool Matches() =>
                ReferenceEquals(_magazine.InstalledPackage, _installed) &&
                _magazine.RemainingRounds == _rounds;
        }

        private sealed class EnergySnapshot
        {
            private readonly EnergyAccumulatorState _accumulator;
            private readonly long _stored;

            public EnergySnapshot(EnergyAccumulatorState accumulator)
            {
                _accumulator = accumulator;
                _stored = accumulator.StoredEnergyUnits;
            }

            public bool Matches() => _accumulator.StoredEnergyUnits == _stored;
        }
    }
}
