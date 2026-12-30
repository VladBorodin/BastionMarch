using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum DamageControlState
    {
        Idle, Moving, Stabilizing, Repairing, Patched, Blocked, OutOfKits, Returning, Destroyed
    }

    /// <summary>Net loss at one real post in this phase, before any emergency work.</summary>
    public sealed class DamageControlHit
    {
        public Guid ModuleId { get; }
        public GridPosition Position { get; }
        public int Before { get; }
        public int After { get; }
        public bool Critical { get; }
        public bool Destroyed { get; }
        public bool DamagedAgain { get; }
        public bool LostPatch { get; }
        public int TeamNumber { get; }
        public int Morale { get; }

        internal DamageControlHit(ModuleInstance module, int before, bool repeated, bool lostPatch,
            FirstMarchAssignment local)
        {
            ModuleId = module.Id;
            Position = module.Position;
            Before = before;
            After = module.CurrentDurability;
            Critical = module.TechnicalState == ModuleTechnicalState.Critical;
            Destroyed = module.TechnicalState == ModuleTechnicalState.Destroyed;
            DamagedAgain = repeated;
            LostPatch = lostPatch;
            TeamNumber = local?.Brigade.Number ?? 0;
            Morale = local?.Brigade.Morale ?? -1;
        }
    }

    /// <summary>Frozen after movement or work. IDs identify the casualty, the
    /// access point and the actual location of the mechanics separately.</summary>
    public sealed class DamageControlReport
    {
        public int Phase { get; }
        public DamageControlState State { get; }
        public int Kits { get; }
        public Guid RepairTeamId { get; }
        public int RepairTeamNumber { get; }
        public Guid? TargetId { get; }
        public Guid? StationId { get; }
        public Guid? LocationId { get; }
        public Guid? PriorityId { get; }
        public int LocalTeamNumber { get; }
        public int LocalMorale { get; }
        public int Work { get; }
        public int RequiredWork { get; }
        public int RemainingSteps { get; }
        public int Restored { get; }
        public IReadOnlyList<DamageControlHit> Hits { get; }

        internal DamageControlReport(DamageControl owner, DamageControlState state, FirstMarchAssignment mechanics,
            ModuleInstance target, FirstMarchAssignment local, int work, int restored, IEnumerable<DamageControlHit> hits)
        {
            Phase = owner.Phase;
            State = state;
            Kits = owner.Kits;
            RepairTeamId = owner.RepairTeamId;
            RepairTeamNumber = mechanics.Brigade.Number;
            TargetId = target?.Id;
            StationId = mechanics.Target?.Id;
            LocationId = mechanics.Current?.Id;
            PriorityId = owner.PriorityId;
            Hits = Array.AsReadOnly(hits.ToArray());
            var incident = target == null ? Hits.FirstOrDefault(h => h.TeamNumber > 0) : null;
            LocalTeamNumber = local?.Brigade.Number ?? incident?.TeamNumber ?? 0;
            LocalMorale = local?.Brigade.Morale ?? incident?.Morale ?? -1;
            Work = work;
            RequiredWork = DamageControl.PatchPhases;
            RemainingSteps = mechanics.RemainingSteps;
            Restored = restored;
        }
    }
}
