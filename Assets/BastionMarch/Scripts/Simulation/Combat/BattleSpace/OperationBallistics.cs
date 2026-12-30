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
        public OpPoint Muzzle { get; }
        public OpPoint Velocity { get; }
        public OpPoint Acceleration { get; }
        public double Duration { get; }
        public double AimTime { get; }
        public double Elevation { get; }
        public double LocalAngle { get; }
        public OpPoint Target { get; }
        public bool Instant => RangeArmament.Direct(Weapon) && Weapon!=RangeWeapon.Plasma;
        public OpPoint At(double age) => Muzzle+age*(Velocity+(.5*age)*Acceleration);
        public OpPoint Tangent(double age) => Velocity+age*Acceleration;

        internal OpTrajectory(RangeWeapon weapon,string error) : this()
        {
            Weapon=weapon;
            Error=error;
        }

        internal OpTrajectory(RangeWeapon weapon,OpPoint muzzle,OpPoint velocity,OpPoint acceleration,
            double duration,double aimTime,double pitch,OpPoint target)
        {
            Error=string.Empty;
            Weapon=weapon;
            Muzzle=muzzle;
            Velocity=velocity;
            Acceleration=acceleration;
            Duration=duration;
            AimTime=aimTime;
            Elevation=Math.Atan2(velocity.Y,Math.Abs(velocity.X))*180/Math.PI;
            LocalAngle=Elevation-pitch;
            Target=target;
        }
    }

    public static partial class OperationBallistics
    {
        private const double Epsilon=1e-8;
        private const double Gravity=(double)GunneryArc.Gravity;

        // The target and its estimated speed are the observer's order. No
        // access to the opposing hull, random source, stores or phase clock.
        public static OpTrajectory Aim(OpPose source,OpPoint target,RangeWeapon weapon,
            int angle=0,RangeWeather weather=RangeWeather.Calm,double lead=0)
        {
            var hull=source.Hull;
            if (hull==null || weapon<RangeWeapon.Standard || weapon>RangeWeapon.MachineGun)
                return new OpTrajectory(weapon,"op.mount");
            bool direct=RangeArmament.Direct(weapon);
            if ((direct ? hull.GunHp : hull.TurretHp)<=0)
                return new OpTrajectory(weapon,"op.mount");
            var pivot=source.World(direct ? hull.GunPivot : hull.TurretPivot);
            double distance=source.Facing*(target.X-pivot.X);
            if (!double.IsFinite(distance) || !double.IsFinite(target.Y) || !double.IsFinite(lead) ||
                target.Y<0 || distance<=Epsilon || weather<RangeWeather.Calm || weather>RangeWeather.Rain)
                return new OpTrajectory(weapon,"op.arc");
            if (distance>RangeArmament.Reach(weapon)+(direct ? hull.GunLength : hull.BarrelLength))
                return new OpTrajectory(weapon,"op.range");
            if (direct) return Direct(source,pivot,target,weapon,lead);
            if (angle!=0 && angle!=38 && angle!=50 && angle!=65)
                return new OpTrajectory(weapon,"op.arc");
            double wind=(double)GunneryWeather.Acceleration(weather);
            if (angle!=0) return Arc(source,pivot,target,weapon,angle,wind,lead);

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
            var shot=Arc(source,pivot,target,weapon,start,wind,lead);
            if (shot.Valid) return shot;
            for (double higher=Math.Ceiling(start)+1;higher<=70;higher+=1)
            {
                var alternative=Arc(source,pivot,target,weapon,higher,wind,lead);
                if (alternative.Valid) return alternative;
            }
            return shot;
        }

        private static OpTrajectory Arc(OpPose source,OpPoint pivot,OpPoint point,
            RangeWeapon weapon,double degrees,double wind,double lead)
        {
            if (degrees-source.Pitch<20 || degrees-source.Pitch>78)
                return new OpTrajectory(weapon,"op.arc");
            var axis=new OpPoint(1,0).Rotated(degrees);
            axis=new OpPoint(source.Facing*axis.X,axis.Y);
            var muzzle=pivot+axis*source.Hull.BarrelLength;
            if (muzzle.Y<=0 || source.Facing*(point.X-muzzle.X)<=0)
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
                duration,t,source.Pitch,aim);
            return Clear(source,pivot,shot) ? shot : new OpTrajectory(weapon,"op.blocked");
        }

        private static OpTrajectory Direct(OpPose source,OpPoint pivot,OpPoint point,RangeWeapon weapon,double lead)
        {
            double length=source.Hull.GunLength;
            bool plasma=weapon==RangeWeapon.Plasma;
            double speed=plasma ? (double)RangeArmament.PlasmaSpeed : RangeArmament.Reach(weapon);
            var delta=point-pivot;
            if (plasma && lead!=0)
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
            if (distance<=0 || delta.X*source.Facing<=0) return new OpTrajectory(weapon,"op.arc");
            if (distance>RangeArmament.Reach(weapon)+Epsilon) return new OpTrajectory(weapon,"op.range");
            var velocity=delta.Unit*speed;
            var muzzle=pivot+delta.Unit*length;
            double duration=RangeArmament.Reach(weapon)/speed;
            if (velocity.Y<0) duration=Math.Min(duration,-muzzle.Y/velocity.Y);
            var shot=new OpTrajectory(weapon,muzzle,velocity,default,duration,
                distance/speed,source.Pitch,point);
            if (!shot.Valid || shot.LocalAngle < -22 || shot.LocalAngle > 35)
                return new OpTrajectory(weapon,"op.arc");
            return Clear(source,pivot,shot) ? shot : new OpTrajectory(weapon,"op.blocked");
        }
    }
}
