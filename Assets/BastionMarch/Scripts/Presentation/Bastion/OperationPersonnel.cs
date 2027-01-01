using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk : RangeInstruments
    {
        private enum StaffTab { File, Memorial, Log }
        private const int TeamRows=20, MemberRows=4, ServiceRows=8, MemorialRows=12, JournalRows=13;
        private const int SheetColor=0x202d2f, LineColor=0x455353;
        private readonly Text[] _teamCount=new Text[TeamRows],_memberHealth=new Text[MemberRows],
            _dates=new Text[ServiceRows],_entries=new Text[ServiceRows],_details=new Text[ServiceRows],
            _logTimes=new Text[JournalRows],_logTeams=new Text[JournalRows];
        private readonly Image[] _teamState=new Image[TeamRows],_logBar=new Image[JournalRows];
        private readonly Dictionary<string,Text> _staffPages=new();
        private readonly List<int> _destinations=new();
        private readonly List<OpEvent> _records=new();
        private RectTransform _fileBody,_memorialBody,_logBody,_serviceBody;
        private Text _staffSummary,_teamsHeader,_readyHeader,_teamHeading,_legend,_teamLine,
            _teamInfo,_dutyLine,_namesHeader,_detailTitle,_detailState,_personTag,_personPlace,
            _personStats,_urgent,_historyTitle,_dispatchTitle,_dispatchHint,_dispatchNow,_destination,
            _memorialTitle,_memorialEmpty,_logHeading,_logEmpty;
        private StaffTab _staffTab;
        private int _teamPage,_memberPage,_servicePage,_lossPage,_journalPage,
            _staffTeam,_staffMember,_staffDestination=-1;
        private bool _crewOnly;
        private OpOrder? _receipt;
        private bool _refused;
        private OperationHull _staffHull;
        private OpTeam SelectedTeam => _staffHull.Crew.Team(_staffTeam);
        private static string CrewName(OpPerson p) =>
            BastionTexts.CurrentLanguageCode=="ru" ? p.Name : p.NameEn;

        private void BuildPersonnel(RectTransform page)
        {
            // Modal sheet. Its unoccupied surface also intercepts map and gun controls.
            Block(page,"Roster backing",0,0,1600,808,Ink).raycastTarget=true;
            Block(page,"Header rule",24,65,1552,2,LineColor);
            Block(page,"Register edge",24,65,154,2,Brass);
            Add(page,"opPersonnelFile",24,12,174,42,()=>OpenStaffTab(StaffTab.File));
            Add(page,"opPersonnelMemorial",206,12,173,42,()=>OpenStaffTab(StaffTab.Memorial));
            Add(page,"opPersonnelLog",387,12,147,42,()=>OpenStaffTab(StaffTab.Log));
            _staffSummary=Label(page,"Roster totals",550,12,845,42,19,Letter,true,TextAnchor.MiddleCenter);
            Add(page,"staffAlarm",1152,12,250,42,ToggleAlarm);
            Add(page,"opPersonnelClose",1412,12,164,42,()=>_game.ClosePanel());

            RectTransform Body(string name) => Slot(page,name,0,0,1600,808);
            _fileBody=Body("Team directory");
            _serviceBody=Body("Individual service record");
            _memorialBody=Body("Roll of honour");
            _logBody=Body("Sortie log");
            BuildDirectory();
            BuildServiceRecord();
            BuildMemorialAndLog();
        }

        private void BuildDirectory()
        {
            var t=_fileBody;
            Block(t,"Team register",24,80,366,704,SheetColor);
            _teamsHeader=Label(t,"Teams",38,86,232,34,19,Brass,true);
            _readyHeader=Label(t,"Fit",270,86,105,34,17,Muted,true,TextAnchor.MiddleRight);
            for (int i=0;i<TeamRows;i++)
            {
                int row=i, y=124+30*i;
                var parent=StaffRow(t,"opTeam"+i,36,y,342,28,66,()=>ChangeTeam(row));
                _teamState[i]=Block(parent,"Status",0,0,4,28,Mint);
                _teamCount[i]=Label(parent,"Available",271,0,61,28,16,Letter,true,TextAnchor.MiddleRight);
            }
            StaffPager(t,"Teams",36,738,342,delta=>
            {
                _teamPage+=delta;
                ChangeTeam(0);
            });

            Block(t,"Duty board",402,80,448,704,SheetColor);
            _teamHeading=Label(t,"Team",420,88,250,34,23,Letter,true);
            _legend=Label(t,"Distinction",662,88,172,34,17,Brass,true,TextAnchor.MiddleRight);
            _teamLine=Label(t,"Service",420,127,411,26,17,Letter);
            _teamInfo=Label(t,"Complement",420,155,411,26,17,Letter);
            _dutyLine=Label(t,"Current post",420,184,411,31,18,Mint,true);
            Block(t,"Personnel rule",420,222,412,1,LineColor);
            _namesHeader=Label(t,"Members",420,225,412,31,17,Brass,true);
            for (int i=0;i<MemberRows;i++)
            {
                int row=i;
                var item=StaffRow(t,"opMember"+i,418,258+38*i,415,34,175,()=>ChangePerson(row));
                _memberHealth[i]=Label(item,"Condition",235,0,170,34,16,Letter,true,TextAnchor.MiddleRight);
            }
            StaffPager(t,"Members",418,414,415,delta=>
            {
                _memberPage+=delta;
                ChangePerson(0);
            });
            Block(t,"Order rule",420,463,412,1,LineColor);
            _dispatchTitle=Label(t,"Orders",420,471,412,30,18,Brass,true);
            _dispatchNow=Label(t,"Active order",420,501,412,29,17,Letter);
            Add(t,"opTargetPrev",418,535,44,36,()=>ChangeDestination(-1));
            _destination=Label(t,"Selected room",466,535,318,36,17,Letter,true,TextAnchor.MiddleCenter);
            Add(t,"opTargetNext",789,535,44,36,()=>ChangeDestination(1));
            for (int i=1;i<=4;i++)
            {
                var order=(OpOrder)i;
                Add(t,"opTask"+order,418+211*((i-1)%2),582+46*((i-1)/2),204,39,()=>GiveTask(order));
            }
            Add(t,"opTaskAuto",418,674,415,39,()=>GiveTask(OpOrder.Auto));
            _dispatchHint=Label(t,"Order status",418,718,415,58,17,Muted,false,TextAnchor.MiddleCenter);
        }

        private void BuildServiceRecord()
        {
            var t=_serviceBody;
            Block(t,"Personnel record",862,80,714,704,SheetColor);
            Block(t,"File edge",862,80,5,205,Brass);
            _detailTitle=Label(t,"Name",886,94,435,48,31,Letter,true);
            _detailState=Label(t,"Condition",1321,94,230,48,21,Mint,true,TextAnchor.MiddleRight);
            _personTag=Label(t,"Identification",887,150,664,30,18,Muted);
            _personPlace=Label(t,"Station",887,183,664,29,18,Letter);
            _personStats=Label(t,"Service totals",887,215,664,29,18,Letter);
            _urgent=Label(t,"Assistance",887,247,664,29,18,Fault,true);
            Block(t,"Service rule",886,285,666,1,LineColor);
            _historyTitle=Label(t,"Record title",887,292,662,32,19,Brass,true);
            for (int i=0;i<ServiceRows;i++)
            {
                int y=330+49*i;
                Block(t,"Record line",885,y+47,666,1,0x354548);
                _dates[i]=Label(t,"When",887,y,178,46,16,Muted);
                _entries[i]=Label(t,"Entry",1074,y,474,23,17,Letter,true);
                _details[i]=Label(t,"Where and who",1074,y+22,474,22,15,Muted);
            }
            StaffPager(t,"Service",886,738,666,delta=>_servicePage+=delta);
        }

        private void BuildMemorialAndLog()
        {
            var t=_memorialBody;
            Block(t,"Memorial",24,80,826,704,SheetColor);
            _memorialTitle=Label(t,"Memorial heading",43,94,780,36,22,Brass,true);
            _memorialEmpty=Label(t,"No losses",44,350,783,80,24,Mint,true,TextAnchor.MiddleCenter);
            for (int i=0;i<MemorialRows;i++)
            {
                int row=i;
                StaffRow(t,"opFallen"+i,42,143+48*i,790,42,10,()=>ChangeFallen(row));
            }
            StaffPager(t,"Memorial",42,738,790,delta=>
            {
                _lossPage+=delta;
                ChangeFallen(0);
            });

            t=_logBody;
            Block(t,"Campaign journal",24,80,1552,704,SheetColor);
            _logHeading=Label(t,"Journal heading",44,90,790,40,22,Brass,true);
            Add(t,"opLogAll",1118,92,198,38,()=>FilterLog(false));
            Add(t,"opLogCrew",1322,92,231,38,()=>FilterLog(true));
            _logEmpty=Label(t,"No entries",100,360,1400,65,22,Muted,true,TextAnchor.MiddleCenter);
            for (int i=0;i<JournalRows;i++)
            {
                int row=i, y=149+i*44;
                _logBar[i]=Block(t,"Event",44,y,4,38,Muted);
                _logTimes[i]=Label(t,"Time",65,y,134,38,17,Muted,true);
                _logTeams[i]=Label(t,"Team",205,y,153,38,16,Mint,true);
                StaffRow(t,"opEntry"+i,368,y,1185,38,8,()=>InspectEvent(row));
            }
            StaffPager(t,"Journal",44,738,1509,delta=>_journalPage+=delta);
        }

        private Transform StaffRow(Transform parent,string key,int x,int y,int width,int height,int tail,Action act)
        {
            Add(parent,key,x,y,width,height,act);
            var (button,label)=_buttons[key];
            label.alignment=TextAnchor.MiddleLeft;
            label.rectTransform.anchoredPosition=new Vector2(12,0);
            label.rectTransform.sizeDelta=new Vector2(width-tail-12,height);
            return button.transform;
        }

        private void StaffPager(Transform t,string name,int x,int y,int width,Action<int> change)
        {
            void Page(int delta)
            {
                change(delta);
                UpdatePersonnel(false);
            }
            Add(t,"opPrev"+name,x,y,64,33,()=>Page(-1));
            _staffPages[name]=Label(t,name+" page",x+69,y,width-138,33,16,Muted,true,TextAnchor.MiddleCenter);
            Add(t,"opNext"+name,x+width-64,y,64,33,()=>Page(1));
        }

        private void ShowStaffPager(string name,int current,int count,int size)
        {
            int pages=Math.Max(1,(count+size-1)/size);
            Key("opPrev"+name,"<",Face,current>0);
            Key("opNext"+name,">",Face,current+1<pages);
            _staffPages[name].text=T("peoplePage",current+1,pages);
        }

        private void UpdatePersonnel(bool reset)
        {
            if (Run==null || !_game.Personnel) return;
            if (reset || _staffHull!=Run.Player)
            {
                _staffHull=Run.Player;
                _staffTab=StaffTab.File;
                _teamPage=_lossPage=_journalPage=0;
                _crewOnly=false;
                SelectTeam(_staffHull.Crew.Teams[0]);
            }

            var crew=_staffHull.Crew;
            bool files=_staffTab==StaffTab.File, memorial=_staffTab==StaffTab.Memorial;
            Key("opPersonnelFile",T("peopleFile"),files ? Mint : Face);
            Key("opPersonnelMemorial",T("peopleDead"),memorial ? Mint : Face);
            Key("opPersonnelLog",T("peopleLog"),_staffTab==StaffTab.Log ? Mint : Face);
            Key("opPersonnelClose",T("peopleClose"),Brass);
            AlarmButton("staffAlarm");
            _staffSummary.rectTransform.sizeDelta=new Vector2(_staffHull.Tactical && Run.Stage==OpStage.Battle ? 590 : 845,42);
            _staffSummary.text=T("peopleSummary",crew.Alive-crew.Wounded,crew.Wounded,crew.Dead,crew.Sorties);
            _fileBody.gameObject.SetActive(files);
            _memorialBody.gameObject.SetActive(memorial);
            _logBody.gameObject.SetActive(_staffTab==StaffTab.Log);
            _serviceBody.gameObject.SetActive(files || memorial && crew.Dead>0);
            if (files) ShowStaffDirectory();
            else if (memorial) ShowMemorial();
            else ShowJournal();
            if (_serviceBody.gameObject.activeSelf) ShowService(crew.Person(_staffMember));
        }

        private void OpenStaffTab(StaffTab tab)
        {
            if (_staffTab==tab) return;
            _staffTab=tab;
            if (tab==StaffTab.Memorial && _staffHull.Crew.Dead>0)
                SelectFallen(0);
            else if (tab==StaffTab.File) SelectTeam(SelectedTeam);
            UpdatePersonnel(false);
        }

        private void SelectTeam(OpTeam team)
        {
            _staffTeam=team.Number;
            _memberPage=_servicePage=0;
            _staffMember=team.People[0].Id;
            _staffDestination=team.Priority;
            _receipt=null;
            _refused=false;
        }

        private void ChangeTeam(int row)
        {
            SelectTeam(_staffHull.Crew.Teams[_teamPage*TeamRows+row]);
            UpdatePersonnel(false);
        }

        private void ChangePerson(int row)
        {
            _servicePage=0;
            _staffMember=SelectedTeam.People[_memberPage*MemberRows+row].Id;
            UpdatePersonnel(false);
        }

        private void SelectFallen(int row)
        {
            var names=_staffHull.Crew.Memorial;
            _staffMember=names[names.Count-1-_lossPage*MemorialRows-row].Id;
            _servicePage=0;
        }

        private void ChangeFallen(int row)
        {
            SelectFallen(row);
            UpdatePersonnel(false);
        }

        private static int HealthInk(OpHealth health) => health switch
        {
            OpHealth.Fit=>Mint, OpHealth.Dead or OpHealth.Severe=>Fault, _=>Brass
        };

        private string StaffRoom(int id)
        {
            if (id<0 || id>=_staffHull.Rooms.Count) return T("peopleAutomatic");
            return Room(_staffHull.Rooms[id])+"  #"+id;
        }

        private void ShowStaffDirectory()
        {
            _teamsHeader.text=T("peopleRoster");
            _readyHeader.text=T("peopleReady");
            var list=_staffHull.Crew.Teams;
            for (int i=0;i<TeamRows;i++)
            {
                string key="opTeam"+i;
                int index=_teamPage*TeamRows+i;
                _buttons[key].button.gameObject.SetActive(index<list.Count);
                if (index>=list.Count) continue;
                var row=list[index];
                bool chosen=row.Number==_staffTeam;
                Key(key,row.Number.ToString("D2")+"    "+Room(_staffHull.Rooms[row.Home])+
                    (row.Legendary ? "  *" : ""),chosen ? Mint : Face);
                int ready=row.Ready;
                _teamCount[i].text=ready+" / "+row.Capacity;
                _teamCount[i].color=ShowcaseBatch.Paint(chosen ? Ink : ready<2 ? Fault : Letter);
                _teamState[i].color=ShowcaseBatch.Paint(ready<2 ? Fault : row.Responding ? Brass :
                    row.Ordered || row.Legendary ? Brass : ready<row.Capacity ? Muted : Mint);
            }
            ShowStaffPager("Teams",_teamPage,list.Count,TeamRows);
            var team=SelectedTeam;
            _teamHeading.text=T("peopleTeam",team.Number);
            _legend.text=team.Legendary ? T("peopleLegend") : "";
            _teamLine.text=T("peopleTeamLine",team.Sorties,team.Merits,team.Losses);
            _teamInfo.text=T("peopleTeamInfo",team.Morale,team.Wounds,team.Alive);
            string destination=team.Target>=0 && team.Target!=team.Room ? "  >  "+StaffRoom(team.Target) : "";
            _dutyLine.text=T("duty"+team.Duty)+"   /   "+StaffRoom(team.Room)+destination;
            if(team.Duty==OpDuty.Sortie) _dutyLine.text=T("crewAway");
            else if(team.QueuePosition>0) _dutyLine.text=T("queueNo",team.QueuePosition)+"   /   "+StaffRoom(team.Room);
            else if(team.InTransit) _dutyLine.text=(team.LadderSide.HasValue ? T("ladderStep",team.TransitStep) :
                T("passageStep",team.TransitStep,team.TransitLength))+"   >   "+StaffRoom(team.TransitTo);
            else if(_staffHull.Lifts.Any(l=>l.ShuttleTeam==team.Number && !l.Calling))
                _dutyLine.text=T("liftShuttle",team.Number)+"   /   "+StaffRoom(team.Room);
            _dutyLine.color=ShowcaseBatch.Paint(team.Duty is OpDuty.Blocked or OpDuty.Lost ? Fault : Mint);
            _namesHeader.text=T("peopleList");
            for (int i=0;i<MemberRows;i++)
            {
                string key="opMember"+i;
                int index=_memberPage*MemberRows+i;
                _buttons[key].button.gameObject.SetActive(index<team.People.Count);
                if (index>=team.People.Count) continue;
                var person=team.People[index];
                bool selected=person.Id==_staffMember;
                Key(key,CrewName(person),selected ? Mint : Face);
                _memberHealth[i].text=T("health"+person.Health);
                _memberHealth[i].color=ShowcaseBatch.Paint(selected ? Ink : HealthInk(person.Health));
            }
            ShowStaffPager("Members",_memberPage,team.People.Count,MemberRows);
            ShowTeamOrders(team);
        }

        private string LastStation(OpPerson person)
        {
            var role=person.History.Count>0 ? person.History[^1].PreviousRoom : null;
            return role.HasValue ? T("yardFormer",T("room"+role.Value)) : StaffRoom(person.Room);
        }

        private void ShowService(OpPerson person)
        {
            _detailTitle.text=CrewName(person);
            _detailState.text=T("health"+person.Health);
            _detailState.color=ShowcaseBatch.Paint(HealthInk(person.Health));
            _personTag.text=T("peopleTag",person.Id,person.Team,person.Joined);
            _personPlace.text=person.Alive ? person.Outside ? T("crewAway") : T("peoplePlace",StaffRoom(person.Room)) :
                T("peopleDeath",LastStation(person),person.DeathSortie,person.DeathTick);
            _personStats.text=T("peopleStats",person.Sorties,person.Merits,person.Wounds,person.Saved);
            _urgent.text=person.Deadline>=0 ? T("peopleCritical",person.Deadline) : "";
            _historyTitle.text=T("peopleRecord");
            var history=person.History;
            for (int i=0;i<ServiceRows;i++)
            {
                int index=history.Count-1-_servicePage*ServiceRows-i;
                if (index<0)
                {
                    _dates[i].text=_entries[i].text=_details[i].text="";
                    continue;
                }
                var e=history[index];
                _dates[i].text=T("peopleDate",e.Sortie,e.Tick);
                _entries[i].text=T("record"+e.Service)+(e.Merits>0 ? "   +"+e.Merits : "");
                _entries[i].color=ShowcaseBatch.Paint(e.Service is OpService.Severe or OpService.Bled or
                    OpService.Killed ? Fault : e.Merits>0 ? Mint : Letter);
                var other=_staffHull.Crew.Person(e.OtherPerson);
                _details[i].text=(e.PreviousRoom.HasValue ? T("yardFormer",T("room"+e.PreviousRoom.Value)) :
                    StaffRoom(e.Room))+(other==null ? "" : "   /   "+CrewName(other));
            }
            ShowStaffPager("Service",_servicePage,history.Count,ServiceRows);
        }

        private void ShowTeamOrders(OpTeam team)
        {
            bool planning=_game.Planning && Run.Battle!=null && !Run.Battle.Active;
            _dispatchTitle.text=T("peopleOrders");
            string active=team.Ordered ? T("people"+team.Order) : T(team.Responding ? "crewReserve" : "peopleHome");
            if (team.Priority>=0) active+="   /   "+StaffRoom(team.Priority);
            _dispatchNow.text=T("peopleOrderInfo",active);
            _destinations.Clear();
            _destinations.Add(-1);
            var crew=_staffHull.Crew;
            foreach (var room in _staffHull.Rooms)
            {
                if (room.Id==team.Priority || crew.CanAssign(team.Number,OpOrder.Cool,room.Id) ||
                    crew.CanAssign(team.Number,OpOrder.Repair,room.Id) ||
                    crew.CanAssign(team.Number,OpOrder.Rescue,room.Id) ||
                    crew.CanAssign(team.Number,OpOrder.Seal,room.Id)) _destinations.Add(room.Id);
            }
            if (!_destinations.Contains(_staffDestination)) _staffDestination=-1;
            _destination.text=T("peopleDestination",StaffRoom(_staffDestination));
            Key("opTargetPrev","<",Face,planning && _destinations.Count>1);
            Key("opTargetNext",">",Face,planning && _destinations.Count>1);
            for (int i=0;i<=4;i++)
            {
                var order=(OpOrder)i;
                int goal=order==OpOrder.Auto ? -1 : _staffDestination;
                bool selected=order!=OpOrder.Auto && team.Order==order && team.Priority==goal;
                Key("opTask"+order,T("people"+order),selected ? Mint : Face,
                    planning && (selected || crew.CanAssign(team.Number,order,goal)));
            }
            _dispatchHint.text=!planning ? T("peopleOrderGate") : _refused ? T("peopleOrderRefused") :
                _receipt.HasValue ? T("peopleOrderDone",T("people"+_receipt.Value)) : T("peopleOrderHint");
            _dispatchHint.color=ShowcaseBatch.Paint(!planning ? Muted : _refused ? Fault : _receipt.HasValue ? Mint : Brass);
        }

        private void ChangeDestination(int delta)
        {
            _receipt=null;
            _refused=false;
            int index=(_destinations.IndexOf(_staffDestination)+delta+_destinations.Count)%_destinations.Count;
            _staffDestination=_destinations[index];
            UpdatePersonnel(false);
        }

        private void GiveTask(OpOrder order)
        {
            if (!_game.Planning || !_game.Personnel || Run.Battle.Active) return;
            int room=order==OpOrder.Auto ? -1 : _staffDestination;
            if (SelectedTeam.Order==order && SelectedTeam.Priority==room) return;
            _refused=!Run.Assign(_staffTeam,order,room);
            _receipt=_refused ? null : order;
            UpdatePersonnel(false);
        }

        private void ShowMemorial()
        {
            var fallen=_staffHull.Crew.Memorial;
            _memorialTitle.text=T("peopleDead")+"   /   "+fallen.Count;
            _memorialEmpty.text=fallen.Count==0 ? T("peopleNoLosses") : "";
            for (int i=0;i<MemorialRows;i++)
            {
                string key="opFallen"+i;
                int index=fallen.Count-1-_lossPage*MemorialRows-i;
                _buttons[key].button.gameObject.SetActive(index>=0);
                if (index<0) continue;
                var person=fallen[index];
                string description=CrewName(person)+"   /   "+T("peopleTeam",person.Team)+"   /   "+
                    T("peopleDate",person.DeathSortie,person.DeathTick)+"   /   "+LastStation(person);
                Key(key,description,person.Id==_staffMember ? Brass : Face);
            }
            ShowStaffPager("Memorial",_lossPage,fallen.Count,MemorialRows);
        }

        private void FilterLog(bool crewOnly)
        {
            _crewOnly=crewOnly;
            _journalPage=0;
            UpdatePersonnel(false);
        }

        private void ShowJournal()
        {
            _records.Clear();
            for (int i=_staffHull.Events.Count-1;i>=0;i--)
            {
                var e=_staffHull.Events[i];
                if (!_crewOnly || e.Code.StartsWith("crew",StringComparison.Ordinal)) _records.Add(e);
            }
            _logHeading.text=T("peopleLog")+"   /   "+_records.Count;
            _logEmpty.text=_records.Count==0 ? T("peopleNoEvents") : "";
            Key("opLogCrew",T("peopleOnly"),_crewOnly ? Mint : Face);
            Key("opLogAll",T("peopleAll"),_crewOnly ? Face : Mint);
            for (int i=0;i<JournalRows;i++)
            {
                string key="opEntry"+i;
                int index=_journalPage*JournalRows+i;
                bool present=index<_records.Count;
                _buttons[key].button.gameObject.SetActive(present);
                _logBar[i].gameObject.SetActive(present);
                if (!present)
                {
                    _logTimes[i].text=_logTeams[i].text="";
                    continue;
                }
                var e=_records[index];
                _logTimes[i].text=T("peopleTick",e.Tick);
                _logTeams[i].text=FromPost(e) ? T("postNo",e.Team) : e.Team>0 ? T("peopleTeam",e.Team) : "";
                int color=e.Code is "crewKilled" or "crewSevere" or "crewBled" or "blast" ? Fault :
                    e.Team>0 ? Mint : Brass;
                _logBar[i].color=ShowcaseBatch.Paint(color);
                string entry=Event(_staffHull,e);
                Key(key,e.Archived ? T("yardFormer",entry) : entry,Face,
                    !e.Archived && !FromPost(e) && e.Team>0 && _staffHull.Crew.Team(e.Team)!=null);
            }
            ShowStaffPager("Journal",_journalPage,_records.Count,JournalRows);
        }

        private void InspectEvent(int row)
        {
            var e=_records[_journalPage*JournalRows+row];
            var crew=_staffHull.Crew;
            var person=e.Code is "crewLight" or "crewSevere" or "crewKilled" or "crewBled" or
                "crewAid" or "crewEvac" or "crewSaved" ? crew.Person(e.Value) : null;
            var team=crew.Team(person?.Team ?? e.Team);
            if (team==null) return;
            _staffTab=StaffTab.File;
            _teamPage=crew.Teams.TakeWhile(t=>t!=team).Count()/TeamRows;
            SelectTeam(team);
            if (person!=null)
            {
                _memberPage=team.People.TakeWhile(p=>p!=person).Count()/MemberRows;
                _staffMember=person.Id;
            }
            UpdatePersonnel(false);
        }
    }
}
