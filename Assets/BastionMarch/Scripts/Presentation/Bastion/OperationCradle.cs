using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationWeapons
        {
            // Fixed on the cheek, with a pointer on the cradle. The bearing
            // stays on the trunnion even when the tube slides back through it.
            private static void Trunnion(Press m, float h, float r, OpWeaponSpec spec)
            {
                float hub = h * .49f;
                m.Turned(Vector2.zero, 36,
                    (.719f*hub, 3.813f, Coal), (.775f*hub, 3.838f, 0x625e50),
                    (.912f*hub, 3.838f, 0xb9ac8b), (.968f*hub, 3.818f, Ink));
                for (int i = 0; i < 36; i++)
                {
                    Vector2 ray = Polar(i * 10 * Mathf.Deg2Rad);
                    bool major = i % 3 == 0;
                    m.Bar(ray * ((major ? .744f : .804f) * hub), ray * (.923f * hub),
                        (major ? .041f : .023f) * hub, 3.851f, major && i % 9 == 0 ? 0x9e4724 : Ink);
                }
                // Grease nipple, retaining bracket and replaceable seals.
                m.Turned(Vector2.zero, 16, (0, 3.854f, CastMetal),
                    (.157f*hub, 3.854f, 0x99774d), (.21f*hub, 3.834f, Bare), (.255f*hub, 3.822f, Coal));
                m.Bar(P(-.085f*hub, -.074f*hub), P(.085f*hub, .074f*hub), .067f*hub, 3.86f, Ink);

                Vector2 V(float x, float y) => P(x * r, y * h);
                m.Pipe(3.127f, 0x342d24, .085f*h, V(-.757f, .292f), V(-.55f, .448f), V(-.281f, .448f));
                m.Pipe(3.14f, spec.Energy ? 0x91b3a5 : 0xb9844f, .037f*h,
                    V(-.757f, .302f), V(-.55f, .458f), V(-.281f, .458f));
                for (int k = 0; k < 2; k++)
                {
                    float u = -.53f + k*.176f;
                    m.Bar(V(u,.403f),V(u,.509f),.058f*h,3.151f,Bare);
                }
                m.Panel(-.72f*r, .077f*h, -.415f*r, .254f*h, 3.207f, Ink, .041f*h);
                for (int k = 0; k < 3; k++)
                {
                    float x = -.69f + k*.091f;
                    m.Box(x*r, .118f*h, (x+.064f)*r, .217f*h, 3.214f,
                        spec.Energy ? 0x80beaf : spec.Rotary ? 0xbe6939 : 0xe6c887);
                }
                m.Bar(V(-.722f,.244f),V(-.413f,.244f),.044f*h,3.221f,Steel);

                // A worn split stripe on the replaceable lower skirt.
                int tally = spec.Heavy ? 3 : spec.Artillery ? 2 : 1;
                for (int i = 0; i < tally; i++)
                {
                    float x = .46f + i*.061f;
                    m.Bar(V(x,-.353f),V(x+.041f,-.187f),.047f*h,3.17f,
                        i == 0 && spec.Heavy ? 0xba5125 : 0xe1cfa0);
                }
            }

            private static void SlideDetails(Press m, float l, float r, OpWeaponSpec spec)
            {
                // Inlaid wear strips and the deployed length scale are integral
                // to the moving mesh. A hit is projected on that same surface.
                int n = spec.Heavy ? 10 : 6;
                for (int i = 0; i < n; i++)
                {
                    float x = (.166f + i * .155f / n) * l;
                    m.Box(x, .472f*r, x+.005f*l, (i%3==0 ? .733f : .605f)*r, 3.705f,
                        i == n-1 ? 0xcf682b : 0xd7cfaf);
                }
                if (spec.Rotary || spec.Light) return;
                float strap = spec.Energy ? .619f : .4f;
                int rings = spec.Heavy ? 3 : 2;
                for (int i = 0; i < rings; i++)
                {
                    float x = l * (.767f + i * .024f);
                    m.Tube(x, x+l*.02f, 0, 3.392f, strap*r, i==0 ? Ink : i==1 ? 0xd5c49e : CastMetal);
                }
                if (spec.Energy) return;
                m.Bar(P(.492f*l,.289f*r),P(.76f*l,.289f*r),.066f*r,3.418f,0xccc6a7);
                for (int i = 0; i < 3; i++)
                {
                    float x = (.428f+i*.016f)*l;
                    m.Tube(x,x+.01f*l,0,3.47f,.486f*r,i==1?Steel:Shade);
                }
            }

            private sealed class Cradle
            {
                private readonly Transform _lever;
                private readonly float _span;
                private readonly bool _rotary;

                internal Cradle(Transform bearing, OpMount post, Material steel)
                {
                    var spec = post.Spec;
                    float h = (float)spec.Elevation;
                    _span = (float)post.Length;
                    _rotary = spec.Rotary;
                    float hub = .49f*h;
                    var m = new Press();
                    m.Plate(3.873f, Ink, .024f, 0,
                        P(.21f*hub,-.154f*hub), P(.964f*hub,0), P(.21f*hub,.154f*hub));
                    m.Plate(3.89f, 0xe68542, .015f, 0,
                        P(.265f*hub,-.091f*hub), P(.921f*hub,0), P(.265f*hub,.091f*hub));
                    m.Mount(bearing, "Trunnion index", steel);
                    if (spec.Energy) return;

                    float r = (float)OperationBallistics.BarrelRadius(post);
                    var handle = new Press();
                    handle.Panel(-.043f*_span,-.125f*r,.043f*_span,.125f*r,3.722f,Ink,.065f*r);
                    handle.Tube(-.032f*_span,.032f*_span,0,3.744f,.094f*r,CastMetal);
                    handle.Stud(.018f*_span,0,3.779f,.061f*r);
                    handle.Mount(bearing, "Return link", steel);
                    _lever = bearing.GetChild(bearing.childCount-1);
                    _lever.localPosition = P(.268f*_span,-.703f*r);
                }

                internal void Recoil(float slide, float age)
                {
                    if (!_lever) return;
                    float beat = _rotary ? .1f : .46f;
                    float returnStroke = age < beat*1.6f ? Mathf.Sin(Mathf.PI*Mathf.Clamp01(age/(beat*1.6f))) : 0;
                    Vector3 p = _lever.localPosition;
                    p.x = .268f*_span - .47f*slide + .026f*_span*returnStroke;
                    _lever.localPosition = p;
                }
            }
        }
    }
}
