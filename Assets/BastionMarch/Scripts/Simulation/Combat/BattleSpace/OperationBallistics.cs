using System;

namespace BastionMarch.Simulation.Combat
{
    // Hull axes are local, +X towards the bow. Pitch raises the bow on
    // either bank. The origin of the rigid transform is the keel midpoint.
    public readonly struct OpPose
    {
        public OperationHull Hull { get; }
        public double X { get; }
        public double Y { get; }
        public bool East { get; }
        public double Pitch { get; }
        public double Velocity { get; }
        private readonly OpPoint _forward, _up;
        internal int Facing => East ? -1 : 1;

        public OpPose(OperationHull hull,double x,bool east=false,double y=2,double pitch=0,double velocity=0)
        {
            Hull=hull ?? throw new ArgumentNullException(nameof(hull));
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(pitch) ||
                !double.IsFinite(velocity)) throw new ArgumentException("Pose must be finite.");
            X=x;
            Y=y;
            East=east;
            Pitch=pitch;
            Velocity=velocity;
            var axis=new OpPoint(1,0).Rotated(pitch);
            _forward=new OpPoint(east ? -axis.X : axis.X,axis.Y);
            _up=new OpPoint(east ? axis.Y : -axis.Y,axis.X);
        }

        public OpPoint WorldVector(OpPoint v) => _forward*v.X+_up*v.Y;
        public OpPoint LocalVector(OpPoint v) => new(OpPoint.Dot(v,_forward),OpPoint.Dot(v,_up));
        public OpPoint World(OpPoint local,double time=0) =>
            new OpPoint(X+Velocity*time,Y)+WorldVector(local-new OpPoint(Hull.Width*.5,0));
        public OpPoint Local(OpPoint world,double time=0) =>
            new OpPoint(Hull.Width*.5,0)+LocalVector(world-new OpPoint(X+Velocity*time,Y));
    }

    // Immutable flight. For instant effects 0..1 parameterizes the ray, not
    // the phase. The trace returns a phase time of zero in that case.
    public readonly struct OpTrajectory
    {
        public bool Valid => Duration>0;
        public string Error { get; }
        public RangeWeapon Weapon { get; }
        public OpWeaponSpec Spec { get; }
        public RangeWeapon Effect => Spec?.Solid==true ? RangeWeapon.Piercing : Weapon;
        public int Energy { get; }
        public OpPoint Muzzle { get; }
        public OpPoint Velocity { get; }
        public OpPoint Acceleration { get; }
        public double Duration { get; }
        public double AimTime { get; }
        public double Elevation { get; }
        public double LocalAngle { get; }
        public bool HitsCover { get; }
        public OpPoint Target { get; }
        public bool Instant => RangeArmament.Direct(Weapon) && Weapon!=RangeWeapon.Plasma && Spec?.Solid!=true;
        public OpPoint At(double age) => Muzzle+age*(Velocity+(.5*age)*Acceleration);
        public OpPoint Tangent(double age) => Velocity+age*Acceleration;

        internal OpTrajectory(RangeWeapon weapon,string error) : this()
        {
            Weapon=weapon;
            Error=error;
        }

        internal OpTrajectory(RangeWeapon weapon,OpPoint muzzle,OpPoint velocity,OpPoint acceleration,
            double duration,double aimTime,double pitch,OpPoint target,bool rear=false,bool cover=false,
            OpWeaponSpec spec=null)
        {
            Error=string.Empty;
            Weapon=weapon;
            Spec=spec;
            // Freeze the payload at launch. Damage, shield crossings and
            // previews must use exactly this budget, even after gun loss.
            var effect=spec?.Solid==true ? RangeWeapon.Piercing : weapon;
            Energy=Math.Max(1,OperationBallistics.Payload(effect)*(spec?.PowerPercent ?? 100)/100);
            Muzzle=muzzle;
            Velocity=velocity;
            Acceleration=acceleration;
            Duration=duration;
            AimTime=aimTime;
            Elevation=Math.Atan2(velocity.Y,Math.Abs(velocity.X))*180/Math.PI;
            if (rear) Elevation=180-Elevation;
            LocalAngle=Elevation-pitch;
            Target=target;
            HitsCover=cover;
        }
    }

    public static partial class OperationBallistics
    {
        private const double Epsilon=1e-8;
        private const double Gravity=(double)GunneryArc.Gravity;

        // The target and its estimated speed are the observer's order. No
        // access to the opposing hull, random source, stores or phase clock.
        public static OpTrajectory Aim(OpPose source,OpPoint target,RangeWeapon weapon,
            int angle=0,RangeWeather weather=RangeWeather.Calm,double lead=0,
            bool field=false,OpMount station=null)
        {
            var hull=source.Hull;
            if (hull==null || weapon<RangeWeapon.Standard || weapon>RangeWeapon.MachineGun)
                return new OpTrajectory(weapon,"op.mount");
            bool direct=RangeArmament.Direct(weapon);
            if(hull.Tactical || hull.Design?.Modern==true) station??=direct ? hull.Bow : hull.Roof;
            if (station!=null && (station.Id<0 || station.Id>=hull.Posts.Count ||
                hull.Posts[station.Id]!=station || station.Artillery==direct ||
                !System.Linq.Enumerable.Contains(station.Options,weapon)))
                return new OpTrajectory(weapon,"op.mount");
            if ((station?.Hp ?? (direct ? hull.GunHp : hull.TurretHp))<=0 ||
                station?.Spec!=null && !hull.InstallationReady(station.RoomId))
                return new OpTrajectory(weapon,"op.mount");
            var pivot=source.World(station?.Pivot ?? (direct ? hull.GunPivot : hull.TurretPivot));
            double length=station?.Length ?? (direct ? hull.GunLength : hull.BarrelLength);
            double distance=source.Facing*(target.X-pivot.X);
            bool rear=distance<0 && (hull.Tactical || station!=null && direct && !station.InBow &&
                (station.Intercepts || station.Spec?.Turret==true));
            if (rear) distance=-distance;
            if (!double.IsFinite(distance) || !double.IsFinite(target.Y) || !double.IsFinite(lead) ||
                target.Y<0 || distance<=Epsilon || weather<RangeWeather.Calm || weather>RangeWeather.Rain)
                return new OpTrajectory(weapon,"op.arc");
            if (hull.Tactical && !station.Covers(rear)) return new OpTrajectory(weapon,"op.blindArc");
            if (distance>(station?.ReachFor(weapon) ?? RangeArmament.Reach(weapon))+length)
                return new OpTrajectory(weapon,"op.range");
            if (direct) return Direct(source,pivot,target,weapon,lead,field,station,rear);
            if (angle!=0 && angle!=38 && angle!=50 && angle!=65)
                return new OpTrajectory(weapon,"op.arc");
            double wind=(double)GunneryWeather.Acceleration(weather);
            if (angle!=0) return Arc(source,pivot,target,weapon,angle,wind,lead,field,station,rear);

            // Prefer a flatter arc for piercing and a steeper one for shells
            // that burst on contact. Raise the angle if the roof masks it.
            double preferred=weapon switch
            {
                RangeWeapon.Piercing => 34,
                RangeWeapon.HighExplosive => 56,
                RangeWeapon.Incendiary => 60,
                _ => 41
            };
            double start=preferred+Math.Min(6,distance/520)+
                .5*Math.Atan2(target.Y-pivot.Y,distance)*180/Math.PI;
            start=Math.Clamp(start,32,66);
            var shot=Arc(source,pivot,target,weapon,start,wind,lead,field,station,rear);
            if (shot.Valid) return shot;
            // A bow port is often masked above the tube. For automatic fire
            // try a flatter trajectory before raising it. Explicit elevation
            // orders have already returned and never bypass this obstruction.
            if(station?.Spec?.Bow==true && shot.Error=="op.blocked")
                for(double lower=Math.Ceiling(start)-1;lower>=Math.Max(24,source.Pitch+20);lower--)
                {
                    var flatter=Arc(source,pivot,target,weapon,lower,wind,lead,field,station,rear);
                    if(flatter.Valid) return flatter;
                }
            for (double higher=Math.Ceiling(start)+1;higher<=70;higher+=1)
            {
                var alternative=Arc(source,pivot,target,weapon,higher,wind,lead,field,station,rear);
                if (alternative.Valid) return alternative;
            }
            return shot;
        }

        private static OpTrajectory Arc(OpPose source,OpPoint pivot,OpPoint point,
            RangeWeapon weapon,double degrees,double wind,double lead,bool field,OpMount station,bool rear)
        {
            // Mirror elevation around the local vertical. World wind and
            // lead retain their signs when either combatant fires astern.
            double elevation=degrees+(rear ? source.Pitch : -source.Pitch);
            if (elevation<(source.Hull.Tactical ? station.MinElevation : 20) || elevation>78)
                return new OpTrajectory(weapon,"op.arc");
            var axis=new OpPoint(1,0).Rotated(degrees);
            int facing=rear ? -source.Facing : source.Facing;
            axis=new OpPoint(facing*axis.X,axis.Y);
            var muzzle=pivot+axis*(station?.Length ?? source.Hull.BarrelLength);
            if (muzzle.Y<=0 || facing*(point.X-muzzle.X)<=0)
                return new OpTrajectory(weapon,"op.arc");

            // Eliminate charge from x(t), y(t). The wind is world-fixed.
            // Translational motion of the firing platform is compensated by
            // the mount. The world launch tangent lies along the barrel.
            double slope=axis.Y/axis.X;
            double a=Gravity+wind*slope;
            double b=lead*slope;
            double c=point.Y-muzzle.Y-slope*(point.X-muzzle.X);
            double square=b*b-2*a*c;
            if (square<0) return new OpTrajectory(weapon,"op.arc");
            double t=(b+Math.Sqrt(square))/a;
            if (t<=Epsilon) return new OpTrajectory(weapon,"op.arc");
            var aim=point+new OpPoint(lead*t,0);
            double speed=(aim.X-muzzle.X-.5*wind*t*t)/(axis.X*t);
            if (!double.IsFinite(speed) || speed<=0)
                return new OpTrajectory(weapon,"op.arc");
            var velocity=axis*speed;
            double duration=(velocity.Y+Math.Sqrt(velocity.Y*velocity.Y+2*Gravity*muzzle.Y))/Gravity;
            var shot=new OpTrajectory(weapon,muzzle,velocity,new OpPoint(wind,-Gravity),
                duration,t,source.Pitch,aim,rear,spec:station?.Spec);
            return CheckLane(source,pivot,shot,field,station,rear);
        }

        private static OpTrajectory Direct(OpPose source,OpPoint pivot,OpPoint point,RangeWeapon weapon,
            double lead,bool field,OpMount station,bool rear)
        {
            double length=station?.Length ?? source.Hull.GunLength;
            bool plasma=weapon==RangeWeapon.Plasma;
            bool projectile=station?.Spec?.Solid==true;
            double reach=station?.ReachFor(weapon) ?? RangeArmament.Reach(weapon);
            double speed=plasma ? (double)RangeArmament.PlasmaSpeed : projectile ? 720 : reach;
            var delta=point-pivot;
            if ((plasma || projectile) && lead!=0)
            {
                // |target(t)-pivot| = barrel + speed*t.
                double a=speed*speed-lead*lead;
                double b=length*speed-delta.X*lead;
                double c=length*length-OpPoint.Dot(delta,delta);
                double square=b*b-a*c;
                if (a<=0 || square<0) return new OpTrajectory(weapon,"op.arc");
                point+=new OpPoint(lead*((Math.Sqrt(square)-b)/a),0);
                delta=point-pivot;
            }
            double distance=delta.Length-length;
            if (distance<=0 || delta.X*source.Facing*(rear ? -1 : 1)<=0) return new OpTrajectory(weapon,"op.arc");
            if (distance>reach+Epsilon) return new OpTrajectory(weapon,"op.range");
            var velocity=delta.Unit*speed;
            var muzzle=pivot+delta.Unit*length;
            double duration=reach/speed;
            if (velocity.Y<0) duration=Math.Min(duration,-muzzle.Y/velocity.Y);
            var shot=new OpTrajectory(weapon,muzzle,velocity,default,duration,
                distance/speed,source.Pitch,point,rear,spec:station?.Spec);
            double elevation=rear ? 180-shot.LocalAngle : shot.LocalAngle;
            if (!shot.Valid || elevation < -22 || elevation > 35)
                return new OpTrajectory(weapon,"op.arc");
            return CheckLane(source,pivot,shot,field,station,rear);
        }

        private static OpTrajectory CheckLane(OpPose source,OpPoint pivot,OpTrajectory shot,
            bool field,OpMount station,bool rear)
        {
            if (!Clear(source,pivot,shot,field,station))
                return new OpTrajectory(shot.Weapon,"op.blocked");
            if (!field) return shot;
            // Cover is known terrain. Clip even beyond the commanded
            // point so a missed beam cannot keep travelling through rock.
            if (!Sweep.Terrain(shot,out double t)) return shot;
            if (t<=Epsilon || t<shot.AimTime-Epsilon)
                return new OpTrajectory(shot.Weapon,"op.blocked");
            return new OpTrajectory(shot.Weapon,shot.Muzzle,shot.Velocity,shot.Acceleration,
                t,shot.AimTime,source.Pitch,shot.Target,rear,true,shot.Spec);
        }
    }
}
