using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // One bay in the cross-section, one chassis. The field package is fitted
    // at departure. A different package does not produce a replacement chassis.
    public sealed class OpPatrolVehicle
    {
        public int Id { get; }
        public int Garage { get; }
        public int Slot { get; }
        public int Damage { get; internal set; }
        public bool Outside { get; internal set; }
        public bool Lost => Damage>=100;
        public bool Parked => !Lost && !Outside;
        public bool Ready => Parked && Damage==0;
        public int ServiceCost => Lost ? 6 : (Damage+24)/25;

        internal OpPatrolVehicle(int id,int garage,int slot)
        {
            Id=id;
            Garage=garage;
            Slot=slot;
        }
    }

    public sealed partial class OperationHull
    {
        private OpTeam _patrolTeam;
        private OpPatrolVehicle _deployedVehicle;
        // An empty garage on a smaller refit is not a way to forget losses.
        private int[] _storedDamage=Array.Empty<int>();
        public IReadOnlyList<OpPatrolVehicle> PatrolFleet { get; private set; }=Array.Empty<OpPatrolVehicle>();
        public int PatrolSupplies { get; internal set; }
        public int PatrolReady => PatrolFleet.Count(v=>v.Ready);
        public int PatrolTeam => _patrolTeam?.Number ?? 0;
        public int PatrolVehicle => _deployedVehicle?.Id ?? 0;
        public int AvailableSpecialists(OpRole role) => Crew.Teams.Count(t=>t.Role==role && Crew.CanWork(t.Home));

        internal void InitPatrol()
        {
            var fleet=new List<OpPatrolVehicle>();
            foreach(var room in Rooms)
                if(room.Role==OpRole.Hangar)
                    for(int i=0;i<room.Width;i++)
                        fleet.Add(new OpPatrolVehicle(fleet.Count+1,room.Id,i));
            PatrolFleet=fleet.AsReadOnly();
            PatrolSupplies=8;
        }

        internal void RefitPatrol(OperationHull from)
        {
            if(!Tactical || !from.Tactical) return;
            PatrolSupplies=from.PatrolSupplies;
            _storedDamage=new int[Math.Max(from._storedDamage.Length,from.PatrolFleet.Count)];
            from._storedDamage.CopyTo(_storedDamage,0);
            foreach(var vehicle in from.PatrolFleet) _storedDamage[vehicle.Id-1]=vehicle.Damage;
            foreach(var vehicle in PatrolFleet)
                vehicle.Damage=vehicle.Id<=_storedDamage.Length ? _storedDamage[vehicle.Id-1] : 100;
        }

        // Every role is drawn from the existing roster. An engineering party
        // cannot be launched while saving the magazine or carrying a casualty.
        private (OpTeam team,OpPatrolVehicle vehicle) PreparePatrol(EngineerMission mission)
        {
            if(!Tactical || _patrolTeam!=null || !RadioOnline) return default;
            bool foot=mission==EngineerMission.Foot;
            var vehicle=foot ? null : PatrolFleet.FirstOrDefault(v=>v.Ready && Crew.CanWork(v.Garage));
            if(foot ? FieldOps ? DoorFor(mission,false)<0 : !Working(OpRole.Hangar) : vehicle==null) return default;
            var specialist=mission switch
            {
                EngineerMission.Carrier or EngineerMission.Foot => OpRole.Engineers,
                EngineerMission.Scout => OpRole.Scouts,
                _ => OpRole.Hangar
            };
            var team=Crew.Teams.FirstOrDefault(t=>t.Role==specialist && Crew.CanWork(t.Home) && !t.HasKit &&
                (specialist!=OpRole.Hangar || t.Home==vehicle.Garage));
            if(team==null && mission==EngineerMission.Scout && Find(OpRole.Scouts)==null)
                team=Crew.Teams.FirstOrDefault(t=>t.Home==vehicle.Garage && !t.HasKit);
            return (team,vehicle);
        }

        internal bool CanLaunch(EngineerMission mission) => PreparePatrol(mission).team!=null;
        internal bool SpecialistScout => _patrolTeam?.Role==OpRole.Scouts;

        internal bool LaunchPatrol(EngineerMission mission)
        {
            var (team,vehicle)=PreparePatrol(mission);
            if(team==null) return false;
            _patrolTeam=team;
            _deployedVehicle=vehicle;
            if(vehicle!=null) vehicle.Outside=true;
            team.Duty=OpDuty.Sortie;
            foreach(var member in team.People)
                if(member.Ready && member.Room==team.Room) member.Outside=true;
            Note(vehicle==null ? "op.patrolWalk" : "op.patrolDepart",team.Home,PatrolVehicle,team.Number);
            return true;
        }

        internal void ReceivePatrol(RangeIntelView view)
        {
            if(_patrolTeam==null) return;
            var squad=view.Squad;
            int damage=squad.Status==ScoutStatus.Ready ? squad.DockedDamage : squad.Damage;
            if(_deployedVehicle!=null)
            {
                if(squad.Recovering || squad.Status==ScoutStatus.Lost)
                {
                    _deployedVehicle.Damage=100;
                    _deployedVehicle.Outside=false;
                    Note("op.patrolWreck",_patrolTeam.Home,PatrolVehicle,PatrolTeam);
                    _deployedVehicle=null;
                    Crew.PatrolLoss(_patrolTeam,true);
                }
                else _deployedVehicle.Damage=damage;
            }
            if(squad.Status==ScoutStatus.Lost) Crew.PatrolLoss(_patrolTeam,false);
            if(squad.Status is ScoutStatus.Lost or ScoutStatus.Ready) RecoverPatrol();
        }

        internal void RecoverPatrol()
        {
            if(_patrolTeam==null) return;
            if(_deployedVehicle!=null)
            {
                _deployedVehicle.Outside=false;
                if(!_deployedVehicle.Ready) Note("op.patrolRepair",_deployedVehicle.Garage,PatrolVehicle);
            }
            foreach(var member in _patrolTeam.People)
                if(member.Outside) member.Outside=false;
            _patrolTeam.Duty=_patrolTeam.Alive==0 ? OpDuty.Lost :
                _patrolTeam.Ready<2 ? OpDuty.Blocked : OpDuty.Watch;
            if(_patrolTeam.Alive>0) Note("op.patrolHome",_patrolTeam.Home,_patrolTeam.Ready,PatrolTeam);
            _patrolTeam=null;
            _deployedVehicle=null;
        }
    }

    public sealed partial class OperationCrew
    {
        internal bool Away(OpTeam team) => team?.Duty==OpDuty.Sortie;

        internal void PatrolLoss(OpTeam team,bool evacuate)
        {
            var group=team.People.Where(p=>p.Alive && p.Outside).ToArray();
            if(evacuate && group.Length>1)
            {
                Die(group[0],false);
                if(group[1].Health==OpHealth.Fit) Injure(group[1],false);
                // The remaining people are physically on the field until they
                // reach the carrier, even if fewer than two are still fit.
                team.Duty=OpDuty.Sortie;
                return;
            }
            foreach(var person in group) Die(person,false);
        }
    }

    public sealed partial class OperationRun
    {
        public bool CanServicePatrol(int id)
        {
            if(!Player.Tactical || Stage!=OpStage.Map || id<1 || id>Player.PatrolFleet.Count) return false;
            var vehicle=Player.PatrolFleet[id-1];
            if(vehicle.Damage<=0 || vehicle.Outside || vehicle.ServiceCost>Player.PatrolSupplies) return false;
            return Place==OpPlace.Home || !vehicle.Lost && Player.Working(OpRole.Workshop);
        }

        public bool ServicePatrol(int id)
        {
            if(!CanServicePatrol(id)) return false;
            var vehicle=Player.PatrolFleet[id-1];
            Player.PatrolSupplies-=vehicle.ServiceCost;
            Player.Note(vehicle.Lost ? "op.patrolBought" : "op.patrolFixed",vehicle.Garage,id);
            vehicle.Damage=0;
            ServiceDays++;
            Record(13,id);
            return true;
        }
    }
}
