using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        /// <summary>One field party, shown either on foot or aboard its carrier.
        /// Travel drives the running cycle. Only idle and work poses use presentation time.</summary>
        internal sealed class EngineerParty
        {
            private const float Stride = 1.4f;
            private const float Stance = .28f;

            internal static float AdvanceStride(float cycle, float travel, bool turn)
            {
                // Reflect around mid-stance when turning. The supporting ankle
                // must retain its position in the world even on this frame.
                if (turn) cycle = Stance - cycle;
                return Mathf.Repeat(cycle + Mathf.Abs(travel) / Stride, 1f);
            }

            private readonly Transform _root, _carrier, _door, _crew;
            private readonly Transform[] _wheels = new Transform[4];
            private readonly Sapper[] _team = new Sapper[3];

            internal static float HubX(int i) => (i - 1.5f) * 1.216f + (i < 2 ? -.109f : .109f);

            internal EngineerParty(Transform parent, Material steel, bool enemy, ReconSheet sheet = null)
            {
                _root = Node(parent, "Engineer detachment");
                _carrier = Node(_root, "Armoured carrier");
                Mount(_carrier, "Carrier hull", Carrier(enemy), steel, sheet);
                var door = new Press();
                door.Panel(-.38f, .66f, .39f, 1.596f, .82f, Steel, .081f, .026f);
                door.Panel(-.329f, .72f, .336f, 1.549f, .849f, enemy ? Rust : Moss, .069f, .021f);
                door.Box(-.206f, 1.317f, .201f, 1.405f, .874f, Ink);
                door.Box(-.164f, 1.329f, .173f, 1.369f, .891f, 0x80b2ac);
                door.Bar(P(.116f, 1.179f), P(.257f, 1.179f), .047f, .895f, Bare, .014f);
                for (int i = 0; i < 3; i++)
                    door.Panel(-.373f, .827f + i*.285f, -.291f, .901f + i*.285f, .91f, Bare, .023f);
                _door = Mount(_carrier, "Side hatch", door, steel, sheet);
                for (int i = 0; i < _wheels.Length; i++)
                {
                    _wheels[i] = Mount(_carrier, "Armoured hub " + i, Tire(enemy), steel, sheet);
                    _wheels[i].localPosition = P(HubX(i), .483f);
                }

                _crew = Node(_root, "Field engineers");
                for (int i = 0; i < _team.Length; i++)
                    _team[i] = new Sapper(_crew, steel, enemy, i, sheet);
            }

            internal void Hide() => Visible(_root, false);

            internal void Sample(bool foot, bool dismounted, bool working, float time, float pause,
                float x, int facing, float stride)
            {
                Visible(_root, true);
                if (Visible(_carrier, !foot))
                {
                    _door.localPosition = P(dismounted ? -.806f : 0, 0);
                    for (int i = 0; i < _wheels.Length; i++)
                        _wheels[i].localRotation = Turn(i*79 - facing*x/.483f*Mathf.Rad2Deg);
                }
                if (!Visible(_crew, foot || dismounted)) return;
                float running = foot && !working ? Mathf.Clamp01(1 - pause*7) : 0;
                for (int i = 0; i < _team.Length; i++)
                {
                    // Keep the three identities in their physical slots on a turn.
                    float station = (i - 1) * 1.025f * facing;
                    if (dismounted) station += .967f;
                    _team[i].Sample(station, time, running, working, stride + facing*i*.317f);
                }
            }

            private static Transform Mount(Transform parent, string name, Press p, Material steel, ReconSheet sheet)
            {
                if (sheet != null) return p.Print(parent, name, sheet);
                p.Mount(parent, name, steel);
                return parent.GetChild(parent.childCount - 1);
            }

            private static Quaternion Turn(float angle) => Quaternion.AngleAxis(angle, Vector3.forward);

            private static Press Carrier(bool enemy)
            {
                var m = new Press();
                int paint = enemy ? 0x89503c : MarchPine;
                m.Panel(-2.526f, .413f, 2.532f, .872f, .285f, Coal, .154f, .048f, .743f);
                m.Plate(.441f, Steel, .861f, .066f, P(-2.588f, .633f), P(-2.481f, 1.503f),
                    P(-2.126f, 1.862f), P(1.364f, 1.862f), P(2.404f, 1.244f),
                    P(2.638f, .821f), P(2.282f, .452f), P(-2.413f, .452f));
                m.Plate(.535f, paint, .105f, .048f, P(-2.48f, .936f), P(-2.4f, 1.454f),
                    P(-2.098f, 1.763f), P(1.322f, 1.763f), P(2.294f, 1.192f), P(2.397f, .936f));
                m.Panel(-2.218f, 1.744f, 1.503f, 1.874f, .622f, Bare, .044f, .017f);
                m.Plate(.641f, Coal, .322f, .031f, P(.449f,1.816f),P(.631f,2.097f),
                    P(1.359f,2.097f),P(1.683f,1.816f));
                m.Panel(.718f,1.903f,1.366f,2.041f,.693f,Ink,.038f);
                for (int i=0;i<3;i++)
                {
                    float x=.773f+i*.203f;
                    m.Box(x,1.944f,x+.141f,2.017f,.724f,0x679595);
                    m.Box(x,1.996f,x+.132f,2.01f,.73f,0xb7e1d7);
                }

                // Deck stowage, intake louvres and bundled trestle poles.
                for (int j=0;j<2;j++)
                {
                    float y=1.955f+j*.124f;
                    m.Tube(-1.908f,.347f,y,.515f,.06f,Bare);
                    for (int i=0;i<3;i++)
                    {
                        float x=-1.786f+i*.927f;
                        m.Tube(x,x+.107f,y,.524f,.076f,Shade);
                    }
                }
                m.Panel(-2.287f,1.082f,-1.403f,1.549f,.64f,Ink,.051f);
                Slats(m,-2.242f,1.133f,-1.461f,1.503f,.695f,5);
                m.Bar(P(-2.04f,1.733f),P(-2.372f,2.779f),.032f,.523f,Ink);
                m.Disk(-2.375f,2.784f,.046f,.556f,Ochre,8);
                m.Panel(-.427f,.603f,.425f,1.645f,.688f,Steel,.093f);
                m.Panel(-.364f,.666f,.364f,1.562f,.724f,Ink,.066f);
                for(int i=0;i<3;i++) m.Box(-.309f,.763f+i*.194f,.296f,.808f+i*.194f,.752f,Shade);
                m.Panel(-.392f,.352f,.382f,.41f,.825f,Bare,.022f);
                m.Bar(P(-.318f,.414f),P(-.318f,.607f),.045f,.824f,Steel);
                m.Bar(P(.318f,.414f),P(.318f,.607f),.045f,.824f,Steel);
                for(int i=0;i<2;i++)
                {
                    float x=i==0 ? -2.482f : .461f;
                    m.Panel(x,.944f,x+2.037f,1.059f,.72f,Shade,.047f);
                    m.Studs(P(x+.135f,1.008f),P(x+1.904f,1.008f),7,.772f,.028f);
                    float u=.604f+i*.286f;
                    m.Bar(P(u,1.163f),P(u+.194f,1.359f),.088f,.747f,Chalk);
                    m.Bar(P(u+.194f,1.359f),P(u,1.561f),.088f,.747f,Chalk);
                }
                m.Panel(1.288f,1.109f,1.826f,1.343f,.672f,Shade,.043f);
                m.Box(1.36f,1.158f,1.776f,1.289f,.71f,Ink);
                m.Box(1.394f,1.247f,1.71f,1.274f,.725f,Amber);
                m.Disk(2.432f,.953f,.118f,.75f,Ink);
                m.Disk(2.432f,.953f,.085f,.791f,Amber);
                m.Box(-2.519f,1.053f,-2.388f,1.191f,.708f,0xd94730);
                return m;
            }

            private static Press Tire(bool enemy)
            {
                var m = new Press();
                m.Disk(0,0,.472f,.82f,Ink,32,.038f,.263f);
                m.Disk(0,0,.368f,.856f,0x42413a,24,.031f,.076f);
                m.Disk(0,0,.299f,.895f,Bare,24,.027f,.071f);
                m.Disk(0,0,.226f,.936f,Shade,18,.021f,.06f);
                for (int i=0;i<18;i++)
                {
                    Vector2 d = Polar(i*Mathf.PI/9);
                    m.Bar(d*.421f,d*.486f,.086f,.867f,0x494941,.012f);
                    if (i%3==0)
                    {
                        m.Bar(d*.115f,d*.252f,.063f,.947f,Steel,.013f);
                        m.Stud(d.x*.207f,d.y*.207f,.977f,.035f);
                    }
                }
                m.Disk(0,0,.136f,.966f,enemy?Rust:Ochre,10,.019f,.067f);
                m.Stud(0,0,.988f,.074f);
                return m;
            }

            private sealed class Sapper
            {
                private readonly Transform _root, _body;
                private readonly Transform[] _thigh = new Transform[2], _calf = new Transform[2],
                    _shoe = new Transform[2], _upper = new Transform[2], _fore = new Transform[2];
                private readonly int _role;

                internal Sapper(Transform parent, Material steel, bool enemy, int role, ReconSheet sheet)
                {
                    _role = role;
                    _root = Node(parent, "Bridge crew " + role);
                    int coat = enemy ? 0x965341 : role == 1 ? 0x717854 : 0x566e64;
                    int band = enemy ? 0xe87546 : 0xe8a442;
                    var m = new Press();
                    m.Plate(.247f,coat,.096f,.017f,P(-.086f,-.044f),P(-.111f,.243f),
                        P(-.067f,.319f),P(.077f,.319f),P(.112f,.237f),P(.079f,-.036f));
                    m.Panel(-.116f,.023f,.118f,.082f,.26f,Coal,.014f,.004f);
                    m.Box(.034f,.037f,.105f,.068f,.274f,Bare);
                    m.Bar(P(-.065f,.28f),P(.08f,.095f),.048f,.273f,Shade);
                    m.Bar(P(-.06f,.274f),P(.078f,.105f),.024f,.28f,Chalk);
                    // Canvas pack and role-specific silhouette: radio, rope, or mattock.
                    m.Panel(-.215f,.065f,-.091f,.321f,.214f,Shade,.018f,.012f);
                    m.Panel(-.217f,.083f,-.107f,.242f,.239f,0x897755,.022f,.009f);
                    m.Box(-.179f,.073f,-.153f,.252f,.254f,Coal);
                    if (role == 0)
                    {
                        m.Bar(P(-.19f,.247f),P(-.247f,.603f),.011f,.224f,Coal);
                        m.Box(-.217f,.261f,-.183f,.29f,.236f,Amber);
                    }
                    else if (role == 1)
                    {
                        m.Disk(-.214f,.236f,.084f,.268f,Chalk,14,.01f,.023f);
                        m.Disk(-.214f,.236f,.052f,.271f,Ochre);
                        m.Disk(-.214f,.236f,.032f,.275f,Coal);
                    }
                    else
                    {
                        m.Bar(P(-.216f,-.011f),P(-.128f,.431f),.027f,.263f,Ochre,.005f);
                        m.Bar(P(-.217f,.408f),P(-.079f,.381f),.047f,.274f,Bare,.007f);
                    }
                    m.Panel(-.074f,.267f,.095f,.352f,.287f,Coal,.021f,.005f);
                    m.Panel(-.066f,.32f,.107f,.493f,.251f,0xb47c55,.036f,.011f);
                    m.Box(.081f,.375f,.126f,.408f,.268f,0xe2ac77);
                    m.Disk(.013f,.46f,.113f,.282f,Ink,16,.014f,.025f);
                    m.Disk(.013f,.475f,.104f,.303f,band,16,.013f,.023f);
                    m.Panel(-.107f,.426f,.158f,.469f,.318f,band,.012f,.004f);
                    m.Box(-.065f,.521f,.05f,.543f,.327f,Chalk);
                    m.Box(.026f,.389f,.126f,.438f,.33f,Ink);
                    m.Box(.074f,.403f,.122f,.429f,.339f,0x9bd6c3);
                    m.Disk(-.043f,.403f,.047f,.356f,Shade,9);
                    m.Disk(-.043f,.403f,.028f,.36f,Bare,8);
                    _body = Mount(_root,"Sapper jacket and equipment",m,steel,sheet);
                    for (int i=0;i<2;i++)
                    {
                        float z=i==0 ? .08f : .376f;
                        int color=i==0 ? Shade : coat;
                        _thigh[i]=Joint("Thigh",color,z,.112f,.243f,Steel);
                        _calf[i]=Joint("Gaiter",i==0?Coal:Shade,z+.021f,.097f,.243f,Steel);
                        _upper[i]=Joint("Sleeve",color,z+.067f,.106f,.183f,band);
                        _fore[i]=Joint("Glove",color,z+.096f,.083f,.183f,Coal);
                        var boot = new Press();
                        boot.Panel(-.055f,-.065f,.118f,.005f,z+.043f,Ink,.019f,.007f);
                        boot.Box(-.053f,-.061f,.109f,-.049f,z+.048f,Steel);
                        _shoe[i]=Mount(_root,"Work boot",boot,steel,sheet);
                    }

                    Transform Joint(string name, int cloth, float z, float w, float length, int cuff)
                    {
                        var bar = new Press();
                        bar.Disk(0,0,w*.51f,z,cloth,10,.006f,.02f);
                        bar.Panel(-w*.5f,-length,w*.5f,.014f,z+.004f,cloth,w*.22f,.01f);
                        bar.Box(-w*.43f,-length*.816f,w*.42f,-length*.638f,z+.012f,cuff);
                        bar.Disk(0,-length,w*.455f,z+.015f,cuff,10,.005f,.016f);
                        return Mount(_root,name,bar,steel,sheet);
                    }
                }

                internal void Sample(float station, float time, float running, bool working, float stride)
                {
                    _root.localPosition = new Vector3(station,0,-4.08f-_role*.075f);
                    float cycle = Mathf.Repeat(stride, 1f);
                    float pull = Mathf.Sin(time*5.7f + _role*1.41f);
                    float lean = working ? .16f+.048f*pull : .095f*running;
                    float hip = .486f - running*(.055f+.031f*Mathf.Cos(4*Mathf.PI*(cycle-Stance*.5f))) -
                        (working ? .098f+.043f*pull : 0);
                    _body.localPosition = P(0,hip);
                    _body.localRotation = Turn(-lean*109 + 1.31f*Mathf.Sin(time*3+_role));
                    for (int i=0; i<2; i++)
                    {
                        float side=i==0 ? -1 : 1;
                        float t = Mathf.Repeat(cycle + i*.5f, 1f);
                        // During stance the ankle moves back in local space by
                        // precisely the distance that the formation advances.
                        // Transfer has zero endpoint velocity in world space.
                        float q = Mathf.Clamp01((t-Stance)/(1-Stance));
                        float transfer = q*q*(3-2*q);
                        float dx = Stride*(Stance*.5f-t+transfer);
                        float arc = 4*q*(1-q);
                        float airborne = running*arc*arc;
                        float rest = side*(working ? .149f : .095f);
                        if (t <= Stance) rest = dx;
                        else if (t >= .5f && t <= .5f+Stance)
                            rest = (t < .5f+Stance*.5f ? -1 : 1)*.125f;
                        Vector2 boot = P(Mathf.Lerp(rest,dx,running), .065f+airborne*.16f);
                        Vector2 waist = P(side*.031f,hip);
                        Bend(_thigh[i],_calf[i],waist,boot,.243f,1);
                        _shoe[i].localPosition = boot;
                        _shoe[i].localRotation = Turn(airborne*(28*q-25));
                        Vector2 shoulder = P(lean*.53f,hip+.249f);
                        float swing = running*Mathf.Cos(2*Mathf.PI*(t+.11f));
                        Vector2 hand = working
                            ? P(.283f+.058f*pull+side*.044f,hip+.078f-.081f*pull)
                            : P(.114f-swing*.186f,hip-.025f+running*.129f+side*.02f);
                        Bend(_upper[i],_fore[i],shoulder,hand,.183f,-1);
                    }
                }

                // Solve equal-length links from hip to planted boot or shoulder
                // to glove. The two chains bend to opposite sides of the axis.
                private static void Bend(Transform upper, Transform lower, Vector2 start, Vector2 end,
                    float length, float sign)
                {
                    Vector2 half = (end-start)*.5f;
                    float h = Mathf.Sqrt(Mathf.Max(0,length*length-half.sqrMagnitude));
                    Vector2 pivot = start + half + Left(half.normalized)*(h*sign);
                    upper.localPosition = start;
                    lower.localPosition = pivot;
                    upper.localRotation = Turn(Mathf.Atan2(pivot.x-start.x,start.y-pivot.y)*Mathf.Rad2Deg);
                    lower.localRotation = Turn(Mathf.Atan2(end.x-pivot.x,pivot.y-end.y)*Mathf.Rad2Deg);
                }
            }
        }
    }
}
