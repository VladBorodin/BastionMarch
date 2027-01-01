using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    // Heat and life signs belong to this particular pulse. Referencing an
    // old plan later never re-reads the enemy's crew, position or injuries.
    public sealed class OpSurvey
    {
        public int Grade { get; }
        public int Turn { get; }
        public int Phase { get; }
        public BattleIntelStructurePlan Plan { get; }
        public IReadOnlyList<GridPosition> LifeSigns { get; }

        internal OpSurvey(OperationHull target,int grade,int turn,int phase)
        {
            Grade=grade;
            Turn=turn;
            Phase=phase;
            var footprints=new List<BattleIntelModuleFootprint>();
            var empty=new List<GridPosition>();
            var outside=new List<GridPosition>();
            var heat=new List<GridPosition>();
            var occupied=new bool[target.Rooms.Count];
            if(grade>=3)
                foreach(var person in target.Crew.People)
                    if(person.Alive && !person.Outside && person.Room>=0) occupied[person.Room]=true;
            var mask=new bool[target.Columns,target.Decks];
            foreach(var room in target.Rooms)
            {
                if(grade==1 && room.Role is not (OpRole.Generator or OpRole.Engine or OpRole.Battery or
                    OpRole.Shield or OpRole.Scanner or OpRole.Radar or OpRole.Gun or OpRole.Turret)) continue;
                for(int y=room.Y;y<room.Y+room.Height;y++)
                for(int x=room.X;x<room.X+room.Width;x++)
                {
                    mask[x,y]=true;
                    if(room.Role==OpRole.Hull) empty.Add(new GridPosition(x,y));
                }
                var origin=new GridPosition(room.X,room.Y);
                if(occupied[room.Id]) heat.Add(origin);
                if(room.Role!=OpRole.Hull)
                    footprints.Add(new BattleIntelModuleFootprint(origin,new GridSize(room.Width,room.Height),
                        room.Role.ToString()));
            }
            if(grade>=2)
                for(int y=0;y<target.Decks;y++)
                for(int x=0;x<target.Columns;x++)
                    if(!mask[x,y]) outside.Add(new GridPosition(x,y));
            Plan=new BattleIntelStructurePlan(target.Columns,target.Decks,3,2,new BattlePosition(0,0),
                footprints,empty,outside);
            LifeSigns=heat.AsReadOnly();
        }
    }

    internal readonly struct OpSensors
    {
        internal readonly bool Tactical, Radar, Pulse, Echo, Specialist;
        internal readonly OpSurvey Survey;

        internal OpSensors(bool radar,bool pulse,bool echo,bool specialist,OpSurvey survey)
        {
            Tactical=true;
            Radar=radar;
            Pulse=pulse;
            Echo=echo;
            Specialist=specialist;
            Survey=survey;
        }

        // Patrol optics depend on the job and team, not the hull's antenna.
        internal decimal PatrolSight(EngineerMission mission) => mission switch
        {
            EngineerMission.Scout => Specialist ? 1040m : 925m,
            EngineerMission.Foot => 710m,
            EngineerMission.Carrier => 795m,
            _ => 815m
        };

        internal static double Eye(EngineerMission mission) => mission==EngineerMission.Foot ? 2 : 3;
    }

    public sealed partial class OperationHull
    {
        public const int RadarRange=3000;
        public const int SurveyRange=1200;
        public const int InterceptRange=4200;
        private bool _deepScan;
        public int ScanLeft { get; private set; }
        public int ScanCooldown { get; private set; }
        public bool RadarOnline => Tactical && AllCircuits && Working(OpRole.Radar);
        public bool ScannerOnline => RadarOnline && Working(OpRole.Scanner);
        public int ScanPhases => (ScanLeft>0 ? _deepScan : ScannerOnline) ? 4 : 3;
        public int ScanDraw => (ScanLeft>0 ? _deepScan : ScannerOnline) ? 12 : 6;
        public bool CanScan => ScanLeft==0 && ScanCooldown==0 && RadarOnline && Working(OpRole.Battery) &&
            Charge>=ScanDraw;

        internal void StowRadar()
        {
            ScanLeft=ScanCooldown=0;
            _deepScan=false;
        }

        // Consume power only after confirmed movement, gunnery and damage.
        // Overdraw or loss of the crew breaks an unfinished cycle.
        internal OpSensors ResolveScan(bool request,bool stopped,OperationHull target,decimal distance,
            RangeIntelView previous,int turn,int phase,RangeWeather weather)
        {
            if(ScanCooldown>0) ScanCooldown--;
            if(request && !stopped && CanScan)
            {
                _deepScan=ScannerOnline;
                ScanLeft=ScanPhases;
                Note("op.pulseStart",-1,ScanLeft);
            }
            bool pulse=false,echo=false;
            OpSurvey survey=null;
            if(ScanLeft>0)
            {
                if(stopped || !RadarOnline || _deepScan && !ScannerOnline ||
                    !Working(OpRole.Battery) || Charge<ScanDraw)
                {
                    ScanLeft=0;
                    ScanCooldown=3;
                    if(!stopped) Note("op.pulseFail");
                }
                else
                {
                    Charge-=ScanDraw;
                    if(--ScanLeft==0)
                    {
                        pulse=true;
                        ScanCooldown=_deepScan ? 16 : 12;
                        echo=distance<=(weather==RangeWeather.Rain ? RadarRange*.8m : RadarRange);
                        if(_deepScan && distance<=SurveyRange)
                        {
                            int grade=Math.Min(3,(previous.Survey?.Grade ?? 0)+1);
                            survey=new OpSurvey(target,grade,turn,phase);
                            Note("op.pulsePlan",-1,grade);
                        }
                        else Note(echo ? "op.pulseEcho" : "op.pulseEmpty");
                    }
                }
            }
            return new OpSensors(RadarOnline,pulse,echo,SpecialistScout,survey);
        }
    }
}
