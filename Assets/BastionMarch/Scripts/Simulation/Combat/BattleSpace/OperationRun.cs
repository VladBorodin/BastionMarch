using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum OpPlace { Home, Patrol, Redoubt }
    public enum OpStage { Map, March, Battle, Report, Victory, Defeat }
    public enum OpBlock { Ready, Location, Terrain, Mobility, Fuel, Ended }

    public readonly struct OpPassage
    {
        public readonly OpPlace From, To;
        public readonly ConvoyRoute Terrain;
        public readonly OpBlock Block;
        public readonly int Distance, Cost, Time, Reserve;
        public bool Allowed => Block==OpBlock.Ready;
        internal OpPassage(OpPlace from,OpPlace to,ConvoyRoute terrain,OpBlock block,int distance,
            int cost,int time,int reserve)
        {
            From=from; To=to; Terrain=terrain; Block=block;
            Distance=distance; Cost=cost; Time=time; Reserve=reserve;
        }
    }

    // One playable sortie. No scene owns an inventory. Map costs and combat
    // resolution are committed by separate commands on the same roster.
    public sealed partial class OperationRun
    {
        private readonly OperationHull _patrol;
        private OperationHull _redoubt;
        private readonly List<string> _history=new();
        private int _contacts;
        private OpPlace _departure;
        public OperationHull Player { get; private set; }
        public OpStage Stage { get; private set; }
        public OpPlace Place { get; private set; }
        public int Elapsed { get; private set; }
        public int ServiceDays { get; private set; }
        public int Encounters => _contacts;
        public bool PatrolGone { get; private set; }
        public bool BaseGone { get; private set; }
        public OpPassage Route { get; private set; }
        public OperationEngagement Battle { get; private set; }
        public OpOutcome Result { get; private set; }
        public int Seed { get; }
        public bool Ai { get; private set; }=true;
        public RangeWeather Weather { get; private set; }
        public bool ReadyToSave => !Exercise && (Stage==OpStage.Map || Stage==OpStage.Report ||
            Stage==OpStage.Victory || Stage==OpStage.Defeat || Stage==OpStage.Battle && !Battle.Active);

        public bool IsFront=>Player.IsFront;
        public static OperationRun Front(OpFrame frame,int seed=71)=>new(frame,seed,true);
        public OperationRun(OpFrame frame,int seed=71):this(frame,seed,false) {}
        private OperationRun(OpFrame frame,int seed,bool front,bool detailedMounts=true,OpBlueprint design=null,
            bool tactical=false)
        {
            if(frame<OpFrame.Tracked || frame>OpFrame.Gravity || seed<1)
                throw new ArgumentOutOfRangeException(nameof(frame));
            _patrol=new OperationHull(OpFrame.Walker,front,detailedMounts);
            _redoubt=new OperationHull(OpFrame.Base,front,detailedMounts);
            _original=design;
            Player=tactical ? design.BuildTactical() : design?.Build() ?? new OperationHull(frame,front,detailedMounts);
            if(tactical) StartTactics();
            Seed=seed;
        }

        private static int Length(OpPlace a,OpPlace b,ConvoyRoute terrain)
        {
            if(a==b) return 0;
            if(a!=OpPlace.Home && b!=OpPlace.Home) return 82;
            if(a==OpPlace.Patrol || b==OpPlace.Patrol) return 103;
            // Direct approach bypasses the patrol via a longer paved switchback
            // or an increasingly short and demanding service route.
            return terrain switch
            {
                ConvoyRoute.Quarry=>201,ConvoyRoute.Scree=>169,ConvoyRoute.Rift=>118,_=>295
            };
        }

        private int Cost(int distance,ConvoyRoute road,out int duration)
        {
            return PassageCost(Player,Player.SpeedLimit,distance,road,out duration);
        }

        public OpPassage Survey(OpPlace to,ConvoyRoute road=ConvoyRoute.Road)
        {
            var block=OpBlock.Ready;
            if(Stage!=OpStage.Map) block=OpBlock.Ended;
            else if(to==Place || to<OpPlace.Home || to>OpPlace.Redoubt ||
                to==OpPlace.Patrol && PatrolGone || to==OpPlace.Redoubt && BaseGone ||
                road<ConvoyRoute.Road || road>ConvoyRoute.Rift) block=OpBlock.Location;
            else if(!Player.CanLeave) block=OpBlock.Mobility;
            bool bypass=Place==OpPlace.Home && to==OpPlace.Redoubt ||
                to==OpPlace.Home && Place==OpPlace.Redoubt;
            if(!bypass) road=ConvoyRoute.Road;
            if(block==OpBlock.Ready && ConvoyMobility.Check(Player.Chassis,road,false)!=RouteDenial.None)
                block=OpBlock.Terrain;
            if(road<ConvoyRoute.Road || road>ConvoyRoute.Rift) return new OpPassage(Place,to,road,block,0,0,0,0);
            int length=RoadLength(Place,to,road);
            int cost=Cost(length,road,out int time);
            if(block==OpBlock.Ready && cost>Player.Fuel) block=OpBlock.Fuel;
            int reserve=to==OpPlace.Home ? 0 : ReserveToHome(to);
            return new OpPassage(Place,to,road,block,length,cost,time,reserve);
        }

        public bool Depart(OpPlace to,ConvoyRoute road,bool ai=true,RangeWeather weather=RangeWeather.Calm)
        {
            var route=Survey(to,road);
            if(!route.Allowed || weather<RangeWeather.Calm || weather>RangeWeather.Rain) return false;
            Route=route;
            if(to==OpPlace.Redoubt) _visitedBase=true;
            Weather=weather;
            Ai=ai;
            _departure=Place;
            Player.Travel(route.Cost,route.Time);
            Elapsed+=route.Time;
            Player.Note("depart",-1,route.Cost);
            if(to!=OpPlace.Home) Player.Crew.Deploy();
            Stage=OpStage.March;
            Record(1,(int)to,(int)road,ai ? 1 : 0,(int)weather);
            return true;
        }

        public bool Arrive()
        {
            if(Stage!=OpStage.March) return false;
            Place=Route.To;
            if(Place==OpPlace.Home) Service();
            else
            {
                var enemy=Place==OpPlace.Patrol ? _patrol : _redoubt;
                _contacts++;
                Battle=new OperationEngagement(Player,enemy,Ai,Weather,(ulong)Seed+(uint)_contacts*31UL,Garrison);
                Stage=OpStage.Battle;
                Result=OpOutcome.Fighting;
            }
            Record(2);
            return true;
        }

        public bool Issue(BattleTimeSnapshot time,OpCommand cmd)
        {
            if(cmd.Scan && !Player.Tactical) return false;
            if(cmd.ChargeShieldsFirst && (Player.Design?.Modern!=true || Player.Shields.Count==0)) return false;
            if(Stage!=OpStage.Battle || !Battle.Issue(time,cmd)) return false;
            var record=new List<int>{
                3,cmd.X,cmd.Offset,cmd.Height,cmd.Angle,cmd.Course,cmd.Phases,cmd.Roof ? 1 : 0,
                cmd.Bow ? 1 : 0,cmd.Track ? 1 : 0,cmd.Lead ? 1 : 0,cmd.Withdraw ? 1 : 0,(int)cmd.Scout,
                (int)cmd.Kit,(int)cmd.Shell,(int)cmd.Direct,(int)cmd.Emergency,cmd.Priority};
            if(IsFront)
            {
                int flags=(cmd.Smoke ? 1 : 0) | (cmd.ChargeShieldsFirst ? 2 : 0) | (cmd.Scan ? 4 : 0);
                record.AddRange(new[]{(int)cmd.Fire,flags,cmd.ScoutX});
                foreach(var post in Player.Posts)
                {
                    var q=cmd.GetPost(post.Id);
                    record.AddRange(new[]{(int)q.Mode,(int)q.Weapon,q.X,q.Offset,q.Height,q.Angle,
                        q.Track ? 1 : 0,q.Lead ? 1 : 0});
                }
            }
            Record(record.ToArray());
            return true;
        }

        public bool Assign(int team,OpOrder order,int room=-1)
        {
            if(Stage!=OpStage.Battle || Battle.Active || !Player.Crew.Assign(team,order,room)) return false;
            Record(4,team,(int)order,room);
            return true;
        }

        public bool Interrupt(BattleTimeSnapshot time)
        {
            if(Stage!=OpStage.Battle || !Battle.Interrupt(time)) return false;
            Record(5);
            return true;
        }

        public bool Step(BattleTimeSnapshot time)
        {
            if(Stage!=OpStage.Battle || !Battle.Step(time)) return false;
            Record(6);
            if(Battle.Settled)
            {
                if(Player.Tactical) Battle.RecoverPatrols();
                Result=Battle.Outcome;
                if(Result==OpOutcome.Suppressed || Battle.Decision==OpDecision.Scuttled)
                {
                    if(Place==OpPlace.Patrol) PatrolGone=true;
                    else BaseGone=true;
                }
                Stage=OpStage.Report;
            }
            return true;
        }

        // A routed formation must travel the approach again. No free teleport,
        // campaign resupply or enemy respawn by closing and reopening a report.
        public bool AcceptReport()
        {
            if(Stage!=OpStage.Report) return false;
            Player.PackLifts();
            Stage=OpStage.Map;
            if(Result==OpOutcome.Overrun) Stage=OpStage.Defeat;
            else if(Result==OpOutcome.Retreat)
            {
                int cost=Cost(Route.Distance,Route.Terrain,out int time);
                if(!Player.CanLeave || Player.Fuel<cost) Stage=OpStage.Defeat;
                else
                {
                    Player.Travel(cost,time);
                    Elapsed+=time;
                    Place=_departure;
                    if(Place==OpPlace.Home) Service();
                }
            }
            Battle=null;
            Record(7);
            return true;
        }

        // A stranded vehicle cannot win a return objective by running the tank dry.
        // Confirm the loss only after all admissible roads have been checked.
        public bool Stranded => Stage==OpStage.Map && Place!=OpPlace.Home &&
            !Enumerable.Range(0,4).Any(i=>Survey(OpPlace.Home,(ConvoyRoute)i).Allowed);

        public bool Recover()
        {
            if(!Stranded) return false;
            Stage=OpStage.Defeat;
            Record(8);
            return true;
        }

        public bool Concede()
        {
            if(Stage!=OpStage.Battle || Battle.Active || Battle.Stopped) return false;
            Result=OpOutcome.Overrun;
            Stage=OpStage.Defeat;
            Battle=null;
            Record(9);
            return true;
        }

        private void Service()
        {
            int hours=1+(100-Player.Integrity)/4+(100-Player.Protection)/5+
                Player.Openings*2+Player.Crew.Wounded+Player.Crew.Vacancies;
            ServiceDays+=(hours+23)/24;
            Player.Service();
            Stage=BaseGone ? OpStage.Victory : OpStage.Map;
        }

        private void Record(params int[] values) =>
            _history.Add(string.Join(",",values.Select(x=>x.ToString(CultureInfo.InvariantCulture))));

        // Rehydrate from accepted orders, not a Unity hierarchy. The redundant
        // footer catches truncated records and a different simulation version.
        private const int MaxSaveLength=1000000,MaxRecords=50000;

        // A modern drawing and its commands can coexist with earlier records
        // in one refit history. Bound a record by the drawing grid, then check
        // the exact post count of the hull deployed at that replay step.
        private static int RecordLimit(bool front,bool custom,string line) =>
            custom && (line.StartsWith("10,",StringComparison.Ordinal) || line.StartsWith("14,",StringComparison.Ordinal)) ? 3+OperationDrawing.MaxBytes :
            custom && line.StartsWith("3,",StringComparison.Ordinal) ? 128+24*OpBlueprint.Width*OpBlueprint.Height :
            front ? 256 : 160;

        public bool TrySave(out string data)
        {
            data=null;
            if(!ReadyToSave || _history.Count>MaxRecords) return false;
            string text=Save();
            if(text.Length>MaxSaveLength || _history.Any(line=>line.Length>RecordLimit(IsFront,Player.Design!=null,line)))
                return false;
            data=text;
            return true;
        }

        public string Save()
        {
            if(!ReadyToSave) throw new InvalidOperationException("Not a command boundary.");
            var header=FormattableString.Invariant($"BM{(IsFront ? 2 : 1)},{(int)Player.Frame},{Seed},{_history.Count}");
            // A save is a replay. Retain the collision model of the original
            // campaign, including any orders issued after loading an old file.
            if(Player.Design!=null)
            {
                string start=_original==null ? "-" : OperationDrawing.Write(_original);
                header=FormattableString.Invariant($"BM{(Player.FieldOps ? 5 : Player.Tactical ? 4 : 3)},{(int)Player.Frame},{Seed},{_history.Count},{(_mobilized ? 2 : 1)},{start}");
            }
            else if(Player.DetailedMounts) header+=",1";
            var result=new StringBuilder(header);
            foreach(string record in _history) result.Append('\n').Append(record);
            string body=result.Append('\n').Append(Footer()).ToString();
            return Player.Design==null ? body : body+","+OperationDrawing.Checksum(body.AsSpan());
        }

        private string Footer() => FormattableString.Invariant(
            $"END,{(int)Stage},{(int)Place},{Player.Tick},{Elapsed},{Player.Fuel},{Player.Integrity},{Player.Crew.Dead},{Player.Scars.Count},{_contacts}");

        public static bool TryRestore(string data,out OperationRun restored)
        {
            restored=null;
            if(string.IsNullOrEmpty(data) || data.Length>MaxSaveLength) return false;
            bool fieldOps=data.StartsWith("BM5,",StringComparison.Ordinal);
            bool tactical=fieldOps || data.StartsWith("BM4,",StringComparison.Ordinal);
            bool custom=tactical || data.StartsWith("BM3,",StringComparison.Ordinal);
            string body=data;
            if(custom)
            {
                // Validate header, accepted orders and footer before replay.
                // The D1 check alone covers only the drawing itself.
                int check=data.Length-9;
                if(check<4 || data[check]!=',' ||
                    OperationDrawing.Checksum(data.AsSpan(0,check))!=data.Substring(check+1)) return false;
                body=data.Substring(0,check);
            }
            string[] lines=body.Split('\n');
            bool front=custom || lines[0].StartsWith("BM2,",StringComparison.Ordinal);
            if(lines.Length<2 || lines.Length>MaxRecords+2 ||
                !front && !lines[0].StartsWith("BM1,",StringComparison.Ordinal)) return false;
            static int[] Decode(string s) => s.Split(',').Select(x=>int.Parse(x,NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture)).ToArray();
            try
            {
                if(lines[0].Length>(custom ? OperationDrawing.MaxBytes+64 : 280)) return false;
                string prefix=lines[0].Substring(4);
                OpBlueprint design=null;
                if(custom)
                {
                    int split=prefix.LastIndexOf(',');
                    if(split<0) return false;
                    string encoded=prefix.Substring(split+1);
                    if(encoded!="-" && (!OperationDrawing.Read(encoded,out design) || !design.Review().Valid)) return false;
                    prefix=prefix.Substring(0,split);
                }
                var header=Decode(prefix);
                bool mobilized=tactical && header.Length==4 && header[3]==2;
                bool detailedMounts=front && header.Length==4 && (header[3]==1 || mobilized);
                if(tactical && !mobilized && design==null) return false;
                if((header.Length!=3 && !detailedMounts) || header[2]!=lines.Length-2) return false;
                if(custom && (!detailedMounts || design!=null && design.Frame!=(OpFrame)header[0])) return false;
                if(fieldOps && mobilized) return false;
                var run=new OperationRun((OpFrame)header[0],header[1],front,detailedMounts,design,tactical && !mobilized);
                if(fieldOps) run.StartFieldOps();
                for(int i=1;i<lines.Length-1;i++)
                {
                    string line=lines[i];
                    if(line.Length>RecordLimit(front,custom,line)) return false;
                    if(mobilized && line.StartsWith("14,",StringComparison.Ordinal))
                    {
                        if(run.Player.Tactical || !OperationDrawing.Read(line.Substring(3),out var plan) ||
                            !run.RefitTactical(plan)) return false;
                    }
                    else if(custom && line.StartsWith("10,",StringComparison.Ordinal))
                    {
                        if(!OperationDrawing.Read(line.Substring(3),out var plan) || !run.Refit(plan)) return false;
                    }
                    else if(!run.PlayBack(Decode(line))) return false;
                    if(run._history[i-1]!=line) return false;
                }
                if(!run.ReadyToSave || run.Footer()!=lines[^1] || custom && (run.Player.Design==null || run.Save()!=data)) return false;
                restored=run;
                return true;
            }
            catch(Exception e) when(e is FormatException or OverflowException or ArgumentException or InvalidOperationException)
            { return false; }
        }

        private bool PlayBack(int[] x)
        {
            switch(x[0])
            {
                case 1 when x.Length==5: return Depart((OpPlace)x[1],(ConvoyRoute)x[2],x[3]==1,(RangeWeather)x[4]);
                case 2 when x.Length==1: return Arrive();
                case 3 when x.Length==(IsFront ? 21+8*Player.Posts.Count : 18) && Battle!=null:
                    var order=new OpCommand
                    {
                        X=x[1],Offset=x[2],Height=x[3],Angle=x[4],Course=x[5],Phases=x[6],
                        Roof=x[7]==1,Bow=x[8]==1,Track=x[9]==1,Lead=x[10]==1,Withdraw=x[11]==1,
                        Scout=(ScoutOrder)x[12],Kit=(EngineerMission)x[13],Shell=(RangeWeapon)x[14],
                        Direct=(RangeWeapon)x[15],Emergency=(OpOrder)x[16],Priority=x[17]
                    };
                    if(IsFront)
                    {
                        order.Fire=(OpFire)x[18];
                        if(x[19]<0 || x[19]>(Player.Tactical ? 7 : 3)) return false;
                        order.Smoke=(x[19]&1)!=0;
                        order.Scan=(x[19]&4)!=0;
                        order.ChargeShieldsFirst=(x[19]&2)!=0;
                        order.ScoutX=x[20];
                        order.RestorePosts(Player.Posts.Count,x);
                    }
                    return Issue(Battle.Time,order);
                case 4 when x.Length==4: return Assign(x[1],(OpOrder)x[2],x[3]);
                case 5 when x.Length==1 && Battle!=null: return Interrupt(Battle.Time);
                case 6 when x.Length==1 && Battle!=null: return Step(Battle.Time);
                case 7 when x.Length==1: return AcceptReport();
                case 8 when x.Length==1: return Recover();
                case 9 when x.Length==1: return Concede();
                case 11 when x.Length==3: return LiftOrder(x[1],(OpFreight)x[2]);
                case 12 when Player.Tactical && x.Length==2 && x[1] is 0 or 1: return SetAlarm(x[1]==1);
                case 13 when Player.Tactical && x.Length==2: return ServicePatrol(x[1]);
                case 15 when x.Length==2: return SetGarrison((OpGarrison)x[1]);
                case 16 when Player.Tactical && x.Length==3: return PrioritizeLift(x[1],x[2]);
                default: return false;
            }
        }
    }

    public partial struct OpCommand
    {
        internal void RestorePosts(int count,int[] row)
        {
            _posts=new OpPostOrder[count];
            for(int n=0,i=21;n<count;n++,i+=8)
                _posts[n]=new OpPostOrder
                {
                    Mode=(OpMode)row[i], Weapon=(RangeWeapon)row[i+1], X=row[i+2], Offset=row[i+3],
                    Height=row[i+4], Angle=row[i+5], Track=row[i+6]==1, Lead=row[i+7]==1
                };
        }
    }
}
