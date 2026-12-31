using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    public enum OpShieldSide { Global, Top, Front, Rear, Bottom }

    // All endpoints are expressed in the same hull metres as the armour.
    // For global fields they are opposite corners, otherwise the two ends.
    public sealed class OpShield
    {
        private readonly OperationHull _hull;
        private ShieldModuleState _state;
        private int _minimumPower;
        private bool _announced;
        public int RoomId { get; }
        public OpShieldSide Side { get; }
        public OpPoint Start { get; }
        public OpPoint End { get; }
        public int Load { get; }
        public int Charge => (int)_state.Field.CurrentCharge;
        public int Capacity => (int)_state.Field.Definition.MaxCharge;
        public ShieldSetupStage Stage => _state.Stage;
        public bool Powered => _minimumPower>0 && _hull.AvailablePower>=_minimumPower && _hull.Crew.CanWork(RoomId);
        public bool Active => _state.IsFieldActive(Powered);
        public int Recovered { get; private set; }

        internal OpShield(OperationHull hull,OpRoom room,OpShieldSide side,ShieldModuleState state)
        {
            _hull=hull;
            RoomId=room.Id;
            _state=state;
            Side=side;
            Load=OpBlueprint.Part('J',hull.Frame).Demand*room.Width;
            if(side==OpShieldSide.Global)
            {
                Start=new OpPoint(-1.5,-1);
                End=new OpPoint(hull.Width+1.5,hull.Height+1);
            }
            else
            {
                var center=room.Center;
                bool horizontal=side is OpShieldSide.Top or OpShieldSide.Bottom;
                center+=horizontal ? new OpPoint(0,side==OpShieldSide.Top ? 4 : -4) :
                    new OpPoint(side==OpShieldSide.Front ? 6 : -6,0);
                var radius=horizontal ? new OpPoint(4.5,0) : new OpPoint(0,3);
                Start=center-radius;
                End=center+radius;
            }
        }

        internal int Allocate(int supply,int committed)
        {
            Recovered=0;
            bool available=committed+Load<=supply && _hull.Crew.CanWork(RoomId);
            _minimumPower=available ? committed+Load : 0;
            Announce();
            return available ? Load : 0;
        }

        internal int Recover(int budget)
        {
            _state=_state.AssessPhase(Powered,budget,out long spent);
            Recovered=(int)spent;
            Announce();
            return Recovered;
        }

        internal void Stow()
        {
            // Transit has no battle phases. Disconnect the projected field
            // while retaining the capacitor charge and setup progress.
            _minimumPower=0;
            _announced=false;
            Recovered=0;
        }

        private void Announce()
        {
            bool raised=Active;
            if(_announced==raised) return;
            _hull.Note(raised ? "op.shieldReady" : "op.shieldOff",RoomId);
            _announced=raised;
        }

        internal int Absorb(OpContact contact,RangeWeapon weapon,int incoming,bool commit) =>
            Absorb(contact.Local,contact.Normal,contact.Time,weapon,incoming,commit);

        internal int Absorb(OpPoint point,OpPoint normal,double time,RangeWeapon weapon,int incoming,bool commit)
        {
            if(incoming<=0 || !Active) return 0;
            var kind=RangeImpactResolver.Profile(weapon).ThermalUnits>0
                ? ArmorDirectedImpactKind.Thermal : ArmorDirectedImpactKind.Kinetic;
            var result=ShieldFieldCalculator.AssessContact(_state.Field,true,kind,incoming);
            int amount=(int)result.AbsorbedUnits;
            if(commit && amount>0)
            {
                _state=_state.ApplyDirectedContact(result);
                _hull.RegisterShieldHit(new OpShieldHit(RoomId,point,normal,time,amount));
                if(_state.Field.IsDepleted)
                {
                    _hull.Note("op.shieldBreak",RoomId);
                    _announced=false;
                }
            }
            return amount;
        }
    }

    public readonly struct OpShieldHit
    {
        public readonly int RoomId,Absorbed;
        public readonly OpPoint Local,Normal;
        public readonly double Time;
        internal OpShieldHit(int roomId,OpPoint point,OpPoint normal,double time,int absorbed)
        {
            RoomId=roomId; Local=point; Normal=normal;
            Time=time; Absorbed=absorbed;
        }
    }

    public sealed partial class OperationHull
    {
        public IReadOnlyList<OpShield> Shields { get; private set; }=Array.Empty<OpShield>();
        public IReadOnlyList<OpShieldHit> ShieldHits { get; private set; }=Array.Empty<OpShieldHit>();
        private List<OpShieldHit> _shieldHits;
        public int ShieldSlots { get; private set; }
        public int ShieldDemand { get; private set; }
        public int ShieldCapacity { get; private set; }
        public int ShieldCharge
        {
            get
            {
                int sum=0;
                for(int i=0;i<Shields.Count;i++) sum+=Shields[i].Charge;
                return sum;
            }
        }
        private int _shieldBudget;
        private int _shieldBudgetTick=-1;

        private void FitShields(OpReview report)
        {
            if(!_rooms.Exists(r=>r.Role==OpRole.Shield)) return;
            var cells=new List<GridPosition>();
            foreach(var r in Rooms)
                for(int i=0;i<r.Width;i++) cells.Add(new GridPosition(r.X+i,r.Y));
            var mask=new BastionHullMask(Columns,Decks,cells);
            var fields=new List<OpShield>();
            foreach(var room in Rooms)
            {
                if(room.Role!=OpRole.Shield) continue;
                int cellsWide=room.Width;
                int cost=cellsWide switch {1=>3,2=>4,4=>6,_=>0};
                if(cost==0) {report.At("shieldSize",2,room,DesignLeft);continue;}
                ShieldSlots+=cost;
                if(ShieldSlots>BastionGrid.ShieldInstallationLimit)
                    report.At("shieldLimit",2,room,DesignLeft);
                bool large=cellsWide>1;
                var feature=new ShieldModuleFeatureDefinition(
                    new ShieldFieldDefinition(88*cellsWide,6*cellsWide,1,2,1),
                    large,large ? null : new GridPosition(0,0),1,8*cellsWide);
                var blank=new ShieldModuleState(feature);
                var origin=new GridPosition(room.X,room.Y);
                OpShield emitter=null;
                if(large && blank.TryRequestConfiguration(mask,origin,ShieldCoverageMode.Global,null,out var field))
                    emitter=new OpShield(this,room,OpShieldSide.Global,field);
                else if(!large)
                {
                    foreach(var direction in new[]{GridDirection.Up,GridDirection.Right,GridDirection.Left,GridDirection.Down})
                    {
                        if(!blank.TryRequestConfiguration(mask,origin,ShieldCoverageMode.Local,direction,out field)) continue;
                        var side=direction switch
                        {
                            GridDirection.Up=>OpShieldSide.Top,GridDirection.Down=>OpShieldSide.Bottom,
                            GridDirection.Left=>OpShieldSide.Rear,_=>OpShieldSide.Front
                        };
                        var local=new OpShield(this,room,side,field);
                        if(!FlatBacking(local)) continue;
                        emitter=local;
                        break;
                    }
                }
                if(emitter==null) {report.At("shieldEdge",2,room,DesignLeft);continue;}
                fields.Add(emitter);
                ShieldDemand+=emitter.Load;
                ShieldCapacity+=emitter.Capacity;
            }
            if(Generation==Demand) report.Mark("shieldReserve",key:'J');
            Shields=fields.AsReadOnly();
            _shieldHits=new List<OpShieldHit>(4);
            ShieldHits=_shieldHits.AsReadOnly();
        }

        // A step in a drawing may end in a bevel instead of an exposed
        // horizontal plate. Reject that span rather than clipping the field.
        private bool FlatBacking(OpShield shield)
        {
            if(shield.Side==OpShieldSide.Top) return shield.Start.Y==Height+1;
            if(shield.Side==OpShieldSide.Bottom) return shield.Start.Y==-1;
            int sign=shield.Side==OpShieldSide.Front ? 1 : -1;
            double x=shield.Start.X-sign*1.5;
            int count=0;
            foreach(var p in Panels)
                if(p.Start.X==x && p.End.X==x && p.Normal.X==sign &&
                    Math.Min(p.Start.Y,p.End.Y)>=shield.Start.Y && Math.Max(p.Start.Y,p.End.Y)<=shield.End.Y)
                    count++;
            return count==3;
        }

        private void OpenShieldBudget()
        {
            _shieldHits.Clear();
            _shieldBudgetTick=Tick;
            int supply=AvailablePower;
            int committed=Demand-ShieldDemand;
            foreach(var field in Shields) committed+=field.Allocate(supply,committed);
            int spare=Math.Max(0,supply-committed);
            if(Working(OpRole.Battery))
            {
                int charged=Math.Min(spare,Math.Min(RangeArmament.Capacity-Charge,RangeArmament.Recharge));
                Charge+=charged;
                spare-=charged;
            }
            _shieldBudget=spare;
        }

        private void RecoverShields()
        {
            if(_shieldBudgetTick!=Tick) return;
            _shieldBudgetTick=-1;
            foreach(var field in Shields) _shieldBudget-=field.Recover(_shieldBudget);
        }

        internal void RegisterShieldHit(OpShieldHit hit)
        {
            _shieldHits.Add(hit);
            Note("op.shieldHit",hit.RoomId,hit.Absorbed);
        }
    }
}
