using System;

namespace BastionMarch.Simulation.Combat
{
    // Hull and running gear use hull axes. Bases use the trunnion as origin.
    // Barrel coordinates are relative to that same origin before elevation
    // and visual recoil. Mast coordinates start at the foot of the aerial.
    public enum OpSurface { Hull, Base, Barrel, Mast, Drive }

    // Closed counter-clockwise outlines in metres. Only the envelope carrying
    // the load matters here: the decoration, sights and jack are not armour.
    internal sealed class OpOutline
    {
        internal readonly OpPoint[] Points;
        internal readonly OpPoint[] Normals;

        internal OpOutline(params OpPoint[] points)
        {
            Points=points;
            Normals=new OpPoint[points.Length];
            var previous=points[^1];
            for(int i=0;i<points.Length;i++)
            {
                var edge=points[i]-previous;
                Normals[i]=new OpPoint(edge.Y,-edge.X).Unit;
                previous=points[i];
            }
        }

        // Available material behind a contact, up to the nearest exit.
        // On a silhouette corner there may be no material on this normal.
        internal double Depth(OpPoint hit,OpPoint normal)
        {
            double depth=double.PositiveInfinity;
            var previous=Points[^1];
            for(int i=0;i<Points.Length;i++)
            {
                var end=Points[i];
                double divisor=-OpPoint.Dot(normal,Normals[i]);
                if(divisor>1e-8)
                {
                    double t=OpPoint.Dot(previous-hit,Normals[i])/divisor;
                    var edge=end-previous;
                    double projection=OpPoint.Dot(hit-t*normal-previous,edge);
                    if(t>1e-8 && projection>=-1e-8 && projection<=OpPoint.Dot(edge,edge)+1e-8)
                        depth=Math.Min(depth,t);
                }
                previous=end;
            }
            return double.IsFinite(depth) ? depth : 0;
        }

        internal static readonly OpOutline Mast=new(
            new(-.407,0),new(.407,0),new(.407,.421),new(.07,.421),new(.07,2.45),
            new(-.07,2.45),new(-.07,.421),new(-.407,.421));
    }

    public sealed partial class OpMount
    {
        internal OpOutline Foot { get; private set; }
        internal OpOutline Tube { get; private set; }

        internal void BuildProfile(OpFrame frame)
        {
            if(Artillery)
            {
                // Pedestals scale with the frame. The tube has a separate
                // longitudinal scale so its lip is always exactly Length.
                double scale=Id!=0 ? .386 : frame is OpFrame.Tracked or OpFrame.Base ? .647 : .574;
                double height=Id==0 ? 1.24 : .94;
                OpPoint Base(double x,double y)=>new(x*scale,y*height/2.57);
                Foot=new OpOutline(
                    Base(-2.992,-2.57),Base(2.992,-2.57),Base(2.992,-2.32),
                    Base(2.35,-2.05),Base(.79,-.23),Base(.75,.31),Base(.37,.71),
                    Base(0,.81),Base(-.46,.65),Base(-.86,.24),Base(-1.59,-.3),
                    Base(-1.59,-.07),Base(-2.5,-.07),Base(-2.84,-.64),
                    Base(-2.73,-2.05),Base(-2.992,-2.32));
                OpPoint TubePoint(double x,double y)=>new(x*Length/10.5,y*scale);
                Tube=new OpOutline(
                    TubePoint(-1.4,-.4),TubePoint(4.5,-.5),TubePoint(5.7,-.41),
                    TubePoint(5.7,-.32),TubePoint(8.86,-.32),TubePoint(8.86,-.48),
                    TubePoint(10.5,-.48),TubePoint(10.5,.48),TubePoint(8.86,.48),
                    TubePoint(8.86,.32),TubePoint(5.7,.32),TubePoint(5.7,.41),
                    TubePoint(4.5,.5),TubePoint(-1.4,.4));
            }
            else if(Id==1)
            {
                Foot=new OpOutline(
                    new(-1.43,-.61),new(-.171,-.721),new(.532,-.341),new(.59,0),
                    new(.382,.491),new(-.36,.824),new(-1.43,.627));
                Tube=new OpOutline(
                    new(.19,-.169),new(.537,-.263),new(.62*Length,-.263),new(.62*Length,-.169),
                    new(Length-.72,-.169),new(Length-.72,-.266),new(Length,-.266),
                    new(Length,.266),new(Length-.72,.266),new(Length-.72,.169),
                    new(.62*Length,.169),new(.62*Length,.263),new(.537,.263),new(.19,.169));
            }
            else
            {
                Foot=new OpOutline(
                    new(-.67,-.68),new(.67,-.68),new(.67,-.51),new(.46,-.51),
                    new(.14,0),new(-.14,0),new(-.46,-.51),new(-.67,-.51));
                Tube=new OpOutline(
                    new(-.65,-.146),new(.42,-.146),new(1.24,-.115),new(1.24,-.064),
                    new(1.72,-.064),new(1.72,-.104),new(Length,-.104),new(Length,.104),
                    new(1.72,.104),new(1.72,.064),new(1.24,.064),new(1.24,.115),
                    new(.42,.178),new(-.65,.178));
            }
        }
    }

    public static partial class OperationBallistics
    {
        internal static double MastAngle(OperationHull hull) =>
            hull.MastUpright ? 0 : 68;

        // Transform a complete rigid outline once per query. No angular
        // sampling, ray marching or dependence on presentation frame rate.
        private readonly struct Placement
        {
            private readonly OpPoint _pivot, _x, _y;
            internal Placement(OpPoint pivot,double angle)
            {
                _pivot=pivot;
                _x=angle==0 ? new OpPoint(1,0) : new OpPoint(1,0).Rotated(angle);
                _y=new OpPoint(-_x.Y,_x.X);
            }
            internal OpPoint Vector(OpPoint local)=>local.X*_x+local.Y*_y;
            internal OpPoint Hull(OpPoint local)=>_pivot+Vector(local);
            internal OpPoint Local(OpPoint p)
            {
                var v=p-_pivot;
                return new OpPoint(OpPoint.Dot(v,_x),OpPoint.Dot(v,_y));
            }
        }

        private partial struct Sweep
        {
            private void Profile(OpOutline shape,Placement at,OpRole role,OpSurface surface,int id)
            {
                var previous=at.Hull(shape.Points[^1]);
                for(int i=0;i<shape.Points.Length;i++)
                {
                    var next=at.Hull(shape.Points[i]);
                    Test(previous,next,at.Vector(shape.Normals[i]),role,-1,id,surface,shape);
                    previous=next;
                }
            }

            internal void Equipment(OperationHull hull,OpMount own)
            {
                if(hull.Find(OpRole.Radio).Hp>0)
                    Profile(OpOutline.Mast,new Placement(MastBase(hull),MastAngle(hull)),
                        OpRole.Radio,OpSurface.Mast,-1);
                for(int i=0;i<hull.Posts.Count;i++)
                {
                    var post=hull.Posts[i];
                    if(post==own || post.Hp<=0) continue;
                    var role=post.Artillery ? OpRole.Turret : OpRole.Gun;
                    Profile(post.Foot,new Placement(post.Pivot,0),role,OpSurface.Base,i);
                    Profile(post.Tube,new Placement(post.Pivot,post.Angle),role,OpSurface.Barrel,i);
                }
            }
        }

        // The swept projectile and the firing gun must agree on obstacles.
        // Transform the segment into each part's frame for clearance tests.
        private static bool Obstructs(OpOutline shape,Placement at,OpPoint from,OpPoint to,double radius)
        {
            var a=at.Local(from);
            var b=at.Local(to);
            var previous=shape.Points[^1];
            foreach(var next in shape.Points)
            {
                if(Distance(a,b,previous,next)<radius-Epsilon) return true;
                previous=next;
            }
            return false;
        }

        private static bool BlockedByEquipment(OperationHull hull,OpMount own,
            OpPoint from,OpPoint to,double radius)
        {
            if(hull.Find(OpRole.Radio).Hp>0 &&
                Obstructs(OpOutline.Mast,new Placement(MastBase(hull),MastAngle(hull)),from,to,radius)) return true;
            for(int i=0;i<hull.Posts.Count;i++)
            {
                var post=hull.Posts[i];
                if(post==own || post.Hp<=0) continue;
                if(Obstructs(post.Foot,new Placement(post.Pivot,0),from,to,radius) ||
                    Obstructs(post.Tube,new Placement(post.Pivot,post.Angle),from,to,radius)) return true;
            }
            return false;
        }
    }
}
