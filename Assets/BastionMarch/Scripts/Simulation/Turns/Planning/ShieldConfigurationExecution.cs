using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Turns.Planning
{
    public enum ShieldConfigurationExecutionStatus
    {
        Applied,
        Unchanged,
        Rejected
    }

    /// <summary>Immutable outcome of one confirmed module command at phase entry.
    /// A rejected command is consumed, not silently rescheduled. Field snapshots
    /// may be null if the module no longer exists.</summary>
    public sealed class ShieldConfigurationExecution
    {
        public ShieldConfigurationOrder Order { get; }
        public ShieldConfigurationExecutionStatus Status { get; }
        public ShieldModuleState Before { get; }
        public ShieldModuleState After { get; }

        internal ShieldConfigurationExecution(ShieldConfigurationOrder order,
            ShieldConfigurationExecutionStatus status, ShieldModuleState before, ShieldModuleState after)
        {
            Order = order;
            Status = status;
            Before = before;
            After = after;
        }
    }
}
