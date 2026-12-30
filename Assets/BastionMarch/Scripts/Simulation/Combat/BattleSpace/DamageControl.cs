using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One dedicated detail on a fixed First March roster. The owner
    /// advances it once, after publishing real module damage for both sides.</summary>
    public sealed partial class DamageControl
    {
        public const int PatchPhases = 3;
        private static readonly BrigadeWorkProfileCatalog Profiles = InitialBrigadeWorkProfiles.CreateCatalog();
        private readonly FirstMarchBattery _battery;
        private readonly FirstMarchCrew _crew;
        private readonly FirstMarchAssignment _mechanics;
        private readonly ModuleInstance[] _posts;
        private readonly Dictionary<Guid, int> _durability;
        private readonly HashSet<Guid> _hitBefore = new();
        private readonly Dictionary<Guid, int> _progress = new();
        private readonly bool _managedByDuel;
        private readonly Dictionary<int, Guid> _orders = new();
        private int _turn;
        private int _lastResolved;
        private Bastion Hull => _battery.Hull;

        public int Phase { get; private set; }
        public Guid RepairTeamId => _mechanics.Brigade.Id;
        public Guid? PriorityId { get; private set; }
        public int Kits => _crew.RepairKits;
        public DamageControlReport Last { get; private set; }

        public DamageControl(FirstMarchBattery battery, FirstMarchCrew crew, int repairKits = 3)
            : this(battery, crew, repairKits, false) { }

        internal DamageControl(FirstMarchBattery battery, FirstMarchCrew crew, int repairKits, bool managedByDuel)
        {
            _battery = battery ?? throw new ArgumentNullException(nameof(battery));
            _crew = crew ?? throw new ArgumentNullException(nameof(crew));
            _mechanics = crew.BeginDamageControl(battery, repairKits);
            _managedByDuel = managedByDuel;
            _posts = Hull.Modules.OrderBy(m => m.Position.Deck).ThenBy(m => m.Position.X).ToArray();
            _durability = _posts.ToDictionary(m => m.Id, m => m.CurrentDurability);
            Last = new DamageControlReport(this, DamageControlState.Idle, _mechanics, null, null,
                0, 0, Array.Empty<DamageControlHit>());
        }

        public bool IsPatched(ModuleInstance module) => _crew.IsPatched(module);

        public bool CanOperate(ModuleInstance module, WorkType duty = WorkType.Gunnery)
        {
            if (!FirstMarchReadiness.Intact(module) || !Hull.TryGetModule(module.Id, out var actual) ||
                actual != module || !module.WorkingBrigadeIds.Any(id =>
                    Hull.TryGetBrigade(id, out var brigade) && brigade.WorkCapablePersonnel >= 2 &&
                    brigade.Morale > FirstMarchCrew.PanicThreshold))
                return false;
            return Hull.PreviewPowerDistribution().Allocations.Any(a => a.ModuleId == module.Id &&
                       a.EffectiveMode == ModulePowerMode.Active) &&
                   Hull.CalculateModuleWorkEfficiency(module.Id, Profiles).ByWorkType
                       .Any(work => work.WorkType == duty && work.IsMinimumMet);
        }

        public bool CanPrioritize(Guid moduleId) => Kits > 0 && _durability.ContainsKey(moduleId) &&
            Hull.TryGetModule(moduleId, out var module) && NeedsPatch(module);

        public bool TrySetPriority(Guid? moduleId)
        {
            if (_managedByDuel) return false;
            Hull.EnsureTurnSessionAvailable();
            return SetPriority(moduleId);
        }

        internal bool SetPriority(Guid? moduleId)
        {
            if (PriorityId == moduleId || moduleId.HasValue && !CanPrioritize(moduleId.Value)) return false;
            PriorityId = moduleId;
            return true;
        }

        public bool TryAdvance(int phase)
        {
            if (_managedByDuel || phase <= 0 || phase != Phase + 1) return false;
            Hull.EnsureTurnSessionAvailable();
            Advance();
            return true;
        }

        // A watch takes the mechanics' actual time slot, excluding routine
        // module work. Its exact destination remains reactive to live damage.
        private sealed class RepairWatch : TurnOrder, IBrigadeScopedOrder
        {
            public Guid BrigadeId { get; }
            internal RepairWatch(Guid team) : base(Guid.NewGuid(), 1) => BrigadeId = team;
        }

        internal void Schedule(BastionTurnSession session)
        {
            if (!_managedByDuel || session.Bastion != Hull || session.Cycle.Stage != TurnStage.Planning ||
                session.Cycle.TurnNumber <= _turn)
                throw new InvalidOperationException("The emergency detail requires a fresh duel draft.");
            _turn = session.Cycle.TurnNumber;
            _lastResolved = 0;
            _orders.Clear();
            if (!session.Cycle.ActiveBrigades.Any(b => b.BrigadeId == RepairTeamId)) return;
            for (int i = 1; i <= session.Cycle.ActionPhaseCount; i++)
            {
                var watch = new RepairWatch(RepairTeamId);
                if (!session.Draft.TryAddOrderWithReservation(watch,
                    new PhaseReservation(watch.OrderId, i, RepairTeamId)))
                    throw new InvalidOperationException("The emergency detail already has an order.");
                _orders.Add(i, watch.OrderId);
            }
        }

        internal void AdvanceAfterBattlePhase(BastionTurnSession session)
        {
            var result = session.LastPhaseResult;
            if (!_managedByDuel || session.Bastion != Hull || result == null || result.TurnNumber != _turn ||
                result.ActionPhase != session.Cycle.ResolvedActionPhaseCount ||
                result.ActionPhase <= _lastResolved)
                throw new InvalidOperationException("The emergency detail needs a newly committed phase.");
            bool onWatch = _orders.TryGetValue(result.ActionPhase, out var order) &&
                result.OrderEntries.Any(entry => entry.OrderId == order && entry.WasCommitted);
            _lastResolved = result.ActionPhase;
            Advance(onWatch);
        }

        private void Advance(bool onWatch = true)
        {
            Phase++;
            foreach (var member in _crew.Assignments) ReadPosition(member);
            var hits = new List<DamageControlHit>();
            foreach (var module in _posts)
            {
                int before = _durability[module.Id];
                if (module.CurrentDurability < before)
                {
                    _progress.Remove(module.Id);
                    bool lost = _crew.LosePatch(module);
                    foreach (var team in _crew.Assignments.Where(a => a.Current == module))
                    {
                        var brigade = team.Brigade;
                        if (brigade.IsDisbanded) continue;
                        int shock = _crew.IsFailed(module) ? FirstMarchCrew.PanicThreshold :
                            Math.Max(FirstMarchCrew.PanicThreshold + 1, brigade.Morale - 10);
                        if (shock < brigade.Morale) brigade.ChangeMorale(shock - brigade.Morale);
                    }
                    var local = Local(module) ?? (_mechanics.Current == module ? _mechanics : null);
                    hits.Add(new DamageControlHit(module, before, !_hitBefore.Add(module.Id), lost, local));
                }
                _durability[module.Id] = module.CurrentDurability;
            }

            // A disabled post cannot acquire a fresh routine-work tick merely
            // because the next phase has no explicit order for its watch.
            foreach (var member in _crew.Assignments)
            {
                if (member.Current == null || !member.Working || FirstMarchReadiness.Intact(member.Current)) continue;
                Hull.TryStopBrigadeWork(member.Brigade.Id);
                ReadPosition(member);
            }

            Last = Dispatch(hits, onWatch);
        }

        private FirstMarchAssignment Local(ModuleInstance module) =>
            module == null ? null : _crew.Assignments.FirstOrDefault(a => a.Current == module && a != _mechanics);

        private void ReadPosition(FirstMarchAssignment member)
        {
            Hull.TryGetBrigadeOperationalState(member.Brigade.Id, out var state);
            member.Current = state?.CurrentModuleId is Guid id && Hull.TryGetModule(id, out var room) ? room : null;
            member.Working = state?.IsWorking == true;
            member.Brigade.DamageControlPostId = member != _mechanics && !member.Brigade.IsDisbanded &&
                member.Current?.TechnicalState == ModuleTechnicalState.Critical ? member.Current.Id : (Guid?)null;
        }
    }
}
