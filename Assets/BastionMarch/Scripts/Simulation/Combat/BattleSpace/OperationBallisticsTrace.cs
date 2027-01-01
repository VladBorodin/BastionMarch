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
        public int RoomId { get; }
        public OpRole Part { get; }
        public int StationId { get; }
        public OpSurface Surface { get; }
        public OpPoint SurfacePoint { get; }
        public OpPoint SurfaceDirection { get; }
        public OpPoint SurfaceNormal { get; }
        public double SurfaceDepth { get; }
        public bool HitCover { get; }

        internal sealed class Receipt
        {
            internal readonly OperationHull Hull;
            internal readonly RangeWeapon Weapon,Effect;
            internal readonly int Tick,Energy;
            internal OpStrike? Applied;
            internal OpShieldPath Fields;
            internal int Absorbed;
            internal Receipt(OperationHull hull,OpTrajectory shot)
            {
                Hull=hull;
                Weapon=shot.Weapon;
                Effect=shot.Effect;
                Energy=shot.Energy;
                Tick=hull.Tick;
            }
        }

        internal Receipt Record { get; }

        internal OpContact(OpTrajectory shot,int age,OpPose target,double step,int panel,
            OpRole part,OpPoint normal,OpPoint direction,int station=-1,bool cover=false,
            OpSurface surface=OpSurface.Hull,OpOutline shape=null,int room=-1)
        {
            bool hit=part!=OpRole.Hull || panel>=0;
            PathTime=age+step;
            Time=shot.Instant ? 0 : step;
            HitCover=!hit && (cover || shot.HitsCover && shot.Duration<=PathTime+1e-10);
            Ended=hit || HitCover || shot.Duration<=PathTime+1e-10;
            Point=shot.At(PathTime);
            Local=target.Local(Point,Time);
            Direction=direction;
            Normal=normal;
            PanelId=panel;
            Part=part;
            StationId=station;
            // Freeze the part transform now. A replay, a later change of
            // elevation or the impact itself must never move its local anchor.
            var hull=target.Hull;
            bool mast=part is OpRole.Radio or OpRole.Radar;
            RoomId=station>=0 ? hull.Posts[station].RoomId : panel>=0 ? hull.Panels[panel].RoomId :
                room>=0 ? room : mast ? hull.Find(part).Id : -1;
            var origin=station>=0 ? hull.Posts[station].Pivot :
                mast ? OperationBallistics.MastBase(hull,RoomId) : default;
            double angle=surface==OpSurface.Barrel ? hull.Posts[station].Angle :
                mast ? OperationBallistics.MastAngle(hull,RoomId) : 0;
            Surface=part==OpRole.Engine ? OpSurface.Drive : mast ? OpSurface.Mast :
                station>=0 && surface!=OpSurface.Barrel ? OpSurface.Base : surface;
            SurfacePoint=angle==0 ? Local-origin : (Local-origin).Rotated(-angle);
            SurfaceDirection=angle==0 ? direction : direction.Rotated(-angle);
            SurfaceNormal=angle==0 ? normal : normal.Rotated(-angle);
            SurfaceDepth=shape?.Depth(SurfacePoint,SurfaceNormal) ?? 0;
            Record=hit ? new Receipt(target.Hull,shot) : null;
        }
    }

    public static partial class OperationBallistics
    {
        // Each phase has its own measured pose and linear travel. Recompute
        // acceleration in local space as well: on a slope gravity has both
        // components. No assumption about roof height or descending flight.
        public static OpContact Trace(OpTrajectory shot,int age,OpPose target,bool field=false)
        {
            var body=TracePhysical(shot,age,target,field);
            if(target.Hull.Shields.Count==0) return body;
            var path=FieldsAlong(shot,age,target,body);
            if(path==null) return body;
            var hit=path.Preview(shot.Effect);
            hit.Record.Fields=path;
            return hit;
        }

        internal static OpContact TracePhysical(OpTrajectory shot,int age,OpPose target,bool field)
        {
            if (!shot.Valid || target.Hull==null || age<0 || age>=shot.Duration)
                throw new ArgumentOutOfRangeException(nameof(age),"Expected an active flight and a target pose.");
            var curve=new Sweep(shot,age,target);
            curve.Scan(target.Hull,field);
            var contact=curve.Contact(shot,age,target);
            // Imported shots can predate the current terrain. Resolve the
            // first solid surface even if the caller did not pre-clip the ray.
            if (field && !shot.HitsCover && Sweep.Terrain(shot,out double t) && t<=contact.PathTime)
            {
                if (t<age) throw new ArgumentOutOfRangeException(nameof(age),"Flight already stopped at cover.");
                return new OpContact(shot,age,target,t-age,-1,OpRole.Hull,default,
                    target.LocalVector(shot.Tangent(t)).Unit,cover:true);
            }
            return contact;
        }

        private partial struct Sweep
        {
            private readonly OpPoint _origin,_velocity,_halfAcceleration;
            private double _limit,_incidence;
            private int _panel,_station,_room;
            private OpRole _part;
            private OpPoint _normal;
            private OpSurface _surface;
            private OpOutline _shape;

            internal Sweep(OpTrajectory shot,int age,OpPose target,bool wholeFlight=false)
            {
                _origin=target.Local(shot.At(age));
                var movement=new OpPoint(shot.Instant ? 0 : target.Velocity,0);
                _velocity=target.LocalVector(shot.Tangent(age)-movement);
                _halfAcceleration=.5*target.LocalVector(shot.Acceleration);
                _limit=wholeFlight ? shot.Duration-age : Math.Min(1,shot.Duration-age);
                _incidence=-1;
                _panel=-1;
                _station=_room=-1;
                _part=OpRole.Hull;
                _normal=default;
                _surface=OpSurface.Hull;
                _shape=null;
            }

            internal OpContact Contact(OpTrajectory shot,int age,OpPose target) =>
                new(shot,age,target,_limit,_panel,_part,_normal,
                (_velocity+2*_limit*_halfAcceleration).Unit,_station,surface:_surface,shape:_shape,room:_room);

            internal bool Hit => _part!=OpRole.Hull || _panel>=0;

            // Same quadratic first-entry test as the hull, in world space.
            private Sweep(OpTrajectory shot)
            {
                _origin=shot.Muzzle;
                _velocity=shot.Velocity;
                _halfAcceleration=shot.Acceleration*.5;
                _limit=shot.Duration;
                _incidence=-1;
                _panel=_station=_room=-1;
                _part=OpRole.Hull;
                _normal=default;
                _surface=OpSurface.Hull;
                _shape=null;
            }

            internal static bool Terrain(OpTrajectory shot,out double time)
            {
                var test=new Sweep(shot);
                foreach (var obstacle in OpField.Cover)
                    test.Box(new OpPoint(obstacle.Left,0),new OpPoint(obstacle.Right,obstacle.Height),OpRole.Hull,0);
                time=test._limit;
                return test.Hit;
            }

            internal void Scan(OperationHull hull,bool field,OpRole? ownMount=null,OpMount station=null)
            {
                foreach (var panel in hull.Panels)
                {
                    if (!hull.Tactical && (ownMount.HasValue || station!=null) && panel.Hp<=0) continue;
                    Test(panel.Start,panel.End,panel.Normal,OpRole.Hull,panel.Id);
                }
                foreach (var role in Fixtures)
                {
                    if (hull.DetailedMounts && role!=OpRole.Engine) continue;
                    if (role==ownMount || !Bounds(hull,role,out var low,out var high)) continue;
                    Box(low,high,role,-1,role==OpRole.Turret ? 0 : role==OpRole.Gun ? 1 : -1);
                }
                // The check at launch has a source mount. A real hit trace
                // has none, even if the enemy has an identical station ID.
                // Keep the entire structural grid solid after armour loss.
                if (hull.Tactical && (ownMount.HasValue || station!=null)) return;
                if (hull.DetailedMounts)
                {
                    Equipment(hull,station);
                    return;
                }
                if (!field) return;
                for (int i=2;i<hull.Posts.Count;i++)
                {
                    var post=hull.Posts[i];
                    if (station==post || post.Hp<=0) continue;
                    var extent=PostExtent(post);
                    Box(post.Pivot-extent,post.Pivot+extent,post.Artillery ? OpRole.Turret : OpRole.Gun,-1,i);
                }
            }

            private void Box(OpPoint low,OpPoint high,OpRole role,int panel,int station=-1)
            {
                var bottomRight=new OpPoint(high.X,low.Y);
                var topLeft=new OpPoint(low.X,high.Y);
                Test(low,bottomRight,new OpPoint(0,-1),role,panel,station);
                Test(bottomRight,high,new OpPoint(1,0),role,panel,station);
                Test(high,topLeft,new OpPoint(0,1),role,panel,station);
                Test(topLeft,low,new OpPoint(-1,0),role,panel,station);
            }

            private void Test(OpPoint start,OpPoint end,OpPoint normal,OpRole part,int panel,int station=-1,
                OpSurface surface=OpSurface.Hull,OpOutline shape=null,int room=-1)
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
                _station=station;
                _room=room;
                _surface=surface;
                _shape=shape;
            }
        }

        private static readonly OpRole[] Fixtures={OpRole.Engine,OpRole.Turret,OpRole.Gun,OpRole.Radio};

        public static OpPoint MastBase(OperationHull hull)
        {
            var radar=hull.Find(OpRole.Radar);
            return radar==null ? default : new OpPoint(radar.Min.X+1.5,
                hull.Design?.Modern==true ? radar.Max.Y : hull.Height);
        }

        public static OpPoint MastBase(OperationHull hull,int roomId)
        {
            if(hull.Design?.Modern!=true) return MastBase(hull);
            var room=hull.Rooms[roomId];
            return new OpPoint(room.Min.X+1.5,room.Max.Y);
        }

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
        private static OpPoint PostExtent(OpMount station) =>
            station.Artillery ? new OpPoint(1.6,.75) : new OpPoint(.6,.4);

        private static bool Clear(OpPose pose,OpPoint pivot,OpTrajectory shot,bool field,OpMount station)
        {
            var hull=pose.Hull;
            bool bow=RangeArmament.Direct(shot.Weapon);
            OpRole? mount=station!=null && station!=hull.Bow && station!=hull.Roof ? null :
                bow ? OpRole.Gun : OpRole.Turret;
            var start=pose.Local(pivot);
            var end=pose.Local(shot.Muzzle);
            var delta=end-start;
            double radius=station?.Spec!=null ? BarrelRadius(station) : bow ? .175 : .29;
            // Near a bridge a long bow tube can enter the parapet before
            // its muzzle. A projectile sweep starting there misses the entry.
            if(field && (hull.Tactical || station?.Spec?.Bow==true))
                foreach(var obstacle in OpField.Cover)
                {
                    var left=new OpPoint(obstacle.Left,obstacle.Height);
                    var right=new OpPoint(obstacle.Right,obstacle.Height);
                    if(obstacle.Cuts(pivot.X,pivot.Y,shot.Muzzle.X,shot.Muzzle.Y) ||
                        Distance(pivot,shot.Muzzle,left,right)<radius-Epsilon ||
                        Distance(pivot,shot.Muzzle,left,new OpPoint(obstacle.Left,0))<radius-Epsilon ||
                        Distance(pivot,shot.Muzzle,right,new OpPoint(obstacle.Right,0))<radius-Epsilon)
                        return false;
                }
            foreach (var panel in hull.Panels)
            {
                if (!hull.Tactical && panel.Hp<=0) continue;
                if ((station?.InBow ?? bow) && panel.RoomId==(station?.RoomId ?? hull.Bow.RoomId) &&
                    panel.Normal.X>.99) continue;
                if (Distance(start,end,panel.Start,panel.End)<radius-Epsilon) return false;
            }
            foreach (var role in Fixtures)
            {
                if (hull.DetailedMounts && role!=OpRole.Engine) continue;
                if (role==mount || !Bounds(hull,role,out var low,out var high)) continue;
                var padding=new OpPoint(radius,radius);
                if (Clip(start,delta,low-padding,high+padding,out double entry,out double exit)
                    && entry<1 && exit>0) return false;
            }
            if (hull.DetailedMounts)
            {
                station??=bow ? hull.Bow : hull.Roof;
                if (!hull.Tactical && BlockedByEquipment(hull,station,start,end,radius)) return false;
            }
            else if (field && !hull.Tactical)
                for(int i=2;i<hull.Posts.Count;i++)
                {
                    var post=hull.Posts[i];
                    if (post==station || post.Hp<=0) continue;
                    var extent=PostExtent(post)+new OpPoint(radius,radius);
                    if (Clip(start,delta,post.Pivot-extent,post.Pivot+extent,out var entry,out var exit)
                        && entry<1 && exit>0) return false;
                }
            // A steep short shot can clear the muzzle and fall onto our
            // own deck two phases later. Use the complete candidate flight
            // against the launch pose and its planned straight motion. Real
            // impacts still use one fresh target pose per phase.
            var sweep=new Sweep(shot,0,pose,wholeFlight:hull.Tactical);
            sweep.Scan(hull,field,mount,station);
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
