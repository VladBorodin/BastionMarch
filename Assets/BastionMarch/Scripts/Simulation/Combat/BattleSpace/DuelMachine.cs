using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Simulation.Combat
{
    public enum DuelAim { Hold, Gun, Upper }
    public enum DuelTask { Idle, Prepare, Aim, Fire, Reload, Supply, Unavailable, Skipped }

    /// <summary>One of two fully disclosed test vehicles. The range is the only
    /// owner of command entry. All weapon work goes through the local session.</summary>
    public sealed class DuelMachine
    {
        private static readonly BrigadeWorkProfileCatalog Profiles = InitialBrigadeWorkProfiles.CreateCatalog();
        private readonly BastionBattleGridMapping _layout;
        private readonly Guid _gunners;
        private readonly DuelTask[] _tasks = new DuelTask[DuelRange.MaximumDuration];
        private readonly Guid[] _workOrders = new Guid[DuelRange.MaximumDuration];
        private readonly BastionHullFace[] _bow;
        private readonly Action _payForMovement;
        private readonly FirstMarchBattery _battery;
        private readonly WeaponMountState _gun;
        private BastionTurnSession _session;
        public Guid Id => _battery.Hull.Id;
        public MarchChassis Chassis => _battery.Chassis;
        public BattlePosition Position { get; private set; }
        public int Fuel => _battery.FuelUnits;
        public decimal Moved { get; private set; }
        public int Rounds => _gun.Magazine.RemainingRounds;
        public int Stock => _battery.Store.AmmoStorage.GetFullPackageCount(_battery.Package.Id);
        public int Salvos => _gun.RecordedShotCount;
        public int GunCondition => _battery.Gun.CurrentDurability;
        public WeaponMountStage Stage => _gun.Stage;
        public int ReloadLeft => _gun.RemainingReloadPhases;
        public long InitialArmor { get; }
        public long BowArmor => _bow.Sum(face => _battery.Hull.TryGetBaseArmor(face, out var armor)
            ? armor.CurrentIntegrity : 0L);
        public bool CanDrive => Fuel >= _battery.FuelPerTurn && _battery.Assess().CanMarch;
        public bool Powered { get; private set; }
        public bool GunDisabled => !FirstMarchReadiness.Intact(_battery.Gun);
        public bool Feeding => _session?.ActiveAmmoFeedDeliveryJobs.Count > 0;
        public DuelTask Task(int phase) => _tasks[phase-1];
        public BattleParticipant Initial => _layout.Participant;
        public FirstMarchBattery Equipment => _battery;
        public DamageControl Control { get; }
        public MarchOrder Order { get; private set; }
        public DuelAim Aim { get; private set; }

        internal DuelMachine(MarchChassis chassis, bool east, decimal x, bool damageControl)
        {
            // Local range ammunition only. The standard projectile, its effects,
            // firing cycle and every other scene retain their definitions.
            var standard = StandardArmamentDefinitions.CreateProjectilePackage();
            var shell = new AmmunitionDefinition("range.projectile", standard.Ammunition.CompatibilityKey,
                1, 1, 0, new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 110, 30,
                    releasesPayloadOnInteriorEntry: true),
                new WeaponImpactProfile(38, 20, 0, 1.8m, new BattleInteriorEffectBudget(20, 0, 20, 0),
                    appliesOriginFragmentModuleEffect: true));
            var package = new AmmoPackageDefinition("range.magazine", shell, 8, 8, 8, 0, standard.FeedFormatId);
            _battery = FirstMarchBattery.CreateDuel(chassis, package, out _payForMovement);
            var team = new FirstMarchCrew(_battery);
            if (damageControl) Control = new DamageControl(_battery, team, 3, managedByDuel: true);
            _bow = _battery.Hull.HullMask.EnumerateExteriorFaces()
                .Where(face => face.Direction == GridDirection.Right).ToArray();
            InitialArmor = BowArmor;
            _gun = _battery.Gun.WeaponMounts.Single();
            _gunners = team.Assignments.Single(a => a.Current == _battery.Gun).Brigade.Id;
            Position = new BattlePosition(x, MarchSuspension.Height(chassis, false));
            var facing = east ? BattleFacing.Left : BattleFacing.Right;
            var participant = BattleParticipant.FromBastion(_battery.Hull, Guid.NewGuid(), Position,
                new BattleGeometry(48, 8, facing)).WithMovementLimits(new BattleMovementLimits(8, 5, 2));
            _layout = new BastionBattleGridMapping(participant, 3, 2, default);
            RefreshPower();
        }

        private void RefreshPower()
        {
            // Only the traction tank is metered on this range. The generator
            // keeps its own emergency reserve for stationary weapons.
            var generator = _battery.Generator;
            Powered = FirstMarchReadiness.Intact(generator) &&
                _battery.Hull.PreviewPowerDistribution().Allocations.Any(a => a.ModuleId == generator.Id &&
                    a.EffectiveMode == ModulePowerMode.Active) &&
                _battery.Hull.CalculateModuleWorkEfficiency(generator.Id, Profiles)
                    .Get(WorkType.Engineering).IsMinimumMet;
        }

        // Intents reserve the gun crew by phase. A reload after a future shot
        // cannot be validated against today's breech. Resolution validates
        // every reservation against the live weapon when its phase is due.
        internal void Schedule(BattleTurnCoordinator clock, DuelMachine target, MarchOrder move,
            DuelAim aim, ICollection<BattleFirePlanEntry> shots)
        {
            if (!clock.TryGetLocalSession(Id, out _session)) throw new InvalidOperationException();
            Control?.Schedule(_session);
            RefreshPower();
            Order = move;
            Aim = aim;
            Array.Clear(_tasks, 0, _tasks.Length);
            Array.Clear(_workOrders, 0, _workOrders.Length);
            if (GunDisabled || !_session.Cycle.ActiveBrigades.Any(b => b.BrigadeId == _gunners))
            {
                if (aim != DuelAim.Hold) Array.Fill(_tasks, DuelTask.Unavailable);
                return;
            }

            var goal = BattleAimTarget.AtParticipant(target.Id,
                aim == DuelAim.Upper ? new BattlePosition(40.5m, 4.7m) : new BattlePosition(46.5m, 1m));
            var time = clock.CurrentTime;
            int ammo = Rounds;
            // Morale and a crowded gun compartment can slow a recovering team.
            // Forecast using the current crew, retaining only compatible work.
            decimal pace = 1m;
            if (Control != null && _battery.Hull.TryGetBrigade(_gunners, out var crew))
                pace = WeaponCrewPerformanceCalculator.CalculateWorkUnits(
                    _battery.Hull, _battery.Gun, _gun, crew, Profiles);
            int Ticks(decimal remaining) => (int)Math.Ceiling(Math.Max(0m, remaining) / pace);
            int reload = Ticks(ReloadLeft - _gun.ReloadWorkFraction);
            int prep = Ticks(_gun.Definition.PreparationPhases - _gun.PreparationProgress - _gun.PreparationWorkFraction);
            int point = Ticks(_gun.Definition.AimingPhases - (_gun.HasCompatibleAim(goal)
                ? _gun.AimingProgress + _gun.AimingWorkFraction : 0m));
            if (ammo == 0 && !Feeding && Stock > 0)
                _session.TryPlanAmmoFeedDelivery(_battery.Line, _battery.Package, out _);
            int feed = _session.ActiveAmmoFeedDeliveryJobs.Select(j=>j.RequiredPhases-j.CompletedPhases)
                .DefaultIfEmpty(0).Max();

            for (int i=0; i<time.ActionPhaseCount; i++)
            {
                if (i == feed && feed > 0) ammo = _battery.Package.RoundsPerPackage;
                if (reload > 0)
                {
                    _tasks[i] = DuelTask.Reload;
                    Reserve(new ReloadWeaponMountOrder(Guid.NewGuid(), _gunners, _battery.Gun.Id, _gun.MountKey), i+1);
                    reload--;
                }
                else if (aim == DuelAim.Hold) continue;
                else if (ammo == 0) _tasks[i] = feed > i ? DuelTask.Supply : DuelTask.Unavailable;
                else if (prep > 0 || point > 0)
                {
                    _tasks[i] = prep > 0 ? DuelTask.Prepare : DuelTask.Aim;
                    if (prep > 0) prep--; else point--;
                    Reserve(new PrepareWeaponMountOrder(Guid.NewGuid(), _gunners, _battery.Gun.Id, _gun.MountKey, goal), i+1);
                }
                else
                {
                    _tasks[i] = DuelTask.Fire;
                    var cost = new WeaponActionResourceRequest(Guid.NewGuid(), _battery.Gun.Id, _gun.MountKey,
                        requestedRounds: 1, brigadeId: _gunners);
                    shots.Add(new BattleFirePlanEntry(_layout, new BattleFireOrder(Id, cost, goal,
                        time.TurnNumber, i+1, default)));
                    ammo--;
                    reload = Ticks(_gun.Definition.ReloadPhases);
                    prep = Ticks(_gun.Definition.PreparationPhases);
                    point = Ticks(_gun.Definition.AimingPhases);
                }
            }

            void Reserve(ITurnOrder order, int phase)
            {
                var slot = new PhaseReservation(order.OrderId, phase, _gunners);
                if (!_session.Draft.TryAddOrderWithReservation(order, slot))
                    throw new InvalidOperationException("The duel roster has an overlapping reservation.");
                _workOrders[phase-1] = order.OrderId;
            }
        }

        internal decimal Intent()
        {
            if (Order == MarchOrder.Hold || !CanDrive) return 0;
            decimal speed = ConvoyMobility.Cruise(Chassis) * .32m;
            return Order == MarchOrder.Reverse ? -.6m * speed : speed;
        }

        internal BattleMoveRequest Movement(decimal delta)
        {
            // Settle during the last paid step so no extra powered phase is
            // needed after the traction reserve is exhausted.
            decimal rise = MarchSuspension.Height(Chassis, delta != 0 && Fuel >= 2 * _battery.FuelPerTurn) - Position.Y;
            if (delta == 0 && (rise == 0 || !CanDrive)) return null;
            return new BattleMoveRequest(Id, delta, rise);
        }

        internal void Publish(BattleSpatialPhaseResult phase, int number, bool interrupted)
        {
            if (!phase.Space.TryGetParticipant(Id, out var participant)) throw new InvalidOperationException();
            decimal travel = participant.Position.X - Position.X;
            if (travel != 0) _payForMovement();
            Moved += Initial.Geometry.Facing == BattleFacing.Right ? travel : -travel;
            Position = participant.Position;
            int index = number-1;
            if (_tasks[index] == DuelTask.Fire && !phase.FireExecutions.Any(f=>f.SourceParticipantId == Id))
                _tasks[index] = DuelTask.Skipped;
            if (_workOrders[index] != Guid.Empty && !_session.LastPhaseResult.OrderEntries
                .Any(entry => entry.OrderId == _workOrders[index] && entry.WasCommitted))
                _tasks[index] = DuelTask.Skipped;
            if (interrupted)
            {
                for (int i = number; i < _tasks.Length; i++)
                    if (_workOrders[i] != Guid.Empty || _tasks[i] == DuelTask.Fire)
                        _tasks[i] = DuelTask.Skipped;
            }
            Control?.AdvanceAfterBattlePhase(_session);
            RefreshPower();
        }
    }
}
