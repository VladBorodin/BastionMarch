using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    public enum RangeTopic { Weapons, Damage, Crew, Recon }
    public enum RangeNotice
    {
        Fired, Interrupted, Stopped, Contact, Miss, Plate, Compartment, Team,
        Burning, Fighting, Extinguished, Repair, Sound, Acquired, Lost, Bridge,
        PatrolLost, PatrolHit, Incoming, Depart, Offload, Construction, Board, Return,
        Smoke, AirClear, Spread, MagazineDrill, Fuse, CookOff, Blast, StockSaved,
        Wounds, Aid, MedicRoute, OpenBreach, Sealed, SealWork, Emergency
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

        private static bool Smoking(RangeHazardReport report,Guid id)
        {
            foreach (var site in report.Sites)
                if (site.ModuleId==id && site.Smoke>0) return true;
            return false;
        }

        internal static IReadOnlyList<RangeFact> Collect(GunneryReport r,GunneryReport previous,GunneryBattery battery)
        {
            var list=new List<RangeFact>();
            void Add(RangeTopic topic, RangeNotice notice, decimal time=0, int index=-1,
                int part=-1, Guid? module=null) =>
                list.Add(new RangeFact(r,list.Count,topic,notice,time,index,part,module));

            void Weapon(RangeMountReport mount,RangeMountReport? old,int slot)
            {
                if (!mount.Ordered) return;
                if (mount.Work==GunneryWork.Fire)
                    Add(RangeTopic.Weapons,RangeNotice.Fired,part:slot,module:mount.ModuleId);
                else if ((old?.Work!=mount.Work || old?.Weapon!=mount.Weapon || old?.Ordered!=true) &&
                    mount.Work is GunneryWork.NoPower or GunneryWork.NoCrew or GunneryWork.Empty
                    or GunneryWork.FeedBlocked or GunneryWork.Cooling or GunneryWork.NoFix
                    or GunneryWork.OutOfArc or GunneryWork.Charging or GunneryWork.BeltFeed)
                    Add(RangeTopic.Weapons,RangeNotice.Stopped,part:slot,module:mount.ModuleId);
            }
            Weapon(r.Roof,previous?.Roof,0);
            Weapon(r.Bow,previous?.Bow,1);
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
            var hazard=r.Hazards;
            var earlier=previous?.Hazards ?? RangeHazardReport.Empty;
            Guid store=battery.Equipment.Store.Id;
            if (hazard.Emergency!=earlier.Emergency) Add(RangeTopic.Crew,RangeNotice.Emergency);
            if (hazard.Drill) Add(RangeTopic.Damage,RangeNotice.MagazineDrill,1,module:store);
            for (int i=0;i<hazard.Sites.Count;i++)
            {
                var site=hazard.Sites[i];
                if (site.Spread) Add(RangeTopic.Damage,RangeNotice.Spread,1,i,module:site.ModuleId);
                if (site.Blast) Add(RangeTopic.Damage,RangeNotice.Blast,1,i,module:site.ModuleId);
                if (site.Wounded>0) Add(RangeTopic.Crew,RangeNotice.Wounds,1,i,module:site.ModuleId);
                if (site.Smoke>0 && !Smoking(earlier,site.ModuleId))
                    Add(RangeTopic.Damage,RangeNotice.Smoke,1,i,module:site.ModuleId);
            }
            foreach (var old in earlier.Sites)
                if (old.Smoke>0 && !Smoking(hazard,old.ModuleId))
                    Add(RangeTopic.Damage,RangeNotice.AirClear,1,module:old.ModuleId);
            if (hazard.MedicalTarget.HasValue && hazard.MedicalTarget!=earlier.MedicalTarget)
                Add(RangeTopic.Crew,RangeNotice.MedicRoute,1,module:hazard.MedicalTarget);
            if (hazard.Stabilized>0) Add(RangeTopic.Crew,RangeNotice.Aid,1,module:hazard.MedicalAt);
            for (int i=0;i<hazard.Breaches.Count;i++)
            {
                var opening=hazard.Breaches[i];
                if (!opening.New && !opening.Sealed) continue;
                battery.Equipment.Hull.TryGetModuleAt(opening.Face.Cell,out var post);
                Add(RangeTopic.Damage,opening.Sealed ? RangeNotice.Sealed : RangeNotice.OpenBreach,1,i,module:post?.Id);
            }
            if (hazard.Sealing) Add(RangeTopic.Crew,RangeNotice.SealWork,1);
            if (hazard.MagazineCountdown>0) Add(RangeTopic.Damage,RangeNotice.Fuse,1,module:store);
            if (hazard.Saved) Add(RangeTopic.Crew,RangeNotice.StockSaved,1,module:store);
            if (hazard.Detonated) Add(RangeTopic.Damage,RangeNotice.CookOff,1,module:store);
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
