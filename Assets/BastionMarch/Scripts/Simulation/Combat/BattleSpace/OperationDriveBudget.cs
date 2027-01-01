using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationHull
    {
        // Per hour at cruise. Each power pack has a catalogue rate and a
        // travel allowance of one unit per km per 60 t of gross vehicle mass.
        // Round only the combined allowance, including all installed packs.
        private int DriveDemand(int drives,int perDrive) =>
            30+drives*perDrive+(int)Math.Ceiling(drives*MassKg*Cruise/60000d);

        // A stopped vehicle doesn't pay for a driving phase. The operational
        // map and the tactical field have deliberately different time scales.
        internal int BattleDriveFuel(double speed) =>
            speed==0 ? 0 : Tactical ? (MobilityCost(Math.Abs(speed))+53)/54 :
            (MobilityCost(Math.Abs(speed))+3)/4;
    }

    public sealed partial class OperationEngagement
    {
        public const double TacticalSeconds=2.4;
        internal const double MetresPerPhase=TacticalSeconds/3.6;
        private const int WithdrawalPhases=3;

        // Reserve for an immediate withdrawal at current traction. The end
        // of the field can shorten a phase or stop the vehicle altogether.
        internal int WithdrawalFuel()
        {
            if(Stopped || !Own.IsFront) return 0;
            double x=_west, previous=WestPose.Velocity;
            int reserve=0;
            for(int i=_withdrawal;i<WithdrawalPhases;i++)
            {
                double speed=Maneuver(Own,x,false,-1,previous).Velocity;
                previous=speed;
                if(speed==0) continue;
                reserve+=BattleFuel(Own,speed);
                x+=speed;
            }
            return reserve;
        }
    }

    public sealed partial class OperationRun
    {
        public int RetreatFuel => Stage==OpStage.Battle && Player.CanLeave
            ? Cost(Route.Distance,Route.Terrain,out _)+Battle.WithdrawalFuel() : 0;

        private int RoadLength(OpPlace from,OpPlace to,ConvoyRoute terrain) =>
            PatrolGone && terrain==ConvoyRoute.Road &&
            (from==OpPlace.Home && to==OpPlace.Redoubt || from==OpPlace.Redoubt && to==OpPlace.Home)
                ? 185 : Length(from,to,terrain);

        // A shorter rough route can still consume more than the paved road.
        // Price every open alternative with the same speed and fuel model.
        private int ReserveToHome(OpPlace from)
        {
            int best=Cost(RoadLength(from,OpPlace.Home,ConvoyRoute.Road),ConvoyRoute.Road,out _);
            if(from!=OpPlace.Redoubt) return best;
            for(var road=ConvoyRoute.Quarry;road<=ConvoyRoute.Rift;road++)
                if(ConvoyMobility.Check(Player.Chassis,road,false)==RouteDenial.None)
                    best=Math.Min(best,Cost(RoadLength(from,OpPlace.Home,road),road,out _));
            return best;
        }

        private static int PassageCost(OperationHull hull,double limit,int distance,ConvoyRoute road,out int duration)
        {
            double speed=hull.TravelSpeed(road,limit);
            duration=(int)Math.Ceiling(distance/speed);
            double multiplier=road==ConvoyRoute.Rift ? 1.16 : 1;
            return (int)Math.Ceiling(distance*hull.MobilityCost(limit)*multiplier/speed);
        }

        // A projection on the intact draft. No deployment, crew, contact or
        // operation is created just to display a route in the shipyard.
        internal static void PreviewPatrol(OperationHull hull,OpReview report)
        {
            const ConvoyRoute road=ConvoyRoute.Road;
            int length=Length(OpPlace.Home,OpPlace.Patrol,road);
            report.PatrolCost=PassageCost(hull,hull.Cruise,length,road,out _);
            report.ReturnCost=report.PatrolCost;
            report.ManeuverCost=10*(report.Modern ? hull.BattleDriveFuel(hull.Cruise) :
                (hull.MobilityCost(hull.Cruise)+1)/2);
            if(report.Modern && report.FuelLimit>0 &&
                report.FuelLimit<report.PatrolCost+report.ReturnCost+report.ManeuverCost)
                report.Mark("reserveFuel",1,key:'F');
        }
    }
}
