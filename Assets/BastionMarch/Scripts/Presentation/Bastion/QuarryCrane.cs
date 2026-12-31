using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private static readonly Vector2 Hoist = P(1.164f, 1.429f);

        // Permanently fitted winch, hydraulic pack and front slew bearing.
        // The arm and wire belong to the operation, not to an unseen scout.
        internal static Transform ScoutHoist(Transform truck, Material steel, ReconSheet sheet = null)
        {
            var m = new Press();
            m.Panel(-2.154f, 1.238f, -.713f, 1.744f, .449f, Coal, .073f);
            m.Panel(-2.049f, 1.337f, -.818f, 1.711f, .563f, Ochre, .043f);
            for (int j = 0; j < 5; j++)
            {
                float x = -1.997f + j * .216f;
                m.Bar(P(x, 1.414f), P(x + .167f, 1.662f), .106f, .605f, Shade);
            }
            m.Panel(-.026f, .836f, .702f, 1.362f, .782f, Steel, .071f);
            m.Disk(.331f, 1.107f, .264f, .824f, Ochre, 16, .035f, .099f);
            m.Disk(.331f, 1.107f, .177f, .839f, Coal);
            m.Stud(.331f, 1.107f, .857f, .099f);
            m.Panel(.718f, 1.049f, 1.738f, 1.287f, .753f, Shade, .063f);
            m.Plate(.804f, Ochre, .253f, .034f, P(.834f, 1.199f), P(.993f, 1.554f),
                P(1.294f, 1.581f), P(1.516f, 1.181f));
            m.Disk(Hoist.x, Hoist.y, .187f, .857f, Shade, 16, .036f, .134f);
            m.Stud(Hoist.x, Hoist.y, .899f, .113f);
            m.Pipe(.832f, Rust, .035f, P(.563f, 1.149f), P(.815f, 1.149f), P(1.096f, 1.353f));
            if (sheet != null) return m.Print(truck, "Scout engineering kit", sheet);
            m.Mount(truck, "Scout engineering kit", steel);
            return truck.GetChild(truck.childCount - 1);
        }

        internal sealed partial class BridgeRig
        {
            private static readonly Vector2 Pivot = Hoist + P((float)(RangeIntel.StopWest - RangeIntel.GapWest), 0);
            private readonly Transform _span, _crane, _rope, _hook, _leg, _foot, _line, _roller;
            private readonly Transform[] _segments = new Transform[Bays];
            private readonly Transform[] _boom = new Transform[5];

            internal BridgeRig(Transform parent, Material steel)
            {
                Transform Part(Transform holder, string name, Press p)
                {
                    p.Mount(holder, name, steel);
                    return holder.GetChild(holder.childCount - 1);
                }

                _span = Node(parent, "Bridge truss");
                for (int i = 0; i < _segments.Length; i++)
                    _segments[i] = Part(_span, "Bridge bay " + (i + 1), Truss(i));

                _crane = Node(parent, "Bridge crane");
                for (int i = 0; i < _boom.Length; i++)
                    _boom[i] = Part(_crane, "Telescopic jib " + i, Jib(i));

                var wire = new Press();
                wire.Box(0, -.024f, 1, .024f, 10.316f, Ink);
                wire.Box(0, .003f, 1, .022f, 10.323f, Bare);
                _rope = Part(_crane, "Hoist rope", wire);
                _line = Part(_crane, "Return wire", wire);

                var hook = new Press();
                hook.Panel(-.173f, -.11f, .173f, .282f, 10.373f, Ochre, .068f);
                hook.Disk(0, .111f, .123f, 10.418f, Coal, 10);
                hook.Stud(0, .111f, 10.451f, .071f);
                hook.Pipe(10.49f, Bare, .042f, P(0, -.043f), P(0, -.154f),
                    P(.126f, -.154f), P(.176f, -.047f));
                _hook = Part(_crane, "Bridge hook", hook);

                var jack = new Press();
                jack.Panel(-.107f, -.108f, 1.058f, .109f, 9.95f, Bare, .039f);
                jack.Panel(-.08f, -.157f, .492f, .153f, 10.02f, Ochre, .067f);
                jack.Stud(0, 0, 10.054f, .083f);
                _leg = Part(_crane, "Outrigger", jack);
                var shoe = new Press();
                shoe.Panel(-.323f, -.132f, .316f, .076f, 10.081f, Steel, .053f);
                shoe.Stud(0, 0, 10.103f, .063f);
                _foot = Part(_crane, "Outrigger pad", shoe);

                var roller = new Press();
                roller.Panel(-1.38f, 0, -.26f, .106f, 7.18f, Coal, .026f);
                roller.Bar(P(-1.24f, .075f), P(-.82f, .47f), .1f, 7.22f, Ochre, .015f);
                roller.Bar(P(-.38f, .075f), P(-.82f, .47f), .1f, 7.22f, Ochre, .015f);
                roller.Disk(-.82f, .4f, .234f, 7.28f, Bare, 14, .02f, .085f);
                roller.Disk(-.82f, .4f, .164f, 7.31f, Shade, 14);
                roller.Stud(-.82f, .4f, 7.34f, .073f);
                roller.Bar(P(-.83f, .4f), P(-.055f, .06f), .037f, 7.26f, Steel);
                _roller = Part(parent, "Field hand winch", roller);
            }

            internal void Pose(float progress, bool manual)
            {
                float Ramp(float a, float b) => Mathf.SmoothStep(0, 1, (progress - a) / (b - a));
                // First the bundled bays tilt out of the roadside pocket.
                // Then each rigid bay slides on the previous one. The final
                // rotation seats the nose and leaves a flush running surface.
                float lift = Ramp(.088f, 1f / 3);
                float settle = Ramp(.822f, .915f);
                // Hand teams feed the bays horizontally over a roller shoe,
                // lowering the under-bracing only when the far end is seated.
                float angle = manual ? 0 : -90 + 94 * lift - 4 * settle;
                Visible(_roller, manual && progress > 0 && progress < 1);
                _span.localPosition = manual ? P(-Length * (1 - Ramp(0, .28f)), 0) : Vector2.zero;
                _span.localScale = new Vector3(1, manual ? .48f + .52f * Ramp(.77f, 1) : 1, 1);
                _span.localRotation = Turn(angle);
                Visible(_span, progress > 0);
                float offset = 0;
                for (int i = 1; i < _segments.Length; i++)
                {
                    float start = 1f / 3 + (i - 1) * .092f;
                    offset += PitchX * Ramp(start, start + .21f);
                    _segments[i].localPosition = P(offset, 0);
                }
                if (!Visible(_crane, !manual && progress > 0 && progress < 1)) return;

                float reach = Ramp(0, .056f) * (1 - Ramp(.937f, 1));
                Vector2 eye = Polar(angle * Mathf.Deg2Rad) * (Length - .273f);
                Vector2 tip = Vector2.Lerp(Pivot, P(eye.x, 3.93f + 1.142f * lift), reach);
                Vector2 v = tip - Pivot;
                float length = v.magnitude;
                Vector2 along = v.normalized;
                Quaternion rotation = Turn(Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
                float first = Mathf.Min(length, Sleeve);
                for (int i = 0; i < _boom.Length; i++)
                {
                    float slide = (length - first) * i / (_boom.Length - 1);
                    var part = _boom[i];
                    part.localPosition = Pivot + along * slide;
                    part.localRotation = rotation;
                    part.localScale = new Vector3(Mathf.Max(.001f, first / Sleeve), 1, 1);
                }

                // Both ropes are attached to the same moving hook block.
                float lower = Ramp(.044f, .088f) * (1 - Ramp(.915f, .96f));
                Vector2 pulley = Vector2.Lerp(tip - P(0, .32f), eye + P(0, .085f), lower);
                _hook.localPosition = pulley;
                Join(_rope, tip - P(.052f, 0), pulley - P(.068f, -.17f));
                Join(_line, tip + P(.046f, 0), pulley + P(.068f, .17f));
                Vector2 pad = Vector2.Lerp(P(-1.437f, .717f), P(-.598f, .137f), reach);
                Join(_leg, P(-1.477f, .837f), pad);
                _foot.localPosition = pad;
            }

            private static void Join(Transform part, Vector2 a, Vector2 b)
            {
                Vector2 v = b - a;
                part.localPosition = a;
                part.localRotation = Turn(Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
                part.localScale = new Vector3(v.magnitude, 1, 1);
            }

            private static Quaternion Turn(float degrees) => Quaternion.AngleAxis(degrees, Vector3.forward);

            private const float Sleeve = 1.97f;
            private static Press Jib(int i)
            {
                var m = new Press();
                float d = 10.211f - i * .258f;
                float r = .249f - i * .037f;
                m.Panel(0, -r, Sleeve, r, d, i == 0 ? Ochre : i % 2 == 0 ? Bare : Steel, .042f);
                m.Box(.193f, -.47f * r, Sleeve - .224f, .153f * r, d + .021f, Shade);
                m.Box(.187f, .526f * r, Sleeve - .244f, .687f * r, d + .042f, Chalk);
                m.Panel(Sleeve - .237f, -r - .031f, Sleeve - .031f, r + .031f,
                    d + .061f, i == 0 ? Coal : Ochre, .043f);
                m.Stud(Sleeve - .137f, 0, d + .082f, .062f);
                if (i == 0)
                {
                    m.Disk(0, 0, .242f, d + .086f, Steel, 16, .044f, .144f);
                    m.Stud(0, 0, d + .114f, .121f);
                    for (int j = 0; j < 5; j++)
                    {
                        float x = .393f + j * .227f;
                        m.Bar(P(x, -.157f), P(x + .13f, .094f), .094f, d + .074f, Amber);
                    }
                }
                if (i == 4)
                {
                    m.Disk(Sleeve, 0, .223f, d + .108f, Ochre, 16, .038f, .136f);
                    m.Disk(Sleeve, 0, .154f, d + .114f, Shade, 16);
                    m.Stud(Sleeve, 0, d + .131f, .089f);
                }
                return m;
            }
        }
    }
}
