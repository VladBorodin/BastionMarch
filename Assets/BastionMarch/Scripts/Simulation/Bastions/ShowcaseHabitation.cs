using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Bastions
{
    // One entry per successful transition, in the coordinates of the room's origin.
    public readonly struct HabitationEvent
    {
        public GridPosition Position { get; }
        public HabitationKind Kind { get; }
        public bool Damaged { get; }

        internal HabitationEvent(HabitationRoom room)
        {
            Position = room.Position;
            Kind = room.Kind;
            Damaged = room.Damaged;
        }
    }

    [Serializable]
    public sealed class ShowcaseLivingRecord
    {
        public bool UpperQuarters;
        public bool SecondWatch;
        public bool Alarm;
        public HabitationSnapshot Plan;
    }

    public sealed partial class ShowcaseScenario
    {
        private readonly Guid _beamCrewId;
        private readonly List<HabitationEvent> _journal = new();
        public IReadOnlyList<HabitationEvent> Journal => _journal.AsReadOnly();
        public HabitationPlan Habitation { get; private set; }
        public bool Alarm { get; private set; }
        public int WatchIndex { get; private set; }

        public HabitationReport LivingConditions
        {
            get
            {
                int count = Hull.CalculateCrewRosterSummary().TotalPersonnel;
                int air = Vent.EffectivePowerMode == ModulePowerMode.Active
                    ? Hull.CalculateCrewCapacity().VentilationPersonnelCapacity : 0;
                return Habitation.Assess(count - count / 2, count / 2, air);
            }
        }

        public int Resting
        {
            get
            {
                if (Alarm) return 0;
                int count = Hull.CalculateCrewRosterSummary().TotalPersonnel;
                return WatchIndex == 0 ? count / 2 : count - count / 2;
            }
        }

        public void SetAlarm(bool alert)
        {
            Hull.EnsureTurnSessionAvailable();
            Alarm = alert;
        }

        public void ChangeWatch()
        {
            Hull.EnsureTurnSessionAvailable();
            if (!Alarm) WatchIndex = 1 - WatchIndex;
        }

        // Synthetic hit on the empty room only. No penetration, casualty or battle clock.
        public bool TryLivingHit(GridPosition cell)
        {
            Hull.EnsureTurnSessionAvailable();
            if (!Habitation.TryDamage(cell)) return false;
            Alarm = true;
            Record(Habitation.RoomAt(cell));
            return true;
        }

        public bool TryLivingRepair(GridPosition cell, int work)
        {
            Hull.EnsureTurnSessionAvailable();
            if (!Habitation.TryRepair(cell, work)) return false;
            Record(Habitation.RoomAt(cell));
            return true;
        }

        private void Record(HabitationRoom room)
        {
            if (_journal.Count == 5) _journal.RemoveAt(0);
            _journal.Add(new HabitationEvent(room));
        }

        // Only this training module changes. Both gunners can muster in the middle
        // quarters. Keep the actual brigades, routes, power settings and magazines.
        public bool CanRefitQuarters => !Alarm && !Habitation.Rooms.Any(r =>
            r.Damaged && r.Position.Deck == _battery.UpperQuarters.Position.Deck &&
            r.Position.X >= _battery.UpperQuarters.Position.X &&
            r.Position.X < _battery.UpperQuarters.Position.X + _battery.UpperQuarters.Definition.Size.Width);

        public bool TryRefitQuarters()
        {
            Hull.EnsureTurnSessionAvailable();
            if (!CanRefitQuarters) return false;
            var old = UpperQuarters ?? Quarters;
            if (!old.OccupyingBrigadeIds.Contains(_beamCrewId) ||
                (UpperQuarters != null && UpperQuarters.OccupyingBrigadeIds.Count != 1))
                return false;

            var target = Quarters;
            if (UpperQuarters == null)
            {
                var template = _battery.UpperQuarters;
                var placed = Hull.TryInstallModule(template.Definition, template.Position);
                if (!placed.IsSuccess) return false;
                target = placed.Module;
                target.SetPowerMode(ModulePowerMode.Active);
            }

            bool moved = Hull.TryUndeployBrigade(_beamCrewId).IsSuccess &&
                         Hull.TryDeployBrigadeToModule(_beamCrewId, target.Id).IsSuccess;
            if (!moved || (UpperQuarters != null && !Hull.TryRemoveModule(UpperQuarters.Id, out _)))
            {
                if (moved) Hull.TryUndeployBrigade(_beamCrewId);
                if (!old.OccupyingBrigadeIds.Contains(_beamCrewId) &&
                    !Hull.TryDeployBrigadeToModule(_beamCrewId, old.Id).IsSuccess)
                    throw new InvalidOperationException("Could not restore the second gun crew.");
                if (UpperQuarters == null) Hull.TryRemoveModule(target.Id, out _);
                return false;
            }
            UpperQuarters = target == Quarters ? null : target;
            Hull.ResolvePowerDistribution();
            Habitation = HabitationPlan.Create(Hull, insulated: true, previous: Habitation.Capture());
            Refresh();
            return true;
        }

        public ShowcaseLivingRecord CaptureLiving() => new ShowcaseLivingRecord
        {
            UpperQuarters = UpperQuarters != null,
            SecondWatch = WatchIndex == 1,
            Alarm = Alarm,
            Plan = Habitation.Capture()
        };

        // Open a separate copy before replacing the running drill. Reject incomplete
        // or incompatible files instead of silently turning them into a fresh plan.
        public static bool TryOpenLiving(ShowcaseLivingRecord record, out ShowcaseScenario result)
        {
            result = null;
            if (record?.Plan?.Rooms == null || record.Plan.Version != HabitationSnapshot.CurrentVersion)
                return false;
            var candidate = Create();
            if (!record.UpperQuarters && !candidate.TryRefitQuarters()) return false;
            var expected = candidate.Habitation.Capture().Rooms;
            if (expected.Length != record.Plan.Rooms.Length) return false;
            for (int i = 0; i < expected.Length; i++)
            {
                var room = record.Plan.Rooms[i];
                expected[i].Damaged = room.Damaged;
                if (!expected[i].Equals(room)) return false;
                if (room.Damaged) candidate.Habitation.TryDamage(new GridPosition(room.X, room.Deck));
            }
            candidate.WatchIndex = record.SecondWatch ? 1 : 0;
            candidate.Alarm = record.Alarm;
            result = candidate;
            return true;
        }
    }
}
