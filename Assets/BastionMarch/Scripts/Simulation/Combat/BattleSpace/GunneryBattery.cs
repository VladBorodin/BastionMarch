using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    public enum GunneryWork { Idle, Prepare, Aim, Fire, Reload, Supply, NoPower, NoCrew, FeedBlocked, Empty }

    public readonly struct GunneryOrder
    {
        public decimal X { get; }
        public decimal Radius { get; }
        public int Angle { get; }
        public bool Fire { get; }
        public ScoutOrder Scout { get; }

        public GunneryOrder(decimal x, decimal radius = 0, int angle = 50, bool fire = true,
            ScoutOrder scout = ScoutOrder.Keep)
        {
            X = x;
            Radius = radius;
            Angle = angle;
            Fire = fire;
            Scout = scout;
        }

        internal bool Valid =>
            X >= 0 && X <= GunneryRange.Length && Radius >= 0 && Radius <= 180 &&
            (Angle == 38 || Angle == 50 || Angle == 65) &&
            Scout >= ScoutOrder.Keep && Scout <= ScoutOrder.Recall;

        internal bool CanReach(GunneryBattery side) =>
            Valid && (side.East ? side.Center-X : X-side.Center) >= 70;

        public decimal Lower(GunneryBattery side) => Math.Max(X-Radius, side.East ? 0 : side.Center+70);
        public decimal Upper(GunneryBattery side) => Math.Min(X+Radius, side.East ? side.Center-70 : GunneryRange.Length);
    }

    /// <summary>One manual roof mount at the rated turret station. It has its
    /// own magazine and takes ballistic packages from the real ammunition bay.
    /// The fixed nose gun and its two packages are not used in this exercise.</summary>
    public sealed class GunneryBattery
    {
        private const string Shell = "range.shell", Crate = "range.crate";
        private static readonly WeaponDeliveryProfile Delivery =
            new(WeaponDeliveryMode.BallisticProjectile, GunneryRange.Length, 320);
        private static readonly AmmoPackageDefinition Package = new(Crate,
            new AmmunitionDefinition(Shell, Shell, 1, 1, 0, Delivery), 8, 8, 8, 0, Crate);
        private static readonly WeaponMountFeatureDefinition Howitzer = new(
            "range.mortar", "range.roof", WeaponDeliveryMode.BallisticProjectile,
            requiredGunners: 3, preparationPhases: 1, aimingPhases: 1, reloadPhases: 2,
            cooldownPhases: 0, energyPerShot: 0, magazine: new WeaponMagazineDefinition(Shell, Crate, 8, 1),
            deliveryProfile: Delivery, aimSector: new WeaponAimSector(50, 20));
        private readonly WeaponMountState _mount = new(Howitzer);
        private readonly bool _trainingSupply;
        private readonly DamageControl _control;
        private readonly Guid _randomKey;
        private int _feeding;
        internal bool East { get; }
        public decimal Center { get; }
        public FirstMarchScenario Layout { get; }
        public FirstMarchBattery Equipment => Layout.Battery;
        public DamageControlReport Repair => _control.Last;
        public Guid? PriorityId => _control.PriorityId;
        public int Magazines => Equipment.Store.AmmoStorage.GetFullPackageCount(Crate);
        public int Rounds => _mount.Magazine.RemainingRounds;
        public int Shots => _mount.RecordedShotCount;
        public int ReloadLeft => _mount.RemainingReloadPhases;
        public int FeedProgress => _feeding;
        public int Angle { get; private set; } = 50;
        public GunneryWork Work { get; private set; }
        public bool Power { get; private set; }
        public bool Radio { get; private set; }
        public bool Operable { get; private set; }
        public bool CanPrioritize(Guid id) => _control.CanPrioritize(id);

        internal GunneryBattery(decimal center, bool east, bool practice)
        {
            Center = center;
            East = east;
            _trainingSupply = practice;
            _randomKey = east ? new Guid("24306127-ca44-41cd-a08b-8a736aa8cf67") :
                new Guid("cdb21aa0-28bf-43f3-a844-3284e34091b0");
            Layout = new FirstMarchScenario(MarchChassis.Tracked, convoy: true);
            _control = new DamageControl(Equipment, Layout.Crew);
            Require(_mount.Magazine.TryInstallFullPackage(Package));
            Require(Equipment.Store.AmmoStorage.TryStoreFullPackages(Package, 2));
            CheckPosts();
        }

        private static void Require(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Artillery mount transition failed.");
        }

        internal bool SetRepair(Guid? priority) => _control.TrySetPriority(priority);

        internal void Recover(int tick)
        {
            Require(_control.TryAdvance(tick));
            CheckPosts();
        }

        private void CheckPosts()
        {
            Power = Layout.Crew.Assess().HasPower;
            Radio = Power && _control.CanOperate(Equipment.Radio, WorkType.Communications);
            Operable = Power && _control.CanOperate(Equipment.TurretPost);
        }

        internal GunneryArc? Execute(GunneryOrder order, BattleRandomSource rolls, int turn, int phase,
            bool calibrated = false)
        {
            if (!Power) return Wait(GunneryWork.NoPower);
            if (!Operable) return Wait(GunneryWork.NoCrew);
            if (_mount.IsReloading)
            {
                Require(_mount.TryApplyReloadPhase());
                return Wait(GunneryWork.Reload);
            }
            if (!order.Fire) return Wait(GunneryWork.Idle);

            if (_mount.Magazine.IsEmpty)
            {
                if (!_control.CanOperate(Equipment.Store, WorkType.Logistics) ||
                    !FirstMarchReadiness.Intact(Equipment.Shaft)) return Wait(GunneryWork.FeedBlocked);
                if (Magazines == 0 && !_trainingSupply) return Wait(GunneryWork.Empty);
                if (++_feeding == 2)
                {
                    var depot = Equipment.Store.AmmoStorage;
                    if (_trainingSupply) Require(depot.TryStoreFullPackages(Package, 1));
                    Require(depot.TryWithdrawFullPackages(Crate, 1));
                    Require(_mount.Magazine.TryInstallFullPackage(Package));
                    _feeding = 0;
                }
                return Wait(GunneryWork.Supply);
            }

            decimal lower = order.Lower(this), upper = order.Upper(this);
            var target = lower == upper
                ? BattleAimTarget.AtWorldPoint(new BattlePosition(order.X, GunneryArc.AimHeight))
                : BattleAimTarget.AtWorldArea(new BattleBounds(
                    new BattlePosition(lower, GunneryArc.AimHeight-1),
                    new BattlePosition(upper, GunneryArc.AimHeight+1)));
            if (Angle != order.Angle) _mount.TryCancelPreparation();
            Angle = order.Angle;
            if (!_mount.IsReadyToFire || !_mount.HasCompatibleAim(target))
            {
                bool prepare = _mount.Stage == WeaponMountStage.Idle;
                Require(_mount.TryApplyPreparationPhase(1, target));
                return Wait(prepare ? GunneryWork.Prepare : GunneryWork.Aim);
            }

            // Separate, replay-stable channels for laying within a zone and
            // mechanical dispersion. No selection is made during preview.
            decimal intended = lower + (upper-lower)*(decimal)rolls.SampleUnit(turn, phase, _randomKey, 74);
            decimal error = (decimal)(2*rolls.SampleUnit(turn, phase, _randomKey, 75)-1);
            decimal dispersion = calibrated ? .25m : GunneryRange.Spread(Center, intended);
            decimal actual = Math.Clamp(intended + error*dispersion, 0, GunneryRange.Length);
            var shot = new GunneryArc(Center, East, actual, Angle);
            Require(_mount.Magazine.TryConsumeRounds(1));
            Require(_mount.TryRecordShot());
            Work = GunneryWork.Fire;
            return shot;
        }

        private GunneryArc? Wait(GunneryWork work)
        {
            Work = work;
            return null;
        }
    }
}
