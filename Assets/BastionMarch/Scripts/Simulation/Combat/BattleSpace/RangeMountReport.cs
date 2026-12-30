using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    // One result per mount, including unsuccessful phases. A weapon selection
    // in the next turn must not relabel a previous discharge or refusal.
    public readonly struct RangeMountReport
    {
        public Guid ModuleId { get; }
        public RangeWeapon Weapon { get; }
        public bool Ordered { get; }
        public GunneryWork Work { get; }
        public int Shots { get; }
        public int Rounds { get; }
        public int Delay { get; }
        public int Heat { get; }
        public int Charge { get; }

        internal RangeMountReport(GunneryBattery battery,GunneryOrder order,GunneryWork work)
        {
            Weapon=order.Weapon;
            Ordered=order.Fire;
            Work=work;
            bool bow=order.Direct;
            ModuleId=(bow && battery.BattleStations ? battery.Equipment.Gun : battery.Equipment.TurretPost).Id;
            Shots=bow ? battery.DirectShots : battery.Shots;
            Rounds=bow ? battery.Belt : battery.Rounds;
            Delay=bow ? battery.DirectDelay : battery.ReloadLeft;
            Heat=bow ? battery.Heat : 0;
            Charge=bow ? battery.Charge : 0;
        }
    }

    public sealed partial class GunneryBattery
    {
        public RangeMountReport Roof { get; private set; }
        public RangeMountReport Bow { get; private set; }

        internal bool CanEngage(GunneryOrder primary, GunneryOrder? second)
        {
            if (!primary.ValidFor(this) || primary.Fire && !primary.Direct && !primary.CanReach(this))
                return false;
            if (second is not GunneryOrder companion) return true;
            // The primary carries all manoeuvre and patrol orders. The other
            // station is allowed to supply only its own fire-control order.
            return BattleStations && companion.ValidFor(this) && companion.Direct!=primary.Direct &&
                companion.Scout==ScoutOrder.Keep && companion.Course==MarchOrder.Hold &&
                !companion.Engineers && !companion.Search &&
                (!companion.Fire || companion.Direct || companion.CanReach(this));
        }

        internal (GunneryArc? shell,DirectShot ray) Engage(GunneryOrder primary,GunneryOrder? second,
            BattleRandomSource rolls,int turn,int phase,int tick,BatteryMove move,RangeWeather weather,
            decimal? fix,decimal? patrol,bool observed,bool calibrated=false)
        {
            var roof=primary.Direct ? second ?? new GunneryOrder(0,fire:false) : primary;
            var bow=primary.Direct ? primary : second ?? new GunneryOrder(0,fire:false,weapon:RangeWeapon.Laser);
            // The independent loader finishes a reload even on hold fire. A
            // single-crew calibration run retains its old shared duty cycle.
            bool serviceRoof=BattleStations || !primary.Direct;
            var shell=serviceRoof ? Execute(roof,rolls,turn,phase,move,weather,calibrated) : null;
            Roof=new RangeMountReport(this,roof,serviceRoof ? Work : GunneryWork.Idle);
            var ray=Direct(bow,bow.Intercept ? patrol : fix,tick,observed);
            Bow=new RangeMountReport(this,bow,Work);
            Work=primary.Direct ? Bow.Work : Roof.Work;
            return (shell,ray);
        }
    }
}
