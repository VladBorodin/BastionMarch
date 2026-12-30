using System;
using System.Linq;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.Combat
{
    // One directed effect over the part of its flight disclosed this phase.
    public readonly struct RangeRay
    {
        public RangeWeapon Weapon { get; }
        public bool Friendly { get; }
        public bool Intercept { get; }
        public BattlePosition Start { get; }
        public BattlePosition End { get; }
        public decimal Until { get; }
        public int Launch { get; }
        public int Age { get; }
        public decimal Degrees { get; }

        internal RangeRay(DirectShot shot,int tick,BattlePosition end,decimal until)
        {
            Weapon=shot.Weapon;
            Friendly=shot.Friendly;
            Intercept=shot.Intercept;
            Launch=shot.Launch;
            Age=tick-Launch;
            Degrees=shot.Degrees;
            Start=shot.At(Age);
            End=end;
            Until=until;
        }
    }

    internal sealed class DirectShot
    {
        internal readonly RangeWeapon Weapon;
        internal readonly bool Friendly, Intercept, Observed;
        internal readonly int Launch;
        internal readonly decimal Degrees;
        private readonly decimal _sign, _vx, _vy;
        private readonly BattlePosition _muzzle, _aim;
        internal bool Ended { get; set; }
        internal bool Plasma => Weapon==RangeWeapon.Plasma;
        internal decimal Lifetime { get; }

        internal DirectShot(GunneryBattery source, GunneryOrder order, decimal contact,
            int tick, bool observed)
        {
            Weapon=order.Weapon;
            Friendly=!source.East;
            Intercept=order.Intercept;
            Observed=observed;
            Launch=tick;
            _sign=Friendly ? 1 : -1;
            var pivot=new BattlePosition(source.Center+_sign*(RangeArmament.AxisX-24),
                GunneryArc.Deck+RangeArmament.AxisY);
            _aim=new BattlePosition(contact,Intercept ? 1 : GunneryArc.Deck+order.Deck*2+1);
            decimal dx=_aim.X-pivot.X, dy=_aim.Y-pivot.Y;
            decimal len=(decimal)Math.Sqrt((double)(dx*dx+dy*dy));
            Degrees=(decimal)(Math.Atan2((double)dy,(double)Math.Abs(dx))*180/Math.PI);
            _muzzle=new BattlePosition(pivot.X+dx*RangeArmament.Barrel/len,
                pivot.Y+dy*RangeArmament.Barrel/len);
            decimal speed=Plasma ? RangeArmament.PlasmaSpeed : len;
            _vx=speed*dx/len;
            _vy=speed*dy/len;
            // Keep the entire rated flight after launch. A lost contact
            // cannot shorten the shot or redirect it to a new sighting.
            Lifetime=Plasma ? RangeArmament.Reach(Weapon)/speed : 1;
        }

        internal BattlePosition At(decimal t) => new(_muzzle.X+_vx*t,_muzzle.Y+_vy*t);

        // A ray uses start-of-phase geometry. Bolts use target-relative
        // motion over just this phase, including edges of the stepped roof.
        internal BattlePosition? Trace(GunneryBattery target,int tick,out decimal time,out BastionHullFace? contact)
        {
            int age=tick-Launch;
            contact=null;
            time=Math.Min(1,Lifetime-age);
            if (Ended) return null;
            if (Intercept)
            {
                time=0;
                return _aim;
            }
            decimal speed=Plasma ? target.Motion.Travel : 0;
            decimal vx=_sign*(_vx-speed);
            var p=At(age);
            decimal start=_sign*(p.X-target.Motion.From);
            foreach (var face in target.Equipment.Hull.HullMask.EnumerateExteriorFaces())
            {
                decimal x=24-(face.Cell.X+1)*3;
                decimal y=GunneryArc.Deck+face.Cell.Deck*2;
                decimal t;
                if (face.Direction==GridDirection.Right)
                {
                    t=(x-start)/vx;
                    decimal z=p.Y+_vy*t;
                    if (z<y || z>y+2) continue;
                }
                else if (face.Direction==GridDirection.Up && _vy<0)
                {
                    t=(y+2-p.Y)/_vy;
                    decimal u=start+vx*t;
                    if (u<x || u>x+3) continue;
                }
                else continue;
                if (t<0 || t>time) continue;
                time=t;
                contact=face;
            }
            if (contact.HasValue)
            {
                var point=At(age+time);
                if (!Plasma) time=0;
                return point;
            }
            if (age+time<Lifetime) return null;
            return At(Lifetime);
        }
    }

    public sealed partial class GunneryBattery
    {
        private bool _tracking, _scoutAim;
        private int _deck, _cooldown, _beltDelay, _beltPacks=2;
        private RangeWeapon _selected;
        private readonly EnergyAccumulatorState _bank;
        public int Charge => (int)(_bank?.StoredEnergyUnits ?? 0);
        internal bool BankOnline => _bank!=null && FirstMarchReadiness.Intact(Equipment.Reserve)
            && _stations.Design.Power.Allocations.Any(a => a.ModuleId==Equipment.Reserve.Id &&
                a.EffectiveMode==ModulePowerMode.Active);
        public int Heat { get; private set; }
        public int Belt { get; private set; }=RangeArmament.Belt;
        public int Belts => _beltPacks;
        public int DirectDelay => _cooldown;
        public int DirectShots { get; private set; }
        public int ContinuousSteps { get; private set; }

        public GunneryWork DirectGate(GunneryOrder order,decimal? fix)
        {
            if (!Power || RangeArmament.Cost(order.Weapon)>0 && !BankOnline) return GunneryWork.NoPower;
            if (!DirectOperable) return GunneryWork.NoCrew;
            if (!fix.HasValue) return GunneryWork.NoFix;
            decimal range=(East ? -1 : 1)*(fix.Value-Center);
            if (range<(order.Intercept ? 42 : 70) || range>RangeArmament.Reach(order.Weapon))
                return GunneryWork.OutOfArc;
            if (order.Weapon==RangeWeapon.MachineGun && Belt<RangeArmament.Burst)
            {
                if (!FirstMarchReadiness.Intact(Equipment.Shaft) ||
                    !_control.CanOperate(Equipment.Store,WorkType.Logistics)) return GunneryWork.FeedBlocked;
                return !_trainingSupply && _beltPacks==0 ? GunneryWork.Empty : GunneryWork.BeltFeed;
            }
            if (Heat+RangeArmament.Heat(order.Weapon)>100) return GunneryWork.Cooling;
            if (Charge<RangeArmament.Cost(order.Weapon)) return GunneryWork.Charging;
            if (_cooldown>0) return GunneryWork.Reload;
            return GunneryWork.Fire;
        }

        internal void Cycle(int turn,int phase)
        {
            if (!Mobile) return;
            if (Power && BankOnline)
            {
                long grant=Math.Min(_stations.Design.Power.PowerReserve,RangeArmament.Recharge);
                long accepted=Math.Min(grant,_bank.GetRemainingChargeCapacityForPhase(turn,phase));
                if (accepted>0) Require(_bank.TryChargeForPhase(turn,phase,accepted));
            }
            Heat=Math.Max(0,Heat-(Power && FirstMarchReadiness.Intact(Equipment.Vent) ? RangeArmament.Cooling : 4));
            if (_cooldown>0) _cooldown--;
        }

        internal DirectShot Direct(GunneryOrder order,decimal? fix,int tick,bool observed)
        {
            if (!order.Direct || !order.Fire)
            {
                if (order.Direct) Work=GunneryWork.Idle;
                _tracking=false;
                ContinuousSteps=0;
                return null;
            }
            var gate=DirectGate(order,fix);
            if (gate!=GunneryWork.Fire)
            {
                Work=gate;
                ContinuousSteps=0;
                if (gate==GunneryWork.BeltFeed && ++_beltDelay==2)
                {
                    _beltDelay=0;
                    Belt=RangeArmament.Belt;
                    if (!_trainingSupply) _beltPacks--;
                }
                if (gate!=GunneryWork.Reload) _tracking=false;
                return null;
            }
            if (!_tracking || _selected!=order.Weapon || order.Deck!=_deck || order.Intercept!=_scoutAim)
            {
                _tracking=true;
                _selected=order.Weapon;
                _deck=order.Deck;
                _scoutAim=order.Intercept;
                ContinuousSteps=0;
                Work=GunneryWork.Tracking;
                if (!BattleStations) _mount.TryCancelPreparation();
                return null;
            }
            int cost=RangeArmament.Cost(_selected);
            if (cost>0) Require(_bank.TryDischarge(cost));
            Heat+=RangeArmament.Heat(_selected);
            if (_selected==RangeWeapon.MachineGun) Belt-=RangeArmament.Burst;
            ContinuousSteps=_selected==RangeWeapon.ContinuousLaser ? ContinuousSteps+1 : 0;
            _cooldown=_selected switch { RangeWeapon.Plasma=>4, RangeWeapon.Laser=>3, _=>0 };
            Work=GunneryWork.Fire;
            DirectShots++;
            return new DirectShot(this,order,fix.Value,tick,observed);
        }
    }
}
