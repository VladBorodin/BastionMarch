using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        // Compact direct-fire station on the forward step. The heavy upper
        // howitzer still has its entire elevation and recoil envelope.
        internal sealed class RangeStation
        {
            private readonly Transform _mount, _barrel, _slide, _feed, _lift;
            private readonly Transform _coils, _guns, _optics;
            private static readonly Vector2 Foot = P(-1.728f, -1.087f);

            internal RangeStation(Transform root, Material steel, Material flat)
            {
                _mount = Node(root, "Range mount");
                _mount.localPosition = RangeFx.Pivot;
                Transform Add(Transform holder, string label, Press part, bool stencil = false)
                {
                    part.Mount(holder, label, stencil ? flat : steel);
                    return holder.GetChild(holder.childCount - 1);
                }

                var m = new Press();
                // Braced cheek, access slot, slew ring and toothed wheel.
                m.Plate(2.44f, Shade, .72f, .061f,
                    P(-2.586f, -1.742f), P(-2.586f, -.901f), P(-2.191f, -.739f),
                    P(1.143f, -.739f), P(1.516f, -1.125f), P(1.516f, -1.742f));
                m.Panel(-2.49f, -1.564f, 1.393f, -.984f, 2.507f, MarchPine, .111f);
                m.Box(-2.309f, -1.281f, 1.241f, -1.091f, 2.551f, Ink);
                m.Studs(P(-2.271f, -1.422f), P(1.157f, -1.422f), 12, 2.578f);
                m.Panel(-1.314f, -1.124f, 1.366f, -.883f, 2.616f, Bare, .071f);
                m.Panel(-1.164f, -.941f, 1.18f, -.733f, 2.657f, Coal, .062f);
                for (int i = 0; i < 13; i++)
                {
                    float x = -1.083f + i * .171f;
                    m.Box(x, -.914f, x + .094f, -.799f, 2.682f, Steel);
                }
                m.Plate(2.819f, Steel, .307f, .075f, P(-1.077f, -.821f), P(-.616f, .276f),
                    P(-.327f, .489f), P(.38f, .489f), P(.742f, .137f), P(1.033f, -.821f));
                m.Panel(-.899f, -.787f, .939f, -.608f, 2.867f, Olive, .055f);
                m.Studs(P(-.741f, -.697f), P(.751f, -.697f), 6, 2.898f, .037f);
                m.Disk(0, 0, .619f, 2.941f, Bare, 24, .047f, .292f);
                m.Disk(0, 0, .522f, 2.966f, Coal, 24, .049f, .139f);
                m.Disk(0, 0, .338f, 2.992f, MarchPine, 20, .04f, .068f);
                m.Disk(0, 0, .206f, 3.014f, Ink, 16);
                m.Stud(0, 0, 3.031f, .123f);
                for (int j = 0; j < 9; j++)
                {
                    var r = Polar(j * 2 * Mathf.PI / 9) * .417f;
                    m.Stud(r.x, r.y, 3.008f, .043f);
                }
                m.Disk(Foot.x, Foot.y, .197f, 2.835f, Bare, 14, .033f, .147f);
                m.Stud(Foot.x, Foot.y, 2.861f, .091f);
                Add(_mount, "Range carriage", m);

                m = new Press();
                m.Panel(-1.411f, -.181f, 1.778f, .387f, 2.24f, Shade, .112f);
                m.Panel(-1.339f, -.127f, -.577f, .31f, 2.369f, Olive, .074f);
                Slats(m, -1.283f, -.043f, -.714f, .216f, 2.4f, 3);
                m.Panel(.541f, -.481f, 1.761f, .463f, 2.327f, MarchPine, .13f);
                m.Panel(.769f, -.255f, 1.56f, .234f, 2.372f, Ink, .06f);
                Chevrons(m, .858f, -.149f, 3, .252f, 2.407f);
                m.Studs(P(.776f, .339f), P(1.487f, .339f), 4, 2.404f, .042f);
                m.Tube(-.267f, .868f, .577f, 1.923f, .133f, Steel);
                m.Tube(.599f, .957f, .577f, 1.943f, .164f, Ink);
                m.Tube(.927f, .984f, .577f, 1.965f, .122f, 0x85beb0);
                m.Pipe(2.491f, Rust, .035f, P(-1.29f, .167f), P(-1.14f, .515f), P(-.269f, .515f));
                m.Disk(-1.145f, -.111f, .139f, 2.764f, Bare, 12, .023f, .121f);
                m.Stud(-1.145f, -.111f, 2.793f, .073f);
                _barrel = Add(_mount, "Range barrel", m);

                m = new Press();
                m.Tube(0, .984f, 0, 2.526f, .064f, Bare);
                m.Tube(.019f, .527f, 0, 2.526f, .121f, 0x946335);
                m.Tube(.412f, .54f, 0, 2.526f, .144f, Steel);
                _lift = Add(_mount, "Range elevating jack", m);
                _lift.localPosition = Foot;
                _slide = Node(_barrel, "Range carrier");
                m = new Press();
                m.Tube(.643f, 2.739f, 0, 1.839f, .341f, Steel);
                m.Tube(1.736f, 1.945f, 0, 1.872f, .389f, Bare);
                m.Tube(2.236f, 2.515f, 0, 1.876f, .37f, Ochre);
                m.Box(1.896f, .097f, 2.468f, .167f, 2.246f, Rim);
                Add(_slide, "Range sleeve", m);
                _optics = Add(_slide, "Range lens", Focus());
                _coils = Add(_slide, "Range coils", Coils());
                _guns = Add(_slide, "Range machine gun", Gun());
                m = new Press();
                for (int i = 0; i < 6; i++)
                {
                    float x = .727f + .137f * i;
                    m.Panel(x, -.432f, x + .099f, -.052f, 2.444f, 0xc78c44, .029f);
                    m.Box(x, -.276f, x + .1f, -.207f, 2.459f, Shade);
                }
                _feed = Add(_guns, "Range feed", m);
            }

            internal void Pose(RangeWeapon weapon, float degrees, float kick, bool visible)
            {
                if (!Visible(_mount, visible)) return;
                _barrel.localRotation = Quaternion.AngleAxis(degrees, Vector3.forward);
                bool kinetic = weapon == RangeWeapon.MachineGun;
                Visible(_guns, kinetic);
                Visible(_coils, weapon == RangeWeapon.Plasma);
                Visible(_optics, !kinetic && weapon != RangeWeapon.Plasma);
                _slide.localPosition = P(-kick, 0);
                _feed.localPosition = P(0, kick * .86f);
                Vector2 along = Polar(degrees * Mathf.Deg2Rad);
                Vector2 ram = along * -1.145f - Left(along) * .111f - Foot;
                _lift.localScale = new Vector3(ram.magnitude, 1, 1);
                _lift.localRotation = Quaternion.AngleAxis(Mathf.Atan2(ram.y, ram.x) * Mathf.Rad2Deg,
                    Vector3.forward);
            }

            private static Press Focus()
            {
                var m = new Press();
                m.Tube(2.456f, 5.031f, 0, 1.827f, .187f, Coal);
                for (int i = 0; i < 6; i++)
                {
                    float x = 2.594f + i * .198f;
                    m.Tube(x, x + .093f, 0, 1.851f, .335f - .011f * i, Bare);
                }
                m.Pipe(2.243f, 0x9b6235, .042f, P(2.416f, -.078f), P(2.762f, -.214f),
                    P(4.378f, -.214f), P(4.799f, .084f));
                m.Tube(3.849f, 4.609f, 0, 1.829f, .231f, MarchPine);
                m.Tube(4.056f, 4.232f, 0, 1.829f, .24f, Chalk);
                m.Tube(4.712f, 5.183f, 0, 1.83f, .33f, Steel);
                m.Tube(5.056f, 5.262f, 0, 1.83f, .354f, Bare);
                m.Tube(5.194f, RangeFx.Reach, 0, 1.83f, .312f, Coal);
                m.Tube(5.346f, RangeFx.Reach, 0, 1.89f, .211f, 0xb26637);
                return m;
            }

            private static Press Coils()
            {
                var m = new Press();
                m.Tube(2.403f, 5.158f, 0, 1.811f, .31f, Coal);
                for (int i = 0; i < 7; i++)
                {
                    float x = 2.569f + .347f * i;
                    m.Tube(x, x + .291f, 0, 1.825f, .37f, 0x537a78);
                    m.Tube(x, x + .194f, 0, 1.826f, .422f, 0xab6738);
                    m.Tube(x + .051f, x + .109f, 0, 1.826f, .428f, 0xce955c);
                }
                m.Panel(2.493f, -.083f, 5.21f, .097f, 2.281f, Steel, .052f);
                m.Studs(P(2.695f, .005f), P(4.879f, .005f), 7, 2.337f, .037f);
                m.Tube(5.006f, 5.264f, 0, 1.828f, .467f, Bare);
                m.Tube(5.221f, RangeFx.Reach, 0, 1.85f, .431f, Steel);
                m.Box(5.308f, -.221f, RangeFx.Reach, .221f, 2.312f, 0x72d9c1);
                return m;
            }

            private static Press Gun()
            {
                var m = new Press();
                for (int i = -1; i <= 1; i++)
                {
                    float y = .173f * i;
                    m.Tube(2.433f, RangeFx.Reach, y, 1.863f, .076f, Bare);
                    m.Tube(4.919f, 5.153f, y, 1.865f, .083f, Steel);
                }
                m.Tube(2.47f, 2.919f, 0, 1.87f, .334f, MarchPine);
                m.Tube(3.61f, 3.757f, 0, 1.87f, .305f, Shade);
                m.Tube(4.472f, 4.715f, 0, 1.87f, .296f, Steel);
                m.Tube(4.53f, 4.613f, 0, 1.87f, .309f, Ochre);
                return m;
            }
        }
    }
}
