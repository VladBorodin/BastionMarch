using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationCrew
    {
        private int _pumpTick=-1;
        private int _coolTick=-1;

        private readonly HashSet<int> _details=new();
        private bool ClaimedByDetail(int roomId) => _hull.Design!=null && _details.Contains(roomId);

        private void ClaimDetail(OpTeam team,int roomId)
        {
            _details.Add(roomId);
            if(_hull.Tactical) team.DetailTarget=roomId;
        }

        // Find an operational service room through the same passages the
        // actual crew can use. The first workshop in the drawing may be lost.
        private OpRoom Nearest(int from,OpRole role,Func<OpRoom,bool> condition=null)
        {
            var seen=new bool[_hull.Rooms.Count];
            var queue=new Queue<int>();
            queue.Enqueue(from);
            seen[from]=true;
            while(queue.Count>0)
            {
                var room=_hull.Rooms[queue.Dequeue()];
                bool available=role==OpRole.Workshop ? room.Hp>0 && room.Fire==0 : room.Active;
                if(room.Role==role && available && room.Smoke<7 &&
                    (condition==null || condition(room))) return room;
                foreach(var next in _hull.Neighbors(room.Id))
                {
                    if(seen[next.Id] || next.Hp<=0 || next.Fire>=4 || next.Smoke>=7) continue;
                    seen[next.Id]=true;
                    queue.Enqueue(next.Id);
                }
            }
            return null;
        }

        private OpRoom Ward(int from) => _hull.Design==null ? _hull.Find(OpRole.Hospital) :
            Nearest(from,OpRole.Hospital) ?? _hull.Find(OpRole.Hospital);

        private OpRoom PumpRoom(int from) => _hull.Design==null ? _hull.Find(OpRole.Pump) :
            Nearest(from,OpRole.Pump,r=>r.Fire==0) ?? _hull.Find(OpRole.Pump);

        // Only a declared, currently open passage admits a team. Air and blast
        // permeability, panel holes and diagonal contacts never create a route.
        private int Route(int from,int to,bool fight=false)=>FirstStep(from,to,fight,out _);

        private int FirstStep(int from,int to,bool fight,out int steps)
        {
            steps=0;
            if (from==to) return from;
            var first=new int[_hull.Rooms.Count];
            Array.Fill(first,-1);
            first[from]=from;
            var queue=new Queue<int>();
            queue.Enqueue(from);
            int remaining=1;
            while (queue.Count>0)
            {
                int at=queue.Dequeue();
                foreach (var room in _hull.Neighbors(at))
                {
                    if (first[room.Id]>=0 || room.Hp<=0) continue;
                    if ((room.Fire>=4 || room.Smoke>=7) && !(fight && room.Id==to)) continue;
                    first[room.Id]=at==from ? room.Id : first[at];
                    if (room.Id==to) { steps++; return first[room.Id]; }
                    queue.Enqueue(room.Id);
                }
                if (--remaining==0) { remaining=queue.Count; steps++; }
            }
            return -1;
        }

        private void Move(OpTeam team,int next,int goal,OpDuty duty,bool byLift=false)
        {
            if (next<0)
            {
                Occupy(team,OpDuty.Blocked,goal);
                return;
            }
            if (_hull.Tactical && !byLift && RequestCrossing(team,next,goal,duty)) return;
            foreach (var member in team.People)
                if (member.Ready && member.Room==team.Room) member.Room=next;
            team.Room=next;
            Occupy(team,duty,goal);
        }

        private void StandBy(OpTeam team)
        {
            var room=_hull.Rooms[team.Room];
            if (room.Hp<=0 || room.Smoke>=7)
            {
                var exit=_hull.Neighbors(room.Id).Where(r=>r.Active && r.Fire==0 && r.Smoke<4)
                    .OrderBy(r=>r.Smoke).ThenBy(r=>r.Id).FirstOrDefault();
                if (exit==null) Occupy(team,OpDuty.Blocked);
                else Move(team,exit.Id,exit.Id,OpDuty.Evacuate);
            }
            else if (team.Morale<=Panic)
            {
                team.Morale=Math.Min(100,team.Morale+8);
                Occupy(team,OpDuty.Recover);
            }
            else if (_hull.Tactical && team.HasKit && Nearest(team.Room,OpRole.Workshop) is { } shop)
            {
                // A cancelled or superseded repair frees the unused kit only
                // when the detail actually brings it back to a working store.
                if (team.Room==shop.Id) _hull.ReturnKit(team);
                else Move(team,Route(team.Room,shop.Id),shop.Id,OpDuty.Move);
            }
            else if (team.Room!=team.Home)
                Move(team,Route(team.Room,team.Home),team.Home,OpDuty.Move);
        }

        private bool Work(OpTeam team,OpDuty duty,int room,int phases,OpScar scar=null,int patient=-1)
        {
            Occupy(team,duty,room);
            if (team.LastWork!=_hull.Tick-1 || team.LastRoom!=room || team.LastDuty!=duty ||
                team.LastScar!=scar || team.Patient!=patient) team.Progress=0;
            team.LastWork=_hull.Tick;
            team.LastRoom=room;
            team.LastDuty=duty;
            team.LastScar=scar;
            team.Patient=patient;
            team.Progress++;
            if (team.Progress<phases) return false;
            team.LastWork=-1;
            return true;
        }

        private void DispatchServices()
        {
            if (_hull.Design==null)
            {
                SendMedic(Team(10));
                SendWorkshop(Team(11));
                return;
            }
            foreach (var team in _teams)
                if (team.Role==OpRole.Hospital) SendMedic(team);
            foreach (var team in _teams)
                if (team.Role==OpRole.Assault && Free(team)) Rescue(team,-1,true);
            foreach (var team in _teams)
                if (team.Role==OpRole.Workshop || team.Role==OpRole.Engineers) SendWorkshop(team);
        }

        private void SendMedic(OpTeam medic)
        {
            if (Free(medic) && (_hull.Emergency!=OpOrder.Rescue || !Rescue(medic,_hull.Priority)))
                Rescue(medic,-1);
        }

        private void SendWorkshop(OpTeam detail)
        {
            if (!Free(detail)) return;
            var order=_hull.Emergency;
            if (order is OpOrder.Repair or OpOrder.Seal or OpOrder.Rescue)
                Dispatch(detail,order,_hull.Priority);
            if (Free(detail)) Dispatch(detail,OpOrder.Repair,-1);
            if (Free(detail)) Dispatch(detail,OpOrder.Seal,-1);
            if (_hull.Alarm && !Free(detail)) detail.Responding=true;
        }

        private bool Suitable(OpRoom room,OpOrder order) => order switch
        {
            OpOrder.Cool=>room.Fire>0 || room.Role is OpRole.Magazine or OpRole.Pump,
            OpOrder.Seal=>room.Hp>0 && _hull.Seals>0 && Hole(room)!=null,
            OpOrder.Rescue=>_people.Any(p=>p.Room==room.Id && NeedsHelp(p)),
            OpOrder.Repair=>room.Hp>0 && _hull.Kits>0 && (room.Hp<RepairLimit(room) ||
                External(room) is >0 and <75),
            _=>false
        };

        private bool Dispatch(OpTeam team,OpOrder order,int priority)
        {
            if (priority>=0 && !team.Ordered && ClaimedByDetail(priority)) return false;
            if (priority>=0 && (priority>=_hull.Rooms.Count || !Suitable(_hull.Rooms[priority],order)))
            {
                if (team.Ordered)
                {
                    team.Order=OpOrder.Auto;
                    team.Priority=-1;
                }
                return false;
            }
            if (order==OpOrder.Rescue) return Rescue(team,priority);
            if (order==OpOrder.Cool)
            {
                var room=priority<0 ? PumpRoom(team.Room) : _hull.Rooms[priority];
                if (_hull.Tactical && room.Fire>0 &&
                    (room.Role!=OpRole.Magazine || _hull.ShellsAt(room.Id)==0))
                    return ApproachFire(team,room);
                if (room.Role==OpRole.Magazine) room=PumpRoom(team.Room);
                if (team.Room!=room.Id) Move(team,Route(team.Room,room.Id,true),room.Id,OpDuty.Move);
                else if (room.Role==OpRole.Pump)
                {
                    SupplyCoolant(team,priority);
                    if (_hull.Tactical && Free(team))
                    {
                        SupportFire(team,priority);
                        if (Free(team)) Occupy(team,OpDuty.Watch,room.Id);
                    }
                }
                else Fight(team,room,team.Role==OpRole.Pump ? 2 : 1);
                return true;
            }

            var target=priority>=0 ? _hull.Rooms[priority] :
                _hull.Rooms.Where(r=>Suitable(r,order) && !ClaimedByDetail(r.Id)).OrderBy(Risk)
                    .ThenBy(r=>r.Hp).ThenBy(r=>r.Id)
                    .FirstOrDefault(r=>Route(team.Room,r.Id,true)>=0);
            if (target==null) return false;
            if (_hull.Design!=null && !team.Ordered && Route(team.Room,target.Id,true)<0) return false;
            if (_hull.Tactical && target.Fire>0)
            {
                ClaimDetail(team,target.Id);
                return ApproachFire(team,target);
            }
            if (_hull.Design!=null && order==OpOrder.Repair && !team.HasKit && target.Fire==0)
            {
                var shop=Nearest(team.Room,OpRole.Workshop,r=>_hull.KitsAt(r.Id)>0);
                if (shop==null)
                {
                    if (!team.Ordered) return false;
                    Occupy(team,OpDuty.Blocked,target.Id);
                    return true;
                }
                if (team.Room!=shop.Id)
                {
                    ClaimDetail(team,target.Id);
                    Move(team,Route(team.Room,shop.Id),shop.Id,OpDuty.Move);
                    return true;
                }
                if (!_hull.IssueKit(team)) return false;
            }
            if (_hull.Design!=null) ClaimDetail(team,target.Id);
            if (team.Room!=target.Id)
                Move(team,Route(team.Room,target.Id,true),target.Id,OpDuty.Move);
            else if (target.Fire>0) Fight(team,target,1);
            else if (order==OpOrder.Seal) Seal(team,target);
            else Repair(team,target);
            return true;
        }

        private static int Risk(OpRoom room)
        {
            if (room.Role is OpRole.Generator or OpRole.Command or OpRole.Helm) return 0;
            if (room.Role is OpRole.Engine or OpRole.Hospital or OpRole.Pump or OpRole.Vent) return 1;
            if (room.Role is OpRole.Magazine or OpRole.Radio or OpRole.Gun or OpRole.Turret) return 2;
            return 3;
        }

        private OpScar Hole(OpRoom room) =>
            _hull.Scars.FirstOrDefault(s=>s.RoomId==room.Id && s.External && s.Open);

        private void Seal(OpTeam team,OpRoom room)
        {
            var hole=Hole(room);
            if (hole==null || _hull.Seals==0 ||
                !Work(team,OpDuty.Seal,room.Id,team.Role is OpRole.Workshop or OpRole.Engineers ? 2 : 3,hole)) return;
            hole.Seal=20;
            _hull.Seals--;
            Award(team,OpService.Seal,2);
            _hull.Note("crewSeal",room.Id,_hull.Seals,team.Number);
        }

        private int External(OpRoom room) => room.Role switch
        {
            OpRole.Turret or OpRole.Gun=>_hull.Posts.First(p=>p.RoomId==room.Id).Hp,
            OpRole.Engine=>_hull.DriveHp,
            _=>0
        };

        private static int RepairLimit(OpRoom room) => room.MaxHp*3/4;

        private void Repair(OpTeam team,OpRoom room)
        {
            if (!Work(team,OpDuty.Repair,room.Id,team.Role is OpRole.Workshop or OpRole.Engineers ? 2 : 3)) return;
            bool inner=room.Hp<RepairLimit(room);
            int before=inner ? room.Hp : External(room);
            int restored=Math.Min(30,(inner ? RepairLimit(room) : 75)-before);
            if (before<=0 || restored<=0 || _hull.Kits<=0) return;
            if (inner) room.Hp+=restored;
            else if (room.Role is OpRole.Turret or OpRole.Gun)
                _hull.Posts.First(p=>p.RoomId==room.Id).Hp+=restored;
            else if (room.Role==OpRole.Engine) _hull.DriveHp+=restored;
            else return;
            _hull.Kits--;
            team.HasKit=false;
            Award(team,OpService.Repair,2);
            _hull.Note("crewPatch",room.Id,restored,team.Number);
        }

        private void CoolMagazine()
        {
            if (_hull.Tactical)
            {
                if (_hull.Fuse>0)
                    foreach (var operatorTeam in _teams)
                        if (OnPumpDuty(operatorTeam)) SupplyCoolant(operatorTeam,_hull.Priority);
                if (_hull.Design==null && _coolTick!=_hull.Tick) _hull.Cooling=0;
                return;
            }
            var pump=PumpTeam();
            if (_hull.Emergency==OpOrder.Cool && _hull.Fuse>0 && Free(pump) && pump.Room==pump.Home)
                SupplyCoolant(pump,_hull.Priority);
            if (_hull.Design==null && _coolTick!=_hull.Tick) _hull.Cooling=0;
        }

        private OpTeam PumpTeam()
        {
            if (_hull.Design==null) return Team(13);
            return _teams.FirstOrDefault(t=>t.Role==OpRole.Pump && t.Room==t.Home &&
                t.Ready>=2 && t.Carrying<0 && !t.Ordered && PumpOnline(t));
        }

        private bool PumpOnline(OpTeam team)
        {
            var pump=_hull.Design==null ? _hull.Find(OpRole.Pump) : _hull.Rooms[team.Room];
            return (_hull.Tactical ? !_usedPumps.Contains(team.Room) : _pumpTick!=_hull.Tick) &&
                _hull.Powered && pump.Active && pump.Fire==0;
        }

        private void LeaveMagazine()
        {
            // A final successful cooling watch cancels evacuation. Otherwise
            // the nearest bulkhead may mitigate the impending blast, but
            // crossing it grants no immunity to the people now behind it.
            if (_hull.Fuse!=1 || _hull.Shells==0) return;
            foreach(var depot in _hull.Rooms)
                if(depot.Role==OpRole.Magazine && _hull.FuseAt(depot.Id)==1) LeaveDepot(depot);
        }

        private void LeaveDepot(OpRoom depot)
        {
            var refuge=_hull.Neighbors(depot.Id).Where(r=>r.Active && r.Fire==0 && r.Smoke<4 &&
                    _hull.FuseAt(r.Id)==0)
                .OrderBy(r=>r.Smoke).ThenByDescending(r=>r.Hp).ThenBy(r=>r.Id).FirstOrDefault();
            if (refuge==null) return;
            foreach (var team in _teams)
                if (team.Room==depot.Id && Free(team))
                    Move(team,refuge.Id,refuge.Id,OpDuty.Evacuate);
        }

        private void SupplyCoolant(OpTeam team,int priority)
        {
            var magazine=_hull.UrgentMagazine(priority,true);
            if (magazine==null || _hull.Fuse<=0 || _hull.ShellsAt(magazine.Id)<=0 ||
                magazine.Hp<=0 || !PumpOnline(team)) return;
            // A dedicated line links the pump and the magazine. The operator
            // has to reach the pump, not enter a room full of burning shells.
            if (_hull.Tactical) _usedPumps.Add(team.Room);
            else _pumpTick=_hull.Tick;
            _hull.Cooling=_hull.Design==null ? (_coolTick==_hull.Tick-1 ? _hull.Cooling+1 : 1) :
                _hull.Pump(magazine);
            _coolTick=_hull.Tick;
            Occupy(team,OpDuty.Cool,magazine.Id);
            _hull.Note("crewPump",magazine.Id,_hull.Cooling,team.Number);
            if (_hull.Cooling<2) return;
            if (_hull.Design==null) _hull.Fuse=0;
            magazine.Fire=0;
            magazine.Heat=Math.Max(0,magazine.Heat-50);
            Award(team,OpService.Magazine,4);
            _hull.Note("crewCooled",magazine.Id,_hull.ShellsAt(magazine.Id),team.Number);
        }

        // A pre-suppression query. An intense fire inhibits normal work, but
        // its on-site crew can still contain it with the single powered hose.
        public bool CanContain(int roomId)
        {
            if (roomId<0 || roomId>=_hull.Rooms.Count || _hull.Rooms[roomId].Fire<=0) return false;
            if (_hull.Tactical) return CoveredByHoses(roomId);
            var pump=PumpTeam();
            if (pump==null || pump.Ordered || pump.Room!=pump.Home || pump.Ready<2 ||
                pump.Carrying>=0 || !PumpOnline(pump)) return false;
            if (_hull.Fuse>0 && (_hull.Emergency==OpOrder.Cool || _teams.Any(t=>
                t.Order==OpOrder.Cool && t.Room==pump.Home && t.Ready>=2))) return false;
            return _teams.Any(t=>t.Room==roomId && t.Ready>=2 && t.Carrying<0 && !t.Ordered) &&
                HoseTarget(pump)?.Id==roomId;
        }

        private OpRoom HoseTarget(OpTeam pump) =>
            _hull.Rooms.Where(r=>r.Fire>FireFloor(r) && r.Hp>0)
                .OrderByDescending(r=>r.Fire).ThenBy(r=>r.Id)
                .FirstOrDefault(r=>Route(pump.Room,r.Id,true)>=0);

        private void ProtectRooms()
        {
            if (_hull.Tactical)
            {
                if (!_hull.Rooms.Any(r=>r.Fire>0)) return;
                foreach (var operatorTeam in _teams)
                    if (OnPumpDuty(operatorTeam)) SupportFire(operatorTeam,_hull.Priority);
                foreach (var localTeam in _teams)
                {
                    var room=_hull.Rooms[localTeam.Room];
                    if (Free(localTeam) && room.Fire>FireFloor(room) && room.Hp>0) Fight(localTeam,room,1);
                }
                return;
            }
            var pump=PumpTeam();
            var fire=Free(pump) && pump.Room==pump.Home && PumpOnline(pump) ? HoseTarget(pump) : null;
            foreach (var team in _teams)
            {
                var local=_hull.Rooms[team.Room];
                if (Free(team) && local.Fire>0 && local.Hp>0) Fight(team,local,1);
            }
            if (fire==null || fire.Fire<=FireFloor(fire) || !Free(pump)) return;
            _pumpTick=_hull.Tick;
            Fight(pump,fire,2);
        }

        private int FireFloor(OpRoom room) => room.Role==OpRole.Magazine && _hull.ShellsAt(room.Id)>0 ? 1 : 0;

        private void Fight(OpTeam team,OpRoom fire,int strength)
        {
            Occupy(team,OpDuty.FightFire,fire.Id);
            int reduction=Math.Min(strength,fire.Fire-FireFloor(fire));
            if (reduction<=0) return;
            fire.Fire-=reduction;
            fire.Heat=Math.Max(0,fire.Heat-5*reduction);
            if (fire.Fire==0) Award(team,OpService.Extinguish,1);
            _hull.Note("crewFight",fire.Id,reduction,team.Number);
        }
    }
}
