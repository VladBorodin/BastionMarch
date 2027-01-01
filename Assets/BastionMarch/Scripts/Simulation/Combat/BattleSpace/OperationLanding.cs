using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    // One loading operation per hull. The shutter cannot open while lowering
    // and a sortie never spends people, equipment or fuel during preparation.
    public enum OpLandingStage { Travel, Braking, Lowering, Parked, Opening, Open, Closing, Raising }

    public sealed class OpLanding
    {
        public OpLandingStage Stage { get; internal set; }
        public bool Pending { get; internal set; }
        public EngineerMission Kit { get; internal set; }
        internal decimal Destination;
        public int Room { get; internal set; }=-1;
        public double Height { get; internal set; }=2;
        public double PreviousHeight { get; internal set; }=2;
        public bool Open=>Stage==OpLandingStage.Open;
        public bool Halted=>Stage is OpLandingStage.Parked or OpLandingStage.Opening or OpLandingStage.Open;
        internal bool Door=>Stage==OpLandingStage.Opening || Open;
        internal bool Locked=>Door || Pending;
    }

    public sealed partial class OperationHull
    {
        public OpLanding Landing { get; internal set; }=new();
        internal bool ReservesLift(int room)=>FieldOps && Landing.Room==room && Landing.Locked;

        internal int DoorFor(EngineerMission mission,bool returning)
        {
            if(mission==EngineerMission.Foot)
            {
                foreach(var lift in Lifts)
                    if(lift.Operable && lift.Stage==OpLiftStage.Idle && lift.ShuttleTeam==0)
                        return lift.Stops[0];
                // A design with no shaft can dismount on its garage ramp.
                if(!returning && Lifts.Count>0) return -1;
                return Find(OpRole.Hangar) is {Active:true} bay ? bay.Id : -1;
            }
            var vehicle=returning ? _deployedVehicle : PreparePatrol(mission).vehicle;
            return vehicle!=null && Rooms[vehicle.Garage].Active ? vehicle.Garage : -1;
        }

        internal double StandingHeight
        {
            get
            {
                if(Stationary) return 2;
                decimal scale=2/ConvoyMobility.Clearance(Chassis);
                decimal minimum=Math.Max(MarchSuspension.Minimum(Chassis)*scale,MarchSuspension.HatchClearance+.02m);
                return (double)Math.Max(minimum,2-MarchSuspension.Stroke(Chassis)*scale);
            }
        }

        internal void ParkForLanding(bool moving,bool cruising,bool request,int room)
        {
            var ramp=Landing;
            ramp.PreviousHeight=ramp.Height;
            if(ramp.Door && (!request || room!=ramp.Room))
            {
                ramp.Stage=OpLandingStage.Closing;
                return;
            }
            ramp.Room=room;
            if(!Stationary && moving && !cruising)
                ramp.Stage=OpLandingStage.Braking;
            else if(cruising && !Stationary)
            {
                ramp.Stage=ramp.Height<2 ? OpLandingStage.Raising : OpLandingStage.Travel;
                ramp.Height=2;
            }
            else if(ramp.Height>StandingHeight)
            {
                ramp.Height=StandingHeight;
                ramp.Stage=OpLandingStage.Lowering;
            }
            else if(!request || room<0 || Rooms[room].Role==OpRole.Shaft &&
                Lifts.Any(l=>l.Stops[0]==room && l.Deck!=0)) ramp.Stage=OpLandingStage.Parked;
            else ramp.Stage=ramp.Door ? OpLandingStage.Open : OpLandingStage.Opening;
        }
    }

    public sealed partial class OperationEngagement
    {
        private static bool Returning(RangeIntelView view,ScoutOrder order)=>
            view.Squad.X.HasValue && (order==ScoutOrder.Recall ||
            view.Patrol==ScoutStatus.Returning && order!=ScoutOrder.Send);

        private static decimal ExitX(OperationHull h,double x,bool east,int room)=>
            (decimal)(x+(room<0 ? 0 : (east ? -1 : 1)*(h.Rooms[room].Center.X-h.Width*.5)));

        private bool Rendezvous(OperationHull h,RangeIntelView view,double x,bool east,ScoutOrder order)
        {
            if(!Returning(view,order)) return false;
            int id=h.DoorFor(view.Mission,true);
            return Math.Abs(view.Squad.X.Value-ExitX(h,x,east,id))<=75;
        }

        // Sight previews may ask this question repeatedly. Only Approach
        // changes the parking state, once per accepted phase.
        private int FieldCourse(OpCommand cmd)
        {
            if(!Own.FieldOps) return cmd.Course;
            bool waiting=cmd.Scout==ScoutOrder.Send && !Intel.Squad.X.HasValue ||
                cmd.Scout!=ScoutOrder.Recall && Own.Landing.Pending;
            return waiting || Own.Landing.Door || Own.Landing.Height<2 ||
                Own.Lifts.Any(l=>l.Load==OpFreight.Assault) ||
                Rendezvous(Own,Intel,_west,false,cmd.Scout) ? 0 : cmd.Course;
        }

        private int Approach(OperationHull h,RangeIntelView view,OpPose previous,double x,int course,
            ScoutOrder order,bool withdraw)
        {
            var ramp=h.Landing;
            bool east=previous.East;
            if(Stopped || withdraw || !h.RadioOnline || order==ScoutOrder.Recall) ramp.Pending=false;
            else if(order==ScoutOrder.Send && !view.Squad.X.HasValue)
            {
                ramp.Pending=true;
                ramp.Kit=_orders.Kit;
                ramp.Destination=_orders.ScoutX;
            }
            bool collect=Rendezvous(h,view,x,east,order);
            bool unload=ramp.Pending || collect;
            int room=unload ? h.DoorFor(collect ? view.Mission : ramp.Kit,collect) : -1;
            bool assault=h.Lifts.Any(l=>l.Load==OpFreight.Assault);
            h.BoardBeforeMoving=withdraw || Stopped || course!=0 && h.Lifts.Any(l=>l.OnGround);
            bool cruise=course!=0 && !unload && !assault && !ramp.Door && !Stopped;
            h.ParkForLanding(previous.Velocity!=0,cruise,unload,room);
            return cruise && ramp.Stage==OpLandingStage.Travel ? course : 0;
        }
    }
}
