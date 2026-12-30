using System;

namespace BastionMarch.Simulation.Combat
{
    // Geometry is frozen before simultaneous shots are applied in contact
    // order. No reference to a live hull is exposed to presentation.
    public readonly struct OpContact
    {
        public bool Hit => Record!=null;
        public bool Ended { get; }
        public double Time { get; }
        public double PathTime { get; }
        public OpPoint Point { get; }
        public OpPoint Local { get; }
        public OpPoint Direction { get; }
        public OpPoint Normal { get; }
        public OpPoint Reflection => Direction-2*OpPoint.Dot(Direction,Normal)*Normal;
        public double Incidence => Math.Acos(Math.Clamp(-OpPoint.Dot(Direction,Normal),0,1))*180/Math.PI;
        public int PanelId { get; }
        public OpRole Part { get; }

        internal sealed class Receipt
        {
            internal readonly OperationHull Hull;
            internal readonly RangeWeapon Weapon;
            internal readonly int Tick;
            internal OpStrike? Applied;
            internal Receipt(OperationHull hull,RangeWeapon weapon)
            {
                Hull=hull;
                Weapon=weapon;
                Tick=hull.Tick;
            }
        }

        internal Receipt Record { get; }

        internal OpContact(OpTrajectory shot,int age,OpPose target,double step,int panel,
            OpRole part,OpPoint normal,OpPoint direction)
        {
            bool hit=part!=OpRole.Hull || panel>=0;
            PathTime=age+step;
            Time=shot.Instant ? 0 : step;
            Ended=hit || shot.Duration<=PathTime+1e-10;
            Point=shot.At(PathTime);
            Local=target.Local(Point,Time);
            Direction=direction;
            Normal=normal;
            PanelId=panel;
            Part=part;
            Record=hit ? new Receipt(target.Hull,shot.Weapon) : null;
        }
    }

    public static partial class OperationBallistics
    {
        // Each phase has its own measured pose and linear travel. Recompute
        // acceleration in local space as well: on a slope gravity has both
        // components. No assumption about roof height or descending flight.
        public static OpContact Trace(OpTrajectory shot,int age,OpPose target)
        {
            if (!shot.Valid || target.Hull==null || age<0 || age>=shot.Duration)
                throw new ArgumentOutOfRangeException(nameof(age),"Expected an active flight and a target pose.");
            var curve=new Sweep(shot,age,target);
            curve.Scan(target.Hull);
            return curve.Contact(shot,age,target);
        }

        private struct Sweep
        {
            private readonly OpPoint _origin,_velocity,_halfAcceleration;
            private double _limit,_incidence;
            private int _panel;
            private OpRole _part;
            private OpPoint _normal;

            internal Sweep(OpTrajectory shot,int age,OpPose target)
            {
                _origin=target.Local(shot.At(age));
                var movement=new OpPoint(shot.Instant ? 0 : target.Velocity,0);
                _velocity=target.LocalVector(shot.Tangent(age)-movement);
                _halfAcceleration=.5*target.LocalVector(shot.Acceleration);
                _limit=Math.Min(1,shot.Duration-age);
                _incidence=-1;
                _panel=-1;
                _part=OpRole.Hull;
                _normal=default;
            }

            internal OpContact Contact(OpTrajectory shot,int age,OpPose target) =>
                new(shot,age,target,_limit,_panel,_part,_normal,
                    (_velocity+2*_limit*_halfAcceleration).Unit);

            internal bool Hit => _part!=OpRole.Hull || _panel>=0;

            internal void Scan(OperationHull hull,OpRole? ownMount=null)
            {
                foreach (var panel in hull.Panels)
                {
                    if (ownMount.HasValue && panel.Hp<=0) continue;
                    Test(panel.Start,panel.End,panel.Normal,OpRole.Hull,panel.Id);
                }
                foreach (var role in Fixtures)
                {
                    if (role==ownMount || !Bounds(hull,role,out var low,out var high)) continue;
                    var bottomRight=new OpPoint(high.X,low.Y);
                    var topLeft=new OpPoint(low.X,high.Y);
                    Test(low,bottomRight,new OpPoint(0,-1),role,-1);
                    Test(bottomRight,high,new OpPoint(1,0),role,-1);
                    Test(high,topLeft,new OpPoint(0,1),role,-1);
                    Test(topLeft,low,new OpPoint(-1,0),role,-1);
                }
            }

            private void Test(OpPoint start,OpPoint end,OpPoint normal,OpRole part,int panel)
            {
                // Outward normals give signed distance d(t)=a*t²+b*t+c.
                // At the entering root d'(t)=-sqrt(discriminant). Rationalize
                // the near root to avoid cancellation at high speed.
                double a=OpPoint.Dot(_halfAcceleration,normal);
                double b=OpPoint.Dot(_velocity,normal);
                double c=OpPoint.Dot(_origin-start,normal);
                double t;
                if (Math.Abs(a)<1e-12)
                {
                    if (b>=-Epsilon) return;
                    t=-c/b;
                }
                else
                {
                    double square=b*b-4*a*c;
                    if (square<=0) return;
                    double root=Math.Sqrt(square);
                    t=b<0 ? 2*c/(root-b) : (-b-root)/(2*a);
                }
                if (t<-1e-10 || t>_limit+1e-10) return;
                t=Math.Clamp(t,0,_limit);
                var contact=_origin+t*(_velocity+t*_halfAcceleration);
                var edge=end-start;
                double u=OpPoint.Dot(contact-start,edge);
                if (u<-Epsilon || u>OpPoint.Dot(edge,edge)+Epsilon) return;

                // At a shared vertex charge the plate presenting the larger
                // face. Equal incidence preserves construction order.
                double incidence=-OpPoint.Dot((_velocity+2*t*_halfAcceleration).Unit,normal);
                if (incidence<Epsilon || _limit-t<=1e-10 && incidence<=_incidence+Epsilon) return;
                _limit=t;
                _incidence=incidence;
                _normal=normal;
                _part=part;
                _panel=panel;
            }
        }

        private static readonly OpRole[] Fixtures={OpRole.Engine,OpRole.Turret,OpRole.Gun,OpRole.Radio};

        public static OpPoint MastBase(OperationHull hull) =>
            new(hull.Find(OpRole.Radar).Min.X+1.5,hull.Height);

        private static bool Bounds(OperationHull hull,OpRole role,out OpPoint low,out OpPoint high)
        {
            low=high=default;
            switch(role)
            {
                case OpRole.Turret when hull.TurretHp>0:
                    low=new OpPoint(hull.TurretPivot.X-2.7,hull.Height);
                    high=hull.TurretPivot+new OpPoint(2.7,.65);
                    return true;
                case OpRole.Gun when hull.GunHp>0:
                    low=hull.GunPivot-new OpPoint(1.25,.59);
                    high=hull.GunPivot+new OpPoint(.61,.59);
                    return true;
                case OpRole.Engine when !hull.Stationary && hull.DriveHp>0:
                    low=new OpPoint(.31,hull.Frame==OpFrame.Gravity ? -1.24 : -2);
                    high=new OpPoint(hull.Width-.31,0);
                    return true;
                case OpRole.Radio when hull.Find(OpRole.Radio).Hp>0:
                    var mast=MastBase(hull);
                    low=mast-new OpPoint(.4,0);
                    high=mast+new OpPoint(.4,2.45);
                    return true;
                default: return false;
            }
        }

        // Test the physical barrel from trunnion to lip, not only the
        // outbound projectile. The bow installation has a port cut through
        // its own front panel, but no exemption for neighbouring plates.
        private static bool Clear(OpPose pose,OpPoint pivot,OpTrajectory shot)
        {
            var hull=pose.Hull;
            bool bow=RangeArmament.Direct(shot.Weapon);
            var mount=bow ? OpRole.Gun : OpRole.Turret;
            var start=pose.Local(pivot);
            var end=pose.Local(shot.Muzzle);
            var delta=end-start;
            double radius=bow ? .175 : .29;
            foreach (var panel in hull.Panels)
            {
                if (panel.Hp<=0) continue;
                if (bow && hull.Rooms[panel.RoomId].Role==OpRole.Gun && panel.Normal.X>.99) continue;
                if (Distance(start,end,panel.Start,panel.End)<radius-Epsilon) return false;
            }
            foreach (var role in Fixtures)
            {
                if (role==mount || !Bounds(hull,role,out var low,out var high)) continue;
                var padding=new OpPoint(radius,radius);
                if (Clip(start,delta,low-padding,high+padding,out double entry,out double exit)
                    && entry<1 && exit>0) return false;
            }
            var sweep=new Sweep(shot,0,pose);
            sweep.Scan(hull,mount);
            return !sweep.Hit;
        }

        private static double Distance(OpPoint p,OpPoint q,OpPoint a,OpPoint b)
        {
            var delta=q-p;
            var edge=b-a;
            double cross=OpPoint.Cross(delta,edge);
            if (Math.Abs(cross)>Epsilon)
            {
                double t=OpPoint.Cross(a-p,edge)/cross, u=OpPoint.Cross(a-p,delta)/cross;
                if (t>=0 && t<=1 && u>=0 && u<=1) return 0;
            }
            return Math.Min(Math.Min(Distance(p,a,b),Distance(q,a,b)),
                Math.Min(Distance(a,p,q),Distance(b,p,q)));
        }

        private static double Distance(OpPoint p,OpPoint a,OpPoint b)
        {
            var edge=b-a;
            double t=Math.Clamp(OpPoint.Dot(p-a,edge)/OpPoint.Dot(edge,edge),0,1);
            return (p-a-edge*t).Length;
        }

        private static bool Clip(OpPoint start,OpPoint direction,OpPoint low,OpPoint high,
            out double entry,out double exit)
        {
            entry=double.NegativeInfinity;
            exit=double.PositiveInfinity;
            return Slab(start.X,direction.X,low.X,high.X,ref entry,ref exit) &&
                Slab(start.Y,direction.Y,low.Y,high.Y,ref entry,ref exit);
        }

        private static bool Slab(double p,double v,double low,double high,ref double entry,ref double exit)
        {
            if (Math.Abs(v)<1e-12) return p>=low && p<=high;
            double t=(low-p)/v, u=(high-p)/v;
            entry=Math.Max(entry,Math.Min(t,u));
            exit=Math.Min(exit,Math.Max(t,u));
            return exit>entry+Epsilon;
        }
    }
}
