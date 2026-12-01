using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Domain-only, explicitly ticked full-package deliveries.
    /// A job reserves availability but does not withdraw ammunition until its
    /// final successful Action Phase. Broken lines pause progress; repair may
    /// resume it. Completion uses the existing atomic resource batch.
    /// The caller is responsible for invoking Advance ONCE per authorized phase;
    /// this manager does not schedule crew, resolve battles or attach to TurnPhaseResolver.
    /// Single simulation thread only, like CombatResourceBatch.
    /// </summary>
    public sealed class AmmoFeedDeliveryManager
    {
        private readonly BastionGrid _grid;
        private readonly Dictionary<Guid, AmmoFeedDeliveryJob> _jobs =
            new Dictionary<Guid, AmmoFeedDeliveryJob>();
        private readonly Dictionary<string, AmmoFeedLineState> _registeredLines =
            new Dictionary<string, AmmoFeedLineState>(StringComparer.Ordinal);
        private readonly Dictionary<AmmoStorageState, OutputUsage> _output =
            new Dictionary<AmmoStorageState, OutputUsage>();

        private int _latestTurn;
        private int _latestPhase;

        private sealed class OutputUsage
        {
            public int Turn { get; set; }
            public long Volume { get; set; }
        }

        public AmmoFeedDeliveryManager(BastionGrid grid)
        {
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));
        }

        public int ActiveJobCount => _jobs.Values.Count(job => job.IsActive);

        public AmmoFeedDeliveryStartFailureReason TryStart(
            AmmoFeedLineState line,
            AmmoPackageDefinition package,
            out AmmoFeedDeliveryJob job)
        {
            if (line == null)
                throw new ArgumentNullException(nameof(line));
            if (package == null)
                throw new ArgumentNullException(nameof(package));

            job = null;
            AmmoFeedLineAssessment assessment =
                AmmoFeedLineAssessor.Assess(_grid, line, package);
            if (!assessment.IsAllowed)
                return AmmoFeedDeliveryStartFailureReason.InvalidLine;

            _grid.TryGetModule(line.Definition.SourceModuleId, out ModuleInstance sourceModule);
            _grid.TryGetModule(line.Definition.DestinationModuleId, out ModuleInstance targetModule);
            targetModule.TryGetWeaponMount(line.Definition.DestinationMountKey, out WeaponMountState mount);
            AmmoStorageState source = sourceModule.AmmoStorage;
            WeaponMagazineState destination = mount.Magazine;

            if (package.PackageVolumeUnits > source.Definition.OutputThroughputPerTurn)
                return AmmoFeedDeliveryStartFailureReason.PackageExceedsWarehouseThroughput;

            // A line key identifies one physical feed line in this grid. Two
            // separately constructed state objects do not create two lines.
            if (_jobs.Values.Any(active => active.IsActive &&
                string.Equals(active.Line.Definition.LineKey,
                    line.Definition.LineKey, StringComparison.Ordinal)))
                return AmmoFeedDeliveryStartFailureReason.LineBusy;

            if (_registeredLines.TryGetValue(line.Definition.LineKey, out var registered) &&
                !ReferenceEquals(registered, line))
                return AmmoFeedDeliveryStartFailureReason.LineDefinitionConflict;

            if (_jobs.Values.Any(active => active.IsActive &&
                ReferenceEquals(active.Destination, destination)))
                return AmmoFeedDeliveryStartFailureReason.MagazineBusy;

            int reserved = _jobs.Values.Count(active => active.IsActive &&
                ReferenceEquals(active.Source, source) &&
                string.Equals(active.Package.Id, package.Id, StringComparison.Ordinal));

            if (reserved >= source.GetFullPackageCount(package.Id))
                return AmmoFeedDeliveryStartFailureReason.PackageReserved;

            job = new AmmoFeedDeliveryJob(
                Guid.NewGuid(), line, package, source, destination,
                assessment.DeliveryPhases);
            _jobs.Add(job.JobId, job);
            _registeredLines[line.Definition.LineKey] = line;
            return AmmoFeedDeliveryStartFailureReason.None;
        }

        public bool TryCancel(Guid jobId)
        {
            if (!_jobs.TryGetValue(jobId, out AmmoFeedDeliveryJob job) || !job.IsActive)
                return false;

            job.MarkCancelled();
            return true;
        }

        public AmmoFeedDeliveryResult Advance(
            Guid jobId,
            int turnNumber,
            int actionPhase)
        {
            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));
            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(actionPhase));
            if (!_jobs.TryGetValue(jobId, out AmmoFeedDeliveryJob job))
                return new AmmoFeedDeliveryResult(AmmoFeedDeliveryStatus.UnknownJob);
            if (!job.IsActive)
                return new AmmoFeedDeliveryResult(AmmoFeedDeliveryStatus.NotActive);

            if (_latestTurn > turnNumber ||
                (_latestTurn == turnNumber && _latestPhase > actionPhase))
                return new AmmoFeedDeliveryResult(AmmoFeedDeliveryStatus.EarlierPhase);

            if (job.LastAttemptTurn == turnNumber && job.LastAttemptPhase == actionPhase)
                return new AmmoFeedDeliveryResult(AmmoFeedDeliveryStatus.PhaseAlreadyProcessed);

            // A rejected attempt also occupies its opportunity to progress
            // in this phase. Repeating it cannot bypass damage or throughput.
            _latestTurn = turnNumber;
            _latestPhase = actionPhase;
            job.MarkAttempt(turnNumber, actionPhase);

            AmmoFeedLineAssessment assessment =
                AmmoFeedLineAssessor.Assess(_grid, job.Line, job.Package);
            if (!assessment.IsAllowed)
                return new AmmoFeedDeliveryResult(
                    AmmoFeedDeliveryStatus.Blocked, assessment.FailureReason);

            // The final phase is the ONLY phase that changes physical inventory.
            if (job.CompletedPhases + 1 < job.RequiredPhases)
            {
                job.MarkProgress();
                return new AmmoFeedDeliveryResult(AmmoFeedDeliveryStatus.Progressed);
            }

            OutputUsage usage;
            if (!_output.TryGetValue(job.Source, out usage))
            {
                usage = new OutputUsage();
                _output.Add(job.Source, usage);
            }

            long alreadyOutput = usage.Turn == turnNumber ? usage.Volume : 0L;
            if (job.Package.PackageVolumeUnits >
                job.Source.Definition.OutputThroughputPerTurn - alreadyOutput)
                return new AmmoFeedDeliveryResult(
                    AmmoFeedDeliveryStatus.WarehouseThroughputExceeded);

            var request = new AmmoSupplyRequest(
                Guid.NewGuid(), job.Source, job.Destination, job.Package);
            CombatResourceBatch batch = CombatResourceBatch.Prepare(
                new[] { request }, Array.Empty<WeaponResourceSpendRequest>());
            if (!batch.IsApproved)
                return new AmmoFeedDeliveryResult(
                    AmmoFeedDeliveryStatus.ResourceCommitRejected,
                    batchFailure: batch.FailureReason);

            if (!batch.TryCommit(out CombatResourceBatchFailureReason reason))
                return new AmmoFeedDeliveryResult(
                    AmmoFeedDeliveryStatus.ResourceCommitRejected,
                    batchFailure: reason);

            usage.Turn = turnNumber;
            usage.Volume = alreadyOutput + job.Package.PackageVolumeUnits;
            job.MarkDelivered();
            return new AmmoFeedDeliveryResult(AmmoFeedDeliveryStatus.Delivered);
        }
    }
}
