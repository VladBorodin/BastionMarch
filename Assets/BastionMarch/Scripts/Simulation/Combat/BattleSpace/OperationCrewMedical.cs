using System;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationCrew
    {
        public const int AidWindow=8;

        // Damage is already the actual loss of structural HP after protection.
        // Allocate one local outcome, not a copy of it to each visiting team.
        internal void ReportHit(OpRoom room,int amount)
        {
            if (room==null || room.Id<0 || room.Id>=_hull.Rooms.Count ||
                !ReferenceEquals(_hull.Rooms[room.Id],room))
                throw new ArgumentException("Foreign compartment.",nameof(room));
            if (amount<=0) return;
            if (!_deployed) Deploy();
            foreach (var team in _teams)
                if (team.Room==room.Id && team.LastWork>=0)
                {
                    team.Progress=0;
                    team.LastWork=-1;
                }
            if (amount<12 && room.Hp>0) return;
            var present=_people.Where(p=>p.Alive && !p.Outside && p.Room==room.Id)
                .OrderByDescending(p=>p.Ready).ThenBy(p=>p.Id).Take(2).ToArray();
            if (present.Length==0) return;

            if (amount>=70 || room.Hp<=0)
            {
                Die(present[0],false);
                if (present.Length>1 && amount>=32) Injure(present[1],true);
            }
            else Injure(present[0],amount>=32);
        }

        private void Exposure()
        {
            foreach (var person in _people)
            {
                if (!person.Alive || person.Outside || person.Room<0) continue;
                var room=_hull.Rooms[person.Room];
                int exposure=room.Smoke+Math.Max(0,room.Fire-2);
                person.Exposure=exposure>0 ? person.Exposure+exposure : Math.Max(0,person.Exposure-4);
            }
            // One environmental casualty per room per watch. All occupants
            // accumulate exposure, including passing teams and carried patients.
            foreach (var group in _people.Where(p=>p.Alive && !p.Outside && p.Room>=0 && p.Exposure>=16).GroupBy(p=>p.Room))
            {
                var exposed=group.OrderByDescending(p=>p.Exposure).ThenBy(p=>p.Id).First();
                Injure(exposed,_hull.Rooms[group.Key].Fire>=5);
            }
        }

        private void Injure(OpPerson person,bool severe)
        {
            if (!person.Alive) return;
            if (person.Health==OpHealth.Severe)
            {
                if (severe) Die(person,false);
                return;
            }
            severe|=person.Health!=OpHealth.Fit;
            if (person.Health is OpHealth.Fit or OpHealth.Patient) person.Wounds++;
            if (person.Health==OpHealth.Stable) ReleaseStretcher(person.Id);
            person.Health=severe ? OpHealth.Severe : OpHealth.Light;
            person.Exposure=0;
            person.Deadline=severe ? _hull.Tick+AidWindow : -1;
            person.Record(severe ? OpService.Severe : OpService.Light,Sorties,_hull.Tick);
            var team=Team(person.Team);
            team.Morale=Math.Max(0,team.Morale-(severe ? 14 : 6));
            _hull.Note(severe ? "crewSevere" : "crewLight",person.Room,person.Id,team.Number);
        }

        private void ReleaseStretcher(int patient)
        {
            foreach (var team in _teams)
            {
                if (team.Carrying==patient) team.Carrying=-1;
                if (team.Patient==patient) team.Patient=-1;
            }
        }

        private void Die(OpPerson person,bool untreated)
        {
            if (!person.Alive) return;
            ReleaseStretcher(person.Id);
            person.Health=OpHealth.Dead;
            person.DeathTick=_hull.Tick;
            person.DeathSortie=Sorties;
            person.Deadline=-1;
            person.Record(untreated ? OpService.Bled : OpService.Killed,Sorties,_hull.Tick);
            _memorial.Add(person);
            var team=Team(person.Team);
            team.Morale=Math.Max(0,team.Morale-24);
            if (team.Ready<2 && !(_hull.Tactical && Away(team)))
            {
                team.Carrying=team.Patient=-1;
                team.Duty=team.Alive==0 ? OpDuty.Lost : OpDuty.Blocked;
            }
            _hull.Note(untreated ? "crewBled" : "crewKilled",person.Room,person.Id,team.Number);
        }

        private static bool NeedsHelp(OpPerson person) =>
            person.Health is OpHealth.Severe or OpHealth.Stable;

        private bool Rescue(OpTeam team,int priority,bool stabilizedOnly=false)
        {
            OpPerson chosen=null;
            int next=-1;
            foreach (var candidate in _people.Where(p=>NeedsHelp(p) && (!_hull.Tactical || !p.Outside) && !_claimed.Contains(p.Id) &&
                         (!stabilizedOnly || p.Health==OpHealth.Stable) &&
                         (priority<0 || priority==p.Room))
                     .OrderBy(p=>p.Health==OpHealth.Severe ? p.Deadline : int.MaxValue)
                     .ThenBy(p=>p.Id))
            {
                int step=Route(team.Room,candidate.Room);
                if (step<0) continue;
                chosen=candidate;
                next=step;
                break;
            }
            if (chosen==null) return false;
            _claimed.Add(chosen.Id);
            if (team.Room!=chosen.Room)
            {
                Move(team,next,chosen.Room,OpDuty.Move);
                return true;
            }
            if (chosen.Health==OpHealth.Severe)
            {
                if (!Work(team,OpDuty.Aid,team.Room,team.Role==OpRole.Hospital ? 1 : 2,patient:chosen.Id))
                    return true;
                chosen.Health=OpHealth.Stable;
                chosen.Deadline=-1;
                var helper=Award(team,OpService.Rescue,3,chosen);
                chosen.Record(OpService.Stabilized,Sorties,_hull.Tick,other:helper.Id);
                _hull.Note("crewAid",team.Room,chosen.Id,team.Number);
            }
            else Occupy(team,OpDuty.Carry,team.Room);
            team.Carrying=chosen.Id;
            return true;
        }

        private void Transport(OpTeam team)
        {
            var patient=Person(team.Carrying);
            if (patient==null || patient.Health!=OpHealth.Stable || patient.Room!=team.Room)
            {
                team.Carrying=-1;
                return;
            }
            _claimed.Add(patient.Id);
            var ward=Ward(team.Room);
            int next=Route(team.Room,ward.Id);
            if (next<0 || !ward.Active)
            {
                Occupy(team,OpDuty.Blocked,ward.Id);
                return;
            }
            if (team.Room!=ward.Id)
            {
                Move(team,next,ward.Id,OpDuty.Carry);
                patient.Room=team.Room;
                if (patient.Room==ward.Id) _hull.Note("crewEvac",ward.Id,patient.Id,team.Number);
                return;
            }

            Occupy(team,OpDuty.Treat,ward.Id);
            patient.Health=OpHealth.Patient;
            patient.Exposure=0;
            team.Carrying=team.Patient=-1;
            Rescued++;
            var helper=Award(team,OpService.Admitted,2,patient);
            patient.Record(OpService.Admitted,Sorties,_hull.Tick,other:helper.Id);
            _hull.Note("crewSaved",ward.Id,patient.Id,team.Number);
        }
    }
}
