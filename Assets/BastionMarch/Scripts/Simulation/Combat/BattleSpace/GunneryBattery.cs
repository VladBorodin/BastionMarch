using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    public enum GunneryWork { Idle, Prepare, Aim, Fire, Reload, Supply, NoPower, NoCrew, FeedBlocked, Empty, OutOfArc,
        NoFix, Charging, Cooling, Tracking, BeltFeed }

    public readonly struct GunneryOrder
    {
        public decimal X { get; }
        public decimal Radius { get; }
        public int Angle { get; }
        public bool Fire { get; }
        public ScoutOrder Scout { get; }
        public MarchOrder Course { get; }
        public bool Engineers { get; }
        public bool Search { get; }
        public EngineerMission Mission { get; }
        public RangeWeapon Weapon { get; }
        public int Deck { get; }
        public bool Intercept { get; }
        public bool Direct => RangeArmament.Direct(Weapon);

        public GunneryOrder(decimal x, decimal radius = 0, int angle = 50, bool fire = true,
            ScoutOrder scout = ScoutOrder.Keep, MarchOrder course = MarchOrder.Hold, bool engineers = false,
            bool search = false, RangeWeapon weapon = RangeWeapon.Standard, int deck = 0,
            bool intercept = false, EngineerMission mission = EngineerMission.Scout)
        {
            X = x;
            Radius = radius;
            Angle = angle;
            Fire = fire;
            Scout = scout;
            Course = course;
            Mission = engineers && mission==EngineerMission.Scout ? EngineerMission.BridgeLayer : mission;
            Engineers = Mission!=EngineerMission.Scout;
            Weapon = weapon;
            Deck = deck;
            Intercept = intercept;
            Search = search;
        }

        public bool ValidFor(GunneryBattery side) =>
            X >= 0 && X <= side.Extent && Radius >= 0 && Radius <= 180 &&
            Course >= MarchOrder.Hold && Course <= MarchOrder.Reverse &&
            Mission >= EngineerMission.Scout && Mission <= EngineerMission.Carrier &&
            Weapon >= RangeWeapon.Standard && Weapon <= RangeWeapon.MachineGun &&
            Deck>=0 && Deck<4 && (!Intercept || Weapon==RangeWeapon.MachineGun) &&
            (side.Mobile || Course == MarchOrder.Hold && !Engineers && Weapon==RangeWeapon.Standard) &&
            (!Search || side.Mobile && Scout == ScoutOrder.Send) &&
            (Angle == 38 || Angle == 50 || Angle == 65) &&
            Scout >= ScoutOrder.Keep && Scout <= ScoutOrder.Recall;

        internal bool CanReach(GunneryBattery side) =>
            ValidFor(side) && (side.East ? side.Center-X : X-side.Center) >= 70;

        public decimal Lower(GunneryBattery side) => Math.Max(X-Radius, side.East ? 0 : side.Center+70);
        public decimal Upper(GunneryBattery side) => Math.Min(X+Radius, side.East ? side.Center-70 : side.Extent);
    }

    /// <summary>One manual roof mount at the rated turret station. It has its
    /// own magazine and takes ballistic packages from the real ammunition bay.
    /// The independent bow mount uses a separate detail, belt and capacitor.</summary>
    public sealed partial class GunneryBattery
    {
        private const string Shell = "range.shell", Crate = "range.crate";
        private static readonly WeaponDeliveryProfile Delivery =
            new(WeaponDeliveryMode.BallisticProjectile, GunneryRange.MobileLength, 450);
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
        public decimal Center { get; private set; }
        public decimal Origin { get; }
        public bool Mobile { get; }
        public bool BattleStations { get; }
        public bool DirectOperable { get; private set; }
        internal bool CanMan(RangeWeapon weapon) => RangeArmament.Direct(weapon) ? DirectOperable : Operable;
        public int Extent => Mobile ? GunneryRange.MobileLength : GunneryRange.Length;
        public FirstMarchScenario Layout { get; }
        public FirstMarchBattery Equipment => Layout.Battery;
        public DamageControlReport Repair => _control.Last;
        public Guid? PriorityId => _control.PriorityId;
        public int Packages
        {
            get
            {
                var store=Equipment.Store.AmmoStorage;
                int total=0;
                foreach (var id in store.StoredPackageIds) total+=store.GetFullPackageCount(id);
                return total;
            }
        }
        public int Magazines => Equipment.Store.AmmoStorage.GetFullPackageCount(Crate);
        public int Rounds => _mount.Magazine.RemainingRounds;
        public int Shots => _mount.RecordedShotCount;
        public int ReloadLeft => _mount.RemainingReloadPhases;
        internal int DelayToFire => ReloadLeft + (_mount.Magazine.IsEmpty ? 2-_feeding : 0) +
            (_mount.Stage == WeaponMountStage.Idle || _mount.IsReloading ? 2 : 1);
        public int FeedProgress => _feeding;
        public int Angle { get; private set; } = 50;
        public GunneryWork Work { get; private set; }
        public bool Power { get; private set; }
        public bool Radio { get; private set; }
        public bool Operable { get; private set; }
        public bool CanPrioritize(Guid id) => _control.CanPrioritize(id);

        internal GunneryBattery(decimal center, bool east, bool practice, bool mobile=false,bool battleStations=false)
        {
            Origin = Center = center;
            Mobile = mobile;
            BattleStations=battleStations;
            Motion = BatteryMove.Stationary(center);
            East = east;
            _trainingSupply = practice;
            _randomKey = east ? new Guid("24306127-ca44-41cd-a08b-8a736aa8cf67") :
                new Guid("cdb21aa0-28bf-43f3-a844-3284e34091b0");
            Layout = new FirstMarchScenario(MarchChassis.Tracked, convoy: true);
            if (BattleStations) Layout.Crew.StaffBowGun();
            _control = new DamageControl(Equipment, Layout.Crew);
            if (mobile)
            {
                Require(Equipment.Reserve.TryGetEnergyAccumulator("reserve",out _bank));
                _bank.PrimeBeforeDeployment();
            }
            Require(_mount.Magazine.TryInstallFullPackage(Package));
            Require(Equipment.Store.AmmoStorage.TryStoreFullPackages(Package, 2));
            if (BattleStations) EnableHazards();
            CheckPosts();
        }

        private static void Require(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Artillery mount transition failed.");
        }

        internal bool SetRepair(Guid? priority) => _control.TrySetPriority(priority);

        internal void Recover(int tick)
        {
            if (Mobile) AdvanceFires(tick);
            Require(_control.TryAdvance(tick));
            if (Mobile) PublishFires();
            CheckPosts();
        }

        private void CheckPosts()
        {
            _stations = Layout.Crew.Assess();
            Power = _stations.HasPower;
            Radio = Power && _control.CanOperate(Equipment.Radio, WorkType.Communications);
            Operable = Power && _control.CanOperate(Equipment.TurretPost);
            DirectOperable = BattleStations ? Power && _control.CanOperate(Equipment.Gun) : Operable;
        }

        internal GunneryArc? Execute(GunneryOrder order, BattleRandomSource rolls, int turn, int phase,
            BatteryMove motion, RangeWeather weather, bool calibrated = false)
        {
            if (!BattleStations) _tracking = false;
            if (!Power) return Wait(GunneryWork.NoPower);
            if (!Operable) return Wait(GunneryWork.NoCrew);
            if (_mount.IsReloading)
            {
                Require(_mount.TryApplyReloadPhase());
                return Wait(GunneryWork.Reload);
            }
            if (!order.Fire) return Wait(GunneryWork.Idle);
            if (!order.CanReach(this)) return Wait(GunneryWork.OutOfArc);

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

            // The mount lays on a world order. The near limit slides while
            // driving and clips the sample only when the shot actually leaves.
            decimal lower = Math.Max(0, order.X-order.Radius);
            decimal upper = Math.Min(Extent, order.X+order.Radius);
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
            lower = order.Lower(this);
            upper = order.Upper(this);
            decimal intended = lower + (upper-lower)*(decimal)rolls.SampleUnit(turn, phase, _randomKey, 74);
            decimal error = (decimal)(2*rolls.SampleUnit(turn, phase, _randomKey, 75)-1);
            if (Mobile && !calibrated)
                error = (error+(decimal)(2*rolls.SampleUnit(turn, phase, _randomKey, 76)-1))/2;
            decimal dispersion = calibrated ? .25m : Dispersion(intended, motion, weather);
            decimal actual = Math.Clamp(intended + error*dispersion, 0, Extent);
            var shot = new GunneryArc(Center, East, actual, Angle, weather);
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
