using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    public enum RangeTopic { Weapons, Damage, Crew, Recon }
    public enum RangeNotice
    {
        Fired, Interrupted, Stopped, Contact, Miss, Plate, Compartment, Team,
        Burning, Fighting, Extinguished, Repair, Sound, Acquired, Lost, Bridge,
        PatrolLost, PatrolHit, Incoming, Depart, Offload, Construction, Board, Return
    }

    // One observer's immutable stream, scoped to a single engagement. The
    // ordinal distinguishes even two contacts at the same place and time.
    // Index is into a frozen report, never a reference to a live combatant.
    public sealed class RangeFact
    {
        public int Turn { get; }
        public int Phase { get; }
        public int Tick { get; }
        public int Ordinal { get; }
        public (int turn,int phase,int ordinal) Key => (Turn,Phase,Ordinal);
        public RangeTopic Topic { get; }
        public RangeNotice Notice { get; }
        public Guid? ModuleId { get; }
        public decimal Time { get; }
        public int Index { get; }
        public int Part { get; }

        private RangeFact(GunneryReport report, int sequence, RangeTopic topic, RangeNotice notice,
            decimal time,int index,int part,Guid? module)
        {
            Turn=report.Turn;
            Phase=report.Phase;
            Tick=report.Tick;
            Ordinal=sequence;
            Topic=topic;
            Notice=notice;
            Time=time;
            Index=index;
            Part=part;
            ModuleId=module;
        }

        internal static IReadOnlyList<RangeFact> Collect(GunneryReport r,GunneryReport previous,bool firing)
        {
            var list=new List<RangeFact>();
            void Add(RangeTopic topic, RangeNotice notice, decimal time=0, int index=-1,
                int part=-1, Guid? module=null) =>
                list.Add(new RangeFact(r,list.Count,topic,notice,time,index,part,module));

            if (r.Work==GunneryWork.Fire) Add(RangeTopic.Weapons,RangeNotice.Fired);
            else if (firing && r.Work!=previous?.Work && r.Work is GunneryWork.NoPower or GunneryWork.NoCrew
                or GunneryWork.Empty or GunneryWork.FeedBlocked or GunneryWork.Cooling or GunneryWork.NoFix
                or GunneryWork.OutOfArc or GunneryWork.Charging or GunneryWork.BeltFeed)
                Add(RangeTopic.Weapons,RangeNotice.Stopped);
            if (r.Intel.Heard) Add(RangeTopic.Recon,RangeNotice.Sound);
            foreach (var ray in r.Rays)
                if (!ray.Friendly && ray.Age==0) Add(RangeTopic.Weapons,RangeNotice.Incoming);
            foreach (var flight in r.Flights)
                if (!flight.Friendly && flight.Age==0) Add(RangeTopic.Weapons,RangeNotice.Incoming);

            for (int i=0;i<r.Events.Count;i++)
            {
                var e=r.Events[i];
                var effect=e.Strike.Impact;
                Add(e.Friendly ? RangeTopic.Weapons : RangeTopic.Damage,
                    e.Intercept ? RangeNotice.PatrolHit : e.Strike.Hit ? RangeNotice.Contact : RangeNotice.Miss,
                    e.Time,i,module:effect?.ModuleId);
                if (effect==null) continue;
                for (int n=0;n<effect.Plates.Count;n++)
                    Add(RangeTopic.Damage,RangeNotice.Plate,e.Time,i,n,effect.Plates[n].ModuleId);
                for (int n=0;n<effect.Modules.Count;n++)
                    Add(RangeTopic.Damage,RangeNotice.Compartment,e.Time,i,n,effect.Modules[n].ModuleId);
            }
            for (int i=0;i<r.Repair.Hits.Count;i++)
            {
                var h=r.Repair.Hits[i];
                if (h.TeamNumber>0) Add(RangeTopic.Crew,RangeNotice.Team,1,i,module:h.ModuleId);
            }
            for (int i=0;i<r.Fires.Sites.Count;i++)
            {
                var site=r.Fires.Sites[i];
                if (site.Destroyed) continue;
                Add(RangeTopic.Crew,site.Intensity==0 ? RangeNotice.Extinguished :
                    site.Fighting ? RangeNotice.Fighting : RangeNotice.Burning,1,i,module:site.ModuleId);
            }
            if (r.Repair.State!=DamageControlState.Idle &&
                (previous?.Repair.State!=r.Repair.State || previous.Repair.TargetId!=r.Repair.TargetId ||
                 previous.Repair.Work!=r.Repair.Work))
                Add(RangeTopic.Crew,RangeNotice.Repair,1,module:r.Repair.TargetId ?? r.Repair.LocationId);
            if (r.Intel.Visual && previous?.Intel.Visual!=true)
                Add(RangeTopic.Recon,RangeNotice.Acquired,1);
            if (!r.Intel.Visual && previous?.Intel.Visual==true)
                Add(RangeTopic.Recon,RangeNotice.Lost,1);
            var past=previous?.Intel;
            if (r.Intel.PatrolX.HasValue && past?.PatrolX==null)
                Add(RangeTopic.Recon,RangeNotice.Depart,1);
            if (r.Intel.Dismounted && past?.Dismounted!=true)
                Add(RangeTopic.Recon,RangeNotice.Offload,1);
            if (r.Intel.BuildWork>0 && (past?.BuildWork ?? 0)==0)
                Add(RangeTopic.Recon,RangeNotice.Construction,1);
            if (past?.Dismounted==true && !r.Intel.Dismounted && r.Intel.Patrol!=ScoutStatus.Lost)
                Add(RangeTopic.Recon,RangeNotice.Board,1);
            if (past?.PatrolX!=null && r.Intel.Patrol==ScoutStatus.Ready)
                Add(RangeTopic.Recon,RangeNotice.Return,1);
            if (r.Intel.BridgeKnown && previous?.Intel.BridgeKnown!=true)
                Add(RangeTopic.Recon,RangeNotice.Bridge,1);
            if (r.Intel.Patrol==ScoutStatus.Lost && previous?.Intel.Patrol!=ScoutStatus.Lost)
                Add(RangeTopic.Recon,RangeNotice.PatrolLost,1);
            if (r.Interrupted) Add(RangeTopic.Weapons,RangeNotice.Interrupted,1);
            list.Sort((a,b)=>a.Time==b.Time ? a.Ordinal.CompareTo(b.Ordinal) : a.Time.CompareTo(b.Time));
            return list.AsReadOnly();
        }
    }
}
