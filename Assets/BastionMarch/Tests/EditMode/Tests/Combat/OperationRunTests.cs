using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationRunTests
    {
        private static OperationRun Start(OpPlace place=OpPlace.Patrol,bool ai=false,
            OpFrame frame=OpFrame.Tracked,RangeWeather weather=RangeWeather.Calm)
        {
            var run=new OperationRun(frame);
            var road=ConvoyMobility.Limit(run.Player.Chassis);
            Assert.That(run.Depart(place,road,ai,weather),Is.True);
            Assert.That(run.Arrive(),Is.True);
            Assert.That(run.Stage,Is.EqualTo(OpStage.Battle));
            return run;
        }

        private static OpCommand Order(int count=12,bool fire=true,ScoutOrder scout=ScoutOrder.Keep,
            int course=0,bool retreat=false)
        {
            var cmd=OpCommand.Initial;
            cmd.X=2190;
            cmd.Phases=count;
            cmd.Roof=cmd.Bow=fire;
            cmd.Scout=scout;
            cmd.Course=course;
            cmd.Withdraw=retreat;
            return cmd;
        }

        private static void Execute(OperationRun run,OpCommand cmd,Action afterStep=null)
        {
            var b=run.Battle;
            Assert.That(run.Issue(b.Time,cmd),Is.True);
            int start=b.Tick;
            while (b.Active)
            {
                Assert.That(b.Tick-start,Is.LessThan(cmd.Phases));
                Assert.That(run.Step(b.Time),Is.True);
                afterStep?.Invoke();
            }
            Assert.That(b.Tick,Is.GreaterThan(start));
        }

        private static void Suppress(OperationRun run)
        {
            for (int n=0;n<20 && run.Stage==OpStage.Battle;n++)
            {
                var order=Order(scout:n==0 ? ScoutOrder.Send : ScoutOrder.Keep);
                if (run.Place==OpPlace.Redoubt) order.X=2490;
                order.Emergency=run.Player.Fuse>0 ? OpOrder.Cool : OpOrder.Seal;
                Execute(run,order);
            }
            Assert.That(run.Stage,Is.EqualTo(OpStage.Report));
            Assert.That(run.Result,Is.EqualTo(OpOutcome.Suppressed));
            Assert.That(run.Battle.Settled,Is.True);
            Assert.That(run.Player.Safe,Is.True);
        }

        private static OperationRun Restore(OperationRun run)
        {
            string saved=run.Save();
            Assert.That(OperationRun.TryRestore(saved,out var copy),Is.True);
            Assert.That(copy.Save(),Is.EqualTo(saved));
            var a=run.Player;
            var b=copy.Player;
            Assert.That(b,Is.Not.SameAs(a));
            Assert.That(b.Events,Is.EqualTo(a.Events));
            Assert.That(b.Panels.Select(p=>(p.Hp,p.Heat)),Is.EqualTo(a.Panels.Select(p=>(p.Hp,p.Heat))));
            Assert.That(b.Walls.Select(w=>(w.Hp,w.Closed)),Is.EqualTo(a.Walls.Select(w=>(w.Hp,w.Closed))));
            Assert.That(b.Rooms.Select(r=>(r.Hp,r.Heat,r.Smoke,r.Fire)),
                Is.EqualTo(a.Rooms.Select(r=>(r.Hp,r.Heat,r.Smoke,r.Fire))));
            Assert.That(b.Scars.Select(s=>(s.Mark,s.Point,s.Direction,s.Size,s.Seal,s.Heat)),
                Is.EqualTo(a.Scars.Select(s=>(s.Mark,s.Point,s.Direction,s.Size,s.Seal,s.Heat))));
            Assert.That(b.Crew.People.Select(p=>(p.Id,p.Room,p.Health,p.Merits,p.Wounds)),
                Is.EqualTo(a.Crew.People.Select(p=>(p.Id,p.Room,p.Health,p.Merits,p.Wounds))));
            Assert.That(b.Crew.Memorial.Select(p=>p.Id),Is.EqualTo(a.Crew.Memorial.Select(p=>p.Id)));
            return copy;
        }

        [Test]
        public void RelievePersonalOrdersBeforeDeclaringAHealthyVehicleStranded()
        {
            var run=Start();
            var engines=run.Player.Crew.Teams.Where(t=>t.Role==OpRole.Engine).ToArray();
            Assert.That(engines.Length,Is.EqualTo(4));
            foreach(var team in engines)
                Assert.That(run.Assign(team.Number,OpOrder.Repair),Is.True);
            Assert.That(run.Assign(2,OpOrder.Repair),Is.True);
            Assert.That(run.Player.CanLeave,Is.False);
            Suppress(run);
            Assert.That(engines.All(t=>!t.Ordered && t.Room==t.Home),Is.True);
            Assert.That(run.Player.SpeedLimit,Is.EqualTo(run.Player.Cruise).Within(.0001));
            var copy=Restore(run);
            Assert.That(copy.AcceptReport(),Is.True);
            Assert.That(copy.Stranded,Is.False);
            Assert.That(copy.Survey(OpPlace.Home).Allowed,Is.True);
            Assert.That(copy.Depart(OpPlace.Home,ConvoyRoute.Road) && copy.Arrive(),Is.True);
        }

        [Test]
        public void LostOpticsCannotConfirmAHitOrItsTimingAtTheBoundary()
        {
            var run=Start();
            var b=run.Battle;
            for(int n=0;n<19;n++)
                Execute(run,Order(1,scout:n==0 ? ScoutOrder.Send : ScoutOrder.Keep));
            Assert.That(b.Intel.Visual,Is.True);
            int awards=run.Player.Crew.Team(9).Merits;
            Execute(run,Order(1,scout:ScoutOrder.Recall));
            Assert.That(b.Intel.Visual,Is.False);
            Assert.That(b.Observed,Is.Null);
            Assert.That(b.EnemyReveal,Is.Zero);
            Assert.That(b.Flights.Any(f=>f.Hit || !f.Friendly),Is.False);
            Assert.That(run.Player.Events.Any(e=>e.Tick==run.Player.Tick &&
                (e.Code=="hit" || e.Code=="miss")),Is.False);
            Assert.That(run.Player.Crew.Team(9).Merits,Is.EqualTo(awards));
        }

        [TestCase(OpPlace.Patrol)]
        [TestCase(OpPlace.Redoubt)]
        public void CompleteBothAiEncountersWithoutRefillingInEitherOrder(OpPlace first)
        {
            var run=new OperationRun(OpFrame.Tracked);
            foreach(var place in new[]{first,first==OpPlace.Patrol ? OpPlace.Redoubt : OpPlace.Patrol})
            {
                Assert.That(run.Depart(place,ConvoyRoute.Quarry) && run.Arrive(),Is.True);
                var cmd=Order(8,scout:ScoutOrder.Send);
                cmd.X=place==OpPlace.Patrol ? 2280 : 2500;
                cmd.Height=place==OpPlace.Patrol ? 10 : 6;
                for(int n=0;n<28 && run.Stage==OpStage.Battle;n++)
                {
                    Execute(run,cmd);
                    cmd.Scout=ScoutOrder.Keep;
                    cmd.X=Math.Clamp((int)Math.Round(run.Battle.Marker),0,3600);
                }
                Assert.That(run.Stage,Is.EqualTo(OpStage.Report));
                Assert.That(run.Result,Is.EqualTo(OpOutcome.Suppressed));
                int supply=run.Player.Roof.Loaded+run.Player.Shells;
                Assert.That(run.AcceptReport(),Is.True);
                run=Restore(run);
                Assert.That(run.Player.Roof.Loaded+run.Player.Shells,Is.EqualTo(supply));
                Assert.That(run.ServiceDays,Is.Zero);
            }
            Assert.That(run.PatrolGone && run.BaseGone,Is.True);
            Assert.That(run.Depart(OpPlace.Home,ConvoyRoute.Road) && run.Arrive(),Is.True);
            Assert.That(run.Stage,Is.EqualTo(OpStage.Victory));
        }

        [TestCase(OpFrame.Tracked,ConvoyRoute.Quarry,201)]
        [TestCase(OpFrame.Walker,ConvoyRoute.Scree,169)]
        [TestCase(OpFrame.Wheeled,ConvoyRoute.Road,295)]
        [TestCase(OpFrame.Gravity,ConvoyRoute.Rift,118)]
        public void RouteSurveyChargesOnlyOnDepartureAndKeepsBattleTimeSeparate(
            OpFrame frame,ConvoyRoute limit,int distance)
        {
            var run=new OperationRun(frame);
            var h=run.Player;
            Assert.That(h.ArmorKg,Is.GreaterThan(0));
            Assert.That(h.MassKg,Is.InRange(h.ArmorKg,h.CapacityKg));
            Assert.That(h.Demand,Is.LessThanOrEqualTo(h.Generation));
            Assert.That(run.Survey(OpPlace.Home).Block,Is.EqualTo(OpBlock.Location));
            Assert.That(run.Survey(OpPlace.Patrol,limit).Terrain,Is.EqualTo(ConvoyRoute.Road));
            string before=run.Save();
            foreach (ConvoyRoute road in Enum.GetValues(typeof(ConvoyRoute)))
            {
                var route=run.Survey(OpPlace.Redoubt,road);
                if (road<=limit) Assert.That(route.Allowed,Is.True);
                else
                {
                    Assert.That(route.Block,Is.EqualTo(OpBlock.Terrain));
                    Assert.That(run.Depart(OpPlace.Redoubt,road),Is.False);
                }
            }
            Assert.That(run.Save(),Is.EqualTo(before));
            var chosen=run.Survey(OpPlace.Redoubt,limit);
            Assert.That(chosen.Distance,Is.EqualTo(distance));
            Assert.That(chosen.Reserve,Is.EqualTo(chosen.Cost));
            Assert.That(chosen.Cost,Is.GreaterThan(0));
            Assert.That(run.Depart(OpPlace.Redoubt,limit,true,RangeWeather.Rain),Is.True);
            Assert.That(run.Stage,Is.EqualTo(OpStage.March));
            Assert.That(run.Depart(OpPlace.Redoubt,limit),Is.False);
            Assert.That(run.Survey(OpPlace.Patrol).Block,Is.EqualTo(OpBlock.Ended));
            Assert.That(run.Elapsed,Is.EqualTo(chosen.Time));
            Assert.That(h.Fuel,Is.EqualTo(h.FuelLimit-chosen.Cost));
            Assert.That(h.Tick,Is.Zero);
            Assert.That(run.Battle,Is.Null);
            Assert.Throws<InvalidOperationException>(()=>run.Save());
            Assert.That(run.Arrive(),Is.True);
            Assert.That(run.Arrive(),Is.False);
            Assert.That(run.Encounters,Is.EqualTo(1));
            Assert.That(run.Battle.Own,Is.SameAs(h));
            Assert.That(run.Battle.Weather,Is.EqualTo(RangeWeather.Rain));
            Assert.That(h.Crew.Sorties,Is.EqualTo(1));
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        public void DefeatTheFortifiedBaseWithAiAndBringTheCrewHome(OpFrame frame)
        {
            var run=Start(OpPlace.Redoubt,true,frame);
            var approach=run.Route;
            var h=run.Player;
            Assert.That(run.Battle.Ai,Is.True);
            int deployed=h.Crew.Alive;
            Suppress(run);
            Assert.That(h.Crew.Alive+h.Crew.Dead,Is.EqualTo(deployed));
            Assert.That(h.Roof.Fired,Is.GreaterThan(0));
            Assert.That(h.Scars,Is.Not.Empty);
            Assert.That(h.Events.Any(e=>e.Code=="fix"),Is.True);
            Assert.That(run.BaseGone,Is.True);
            Assert.That(run.PatrolGone,Is.False);
            Assert.That(run.Depart(OpPlace.Home,approach.Terrain),Is.False);
            Assert.That(run.AcceptReport(),Is.True);
            Assert.That(run.AcceptReport(),Is.False);
            Assert.That(run.Stage,Is.EqualTo(OpStage.Map));
            Assert.That(run.Recover(),Is.False);
            var back=run.Survey(OpPlace.Home,approach.Terrain);
            int scars=h.Scars.Count,shots=h.Roof.Fired;
            Assert.That(run.Depart(OpPlace.Home,approach.Terrain),Is.True);
            Assert.That(run.Arrive(),Is.True);
            Assert.That(run.Elapsed,Is.EqualTo(approach.Time+back.Time));
            Assert.That(run.Place,Is.EqualTo(OpPlace.Home));
            Assert.That(run.Stage,Is.EqualTo(OpStage.Victory));
            Assert.That(run.ServiceDays,Is.GreaterThan(0));
            Assert.That(h.Integrity,Is.EqualTo(100));
            Assert.That(h.Protection,Is.EqualTo(100));
            Assert.That(h.Openings,Is.Zero);
            Assert.That(h.Scars.Count,Is.EqualTo(scars));
            Assert.That(h.Scars.All(s=>s.Heat==0),Is.True);
            Assert.That(h.Fuel,Is.EqualTo(h.FuelLimit));
            Assert.That(h.Shells,Is.EqualTo(h.ShellLimit));
            Assert.That(h.Crew.Vacancies,Is.Zero);
            Assert.That(h.Roof.Fired,Is.EqualTo(shots));
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road),Is.False);
            Assert.That(Restore(run).Stage,Is.EqualTo(OpStage.Victory));
        }

        [Test]
        public void BadOrdersAndTheWrongClockCannotAdvanceOrOverwriteAPlayerTurn()
        {
            var run=Start();
            var b=run.Battle;
            string initial=run.Save();
            var cmd=Order();
            cmd.Phases=13;
            Assert.That(run.Issue(b.Time,cmd),Is.False);
            cmd.Phases=0;
            Assert.That(run.Issue(b.Time,cmd),Is.False);
            cmd=Order();
            cmd.Angle=43;
            Assert.That(run.Issue(b.Time,cmd),Is.False);
            cmd=Order();
            cmd.Direct=RangeWeapon.Piercing;
            Assert.That(run.Issue(b.Time,cmd),Is.False);
            cmd=Order(scout:ScoutOrder.Recall);
            Assert.That(run.Issue(b.Time,cmd),Is.False);
            Assert.That(run.Step(b.Time),Is.False);
            Assert.That(run.Interrupt(b.Time),Is.False);
            Assert.That(run.Save(),Is.EqualTo(initial));

            cmd=Order(2,false,course:1);
            Assert.That(run.Issue(b.Time,cmd),Is.True);
            var token=b.Time;
            Assert.That(run.ReadyToSave,Is.False);
            Assert.Throws<InvalidOperationException>(()=>run.Save());
            Assert.That(run.Issue(token,cmd),Is.False);
            Assert.That(run.Concede(),Is.False);
            var other=Start();
            Assert.That(other.Issue(other.Battle.Time,cmd),Is.True);
            Assert.That(run.Step(other.Battle.Time),Is.False);
            Assert.That(run.Step(token),Is.True);
            int fuel=run.Player.Fuel;
            Assert.That(run.Step(token),Is.False);
            Assert.That(run.Interrupt(token),Is.False);
            Assert.That(run.Player.Fuel,Is.EqualTo(fuel));
            Assert.That(b.Tick,Is.EqualTo(1));
            Assert.That(b.CanInterrupt,Is.False);
            Assert.That(run.Step(b.Time),Is.True);
            Assert.That(b.Active,Is.False);
            Assert.That(b.Time.ResolvedActionPhaseCount,Is.EqualTo(2));
            Execute(run,Order(1,false));
            Assert.That(b.Tick,Is.EqualTo(3));
            Assert.That(b.Turn,Is.EqualTo(2));
            Assert.That(b.Phase,Is.EqualTo(1));
        }

        [Test]
        public void InterruptionConsumesOneReactionPhaseAndRetainsManualAssignmentsInReplay()
        {
            var run=Start();
            var b=run.Battle;
            int team=run.Player.Crew.Teams.First(t=>t.Ready>=2).Number;
            Assert.That(run.Assign(team,OpOrder.Repair),Is.True);
            Assert.That(run.Assign(team,OpOrder.Repair),Is.False);
            Assert.That(Restore(run).Player.Crew.Team(team).Order,Is.EqualTo(OpOrder.Repair));
            Assert.That(run.Assign(team,OpOrder.Auto),Is.True);
            Assert.That(run.Issue(b.Time,Order(12,false,course:1)),Is.True);
            Assert.That(run.Assign(team,OpOrder.Seal),Is.False);
            Assert.That(run.Step(b.Time),Is.True);
            double x=b.X;
            Assert.That(run.Interrupt(b.Time),Is.True);
            Assert.That(b.Interrupting,Is.True);
            Assert.That(run.Interrupt(b.Time),Is.False);
            Assert.That(run.Step(b.Time),Is.True);
            Assert.That(b.X,Is.GreaterThan(x));
            Assert.That(b.Active,Is.False);
            Assert.That(b.Interrupting,Is.False);
            Assert.That(b.Time.ResolvedActionPhaseCount,Is.EqualTo(2));
            Assert.That(Restore(run).Battle.X,Is.EqualTo(b.X));
        }

        [Test]
        public void BlindFireShowsOnlyOwnNominalTrajectoryAndAwardsNoUnobservedHit()
        {
            var run=Start();
            var b=run.Battle;
            var cmd=Order();
            Assert.That(b.Preview(cmd,false).Valid,Is.True);
            Assert.That(b.Preview(cmd,true).Valid,Is.False);
            Execute(run,cmd,()=>
            {
                Assert.That(b.Observed,Is.Null);
                Assert.That(b.SeenX,Is.Null);
                Assert.That(b.VisiblePose.HasValue,Is.False);
                Assert.That(b.Intel.Visual,Is.False);
                Assert.That(b.EnemyReveal,Is.Zero);
                Assert.That(b.Flights.All(f=>f.Friendly && !f.Hit && f.Reflection.Length==0),Is.True);
                foreach (var f in b.Flights)
                    Assert.That(f.Until,Is.EqualTo(Math.Min(f.Age+1,f.Path.Duration)).Within(1e-8));
            });
            Assert.That(run.Player.Roof.Fired,Is.GreaterThan(0));
            Assert.That(run.Player.Bow.Fired,Is.Zero);
            Assert.That(run.Player.Events.Any(e=>e.Code=="hit" || e.Code=="miss"),Is.False);
            Assert.That(run.Player.Crew.Teams.Sum(t=>t.Merits),Is.Zero);
        }

        [Test]
        public void BothMountsCanFireInOnePhaseAndReloadIndependentlyAfterContact()
        {
            var run=Start();
            var b=run.Battle;
            var h=run.Player;
            Execute(run,Order(scout:ScoutOrder.Send));
            bool simultaneous=false,independent=false;
            int tested=0;
            Execute(run,Order(9),()=>
            {
                if (h.Roof.Status=="fired" && h.Bow.Status=="fired") simultaneous=true;
                if (h.Bow.Status=="fired" && h.Roof.Status=="reload") independent=true;
                foreach (var f in b.Flights.Where(f=>f.Friendly && f.Age==0))
                {
                    var direct=RangeArmament.Direct(f.Path.Weapon);
                    var mount=direct ? h.Bow : h.Roof;
                    var pivot=b.WestPose.World(direct ? h.GunPivot : h.TurretPivot);
                    var axis=b.WestPose.WorldVector(new OpPoint(1,0).Rotated(mount.Angle));
                    var muzzle=pivot+(direct ? h.GunLength : h.BarrelLength)*axis;
                    Assert.That((f.Path.Muzzle-muzzle).Length,Is.LessThan(1e-7));
                    Assert.That((f.Path.Tangent(0).Unit-axis).Length,Is.LessThan(1e-7));
                    tested++;
                }
            });
            Assert.That(simultaneous && independent,Is.True);
            Assert.That(tested,Is.GreaterThan(2));
            Assert.That(h.Charge,Is.LessThan(RangeArmament.Capacity));
            Assert.That(b.Intel.Visual,Is.True);
            Assert.That(b.Preview(Order(),true).Valid,Is.True);
            Assert.That(b.Observed.Scars,Is.Not.Empty);
            Execute(run,Order(4,false,ScoutOrder.Recall));
            Assert.That(b.Observed,Is.Null);
            Assert.That(b.Preview(Order(),true).Valid,Is.False);
            Assert.That(b.VisiblePose.HasValue,Is.False);
        }

        [Test]
        public void AVolleyAlreadyInFlightSurvivesTheThreePhaseWithdrawalTimer()
        {
            var run=Start();
            var b=run.Battle;
            Execute(run,Order(2));
            Assert.That(b.ShotsInFlight,Is.GreaterThan(0));
            int shots=run.Player.Roof.Fired;
            double x=b.X;
            Execute(run,Order(retreat:true));
            Assert.That(b.Withdrawal,Is.EqualTo(3));
            Assert.That(b.X,Is.LessThan(x));
            Assert.That(b.Stopped,Is.True);
            Assert.That(b.Settled,Is.False);
            Assert.That(run.Stage,Is.EqualTo(OpStage.Battle));
            Assert.That(run.AcceptReport(),Is.False);
            Execute(run,Order());
            Assert.That(run.Player.Roof.Fired,Is.EqualTo(shots));
            Assert.That(b.ShotsInFlight,Is.Zero);
            Assert.That(run.Result,Is.EqualTo(OpOutcome.Retreat));
            Assert.That(run.Stage,Is.EqualTo(OpStage.Report));
            Assert.That(run.Place,Is.EqualTo(OpPlace.Patrol));
            var copy=Restore(run);
            Assert.That(copy.AcceptReport(),Is.True);
            Assert.That(copy.Place,Is.EqualTo(OpPlace.Home));
            Assert.That(copy.Stage,Is.EqualTo(OpStage.Map));
            Assert.That(copy.Elapsed,Is.EqualTo(2*run.Route.Time));
            Assert.That(copy.ServiceDays,Is.GreaterThan(0));
            Assert.That(copy.PatrolGone,Is.False);
        }

        [Test]
        public void WithdrawalMustBeConsecutiveAndRevisitingThePatrolPreservesItsDamage()
        {
            var run=Start();
            var b=run.Battle;
            Execute(run,Order(scout:ScoutOrder.Send));
            Execute(run,Order(6));
            Assert.That(b.Intel.Visual,Is.True);
            var enemy=b.Observed;
            int marks=enemy.Scars.Count;
            Assert.That(marks,Is.GreaterThan(0));
            Execute(run,Order(2,false,retreat:true));
            Assert.That(b.Withdrawal,Is.EqualTo(2));
            Execute(run,Order(1,false));
            Assert.That(b.Withdrawal,Is.Zero);
            Execute(run,Order(fire:false,retreat:true));
            if (run.Stage==OpStage.Battle) Execute(run,Order(fire:false));
            Assert.That(run.AcceptReport(),Is.True);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false),Is.True);
            Assert.That(run.Arrive(),Is.True);
            Assert.That(run.Encounters,Is.EqualTo(2));
            Assert.That(run.Battle.Tick,Is.Zero);
            Assert.That(run.Battle.Observed,Is.Null);
            Execute(run,Order(fire:false,scout:ScoutOrder.Send));
            Execute(run,Order(6,false));
            Assert.That(run.Battle.Observed,Is.SameAs(enemy));
            Assert.That(enemy.Scars.Count,Is.GreaterThanOrEqualTo(marks));
            Assert.That(run.Player.Crew.Sorties,Is.EqualTo(2));
        }

        [Test]
        public void ASecondEncounterKeepsAmmoCrewAndTimeAndRetreatReturnsToTheDeparturePoint()
        {
            var run=Start();
            Suppress(run);
            Assert.That(run.PatrolGone,Is.True);
            Assert.That(run.AcceptReport(),Is.True);
            var h=run.Player;
            int stock=h.Shells+h.Roof.Loaded,shots=h.Roof.Fired,tick=h.Tick;
            Assert.That(run.Survey(OpPlace.Patrol).Allowed,Is.False);
            var route=run.Survey(OpPlace.Redoubt);
            Assert.That(route.Distance,Is.EqualTo(82));
            Assert.That(run.Depart(OpPlace.Redoubt,route.Terrain,false),Is.True);
            Assert.That(run.Arrive(),Is.True);
            Assert.That(run.Player,Is.SameAs(h));
            Assert.That(h.Shells+h.Roof.Loaded,Is.EqualTo(stock));
            Assert.That(h.Roof.Fired,Is.EqualTo(shots));
            Assert.That(h.Tick,Is.EqualTo(tick));
            Assert.That(h.Crew.Sorties,Is.EqualTo(1));
            int before=h.Fuel;
            Execute(run,Order(fire:false,retreat:true));
            Assert.That(run.AcceptReport(),Is.True);
            Assert.That(run.Place,Is.EqualTo(OpPlace.Patrol));
            Assert.That(run.ServiceDays,Is.Zero);
            Assert.That(h.Fuel,Is.LessThanOrEqualTo(before-route.Cost));
            Assert.That(Restore(run).PatrolGone,Is.True);
        }

        [Test]
        public void RecoveryConfirmsLossOnlyIfNoPassableRoadHasEnoughFuel()
        {
            var run=Start();
            Assert.That(run.Recover(),Is.False);
            // Real motion consumes fuel. Return to the same firing position
            // each pair of turns without modifying any simulation internals.
            var h=run.Player;
            int pair=24*h.MobilityCost(h.SpeedLimit);
            for (int n=0;n<20 && h.Fuel>pair;n++)
            {
                Execute(run,Order(fire:false,course:1));
                Execute(run,Order(fire:false,course:-1));
            }
            Assert.That(h.Fuel,Is.GreaterThan(0));
            Suppress(run);
            Assert.That(run.AcceptReport(),Is.True);
            Assert.That(run.Survey(OpPlace.Home).Block,Is.EqualTo(OpBlock.Fuel));
            Assert.That(run.Stranded,Is.True);
            Assert.That(run.Recover(),Is.True);
            Assert.That(run.Recover(),Is.False);
            Assert.That(Restore(run).Stage,Is.EqualTo(OpStage.Defeat));
        }

        [Test]
        public void ReplayAtAnOrderBoundaryRestoresInFlightShotsAndTheRandomSequence()
        {
            var run=Start(OpPlace.Redoubt,true,OpFrame.Walker,RangeWeather.EastWind);
            var cmd=Order(scout:ScoutOrder.Send);
            cmd.X=2490;
            for (int n=0;n<17;n++)
                Assert.That(run.Battle.Preview(cmd,false).Valid,Is.True);
            Execute(run,cmd);
            var copy=Restore(run);
            Assert.That(copy.Battle.ShotsInFlight,Is.GreaterThan(0));
            Assert.That(copy.Battle.ShotsInFlight,Is.EqualTo(run.Battle.ShotsInFlight));
            Assert.That(copy.Battle.Flights,Is.EqualTo(run.Battle.Flights));
            Assert.That(copy.Issue(run.Battle.Time,cmd),Is.False);
            cmd.Scout=ScoutOrder.Keep;
            for (int n=0;n<3;n++)
            {
                Execute(run,cmd);
                Execute(copy,cmd);
                Assert.That(copy.Battle.Flights,Is.EqualTo(run.Battle.Flights));
                Assert.That(copy.Battle.SeenX,Is.EqualTo(run.Battle.SeenX));
                Assert.That(copy.Player.Events,Is.EqualTo(run.Player.Events));
                Assert.That(copy.Save(),Is.EqualTo(run.Save()));
            }
        }

        [Test]
        public void InvalidOrTruncatedRecordsDoNotProduceAPartialOperation()
        {
            Assert.Throws<ArgumentOutOfRangeException>(()=>new OperationRun(OpFrame.Base));
            var run=Start();
            Execute(run,Order(3,false));
            string good=run.Save();
            foreach (string data in new[]{null,"","BM1",good.Substring(0,good.LastIndexOf('\n')),
                good+"0",good.Replace("BM1,","BM2,"),good.Replace("\n2\n","\n9\n"),
                good.Replace("\n6\n","\n2147483648\n"),good.Replace("\n6\n","\n0,6\n")})
            {
                Assert.That(OperationRun.TryRestore(data,out var copy),Is.False);
                Assert.That(copy,Is.Null);
            }
            Assert.That(run.Save(),Is.EqualTo(good));
            Assert.That(run.Concede(),Is.True);
            Assert.That(run.Result,Is.EqualTo(OpOutcome.Overrun));
            Assert.That(Restore(run).Stage,Is.EqualTo(OpStage.Defeat));
        }
    }
}
