using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        private sealed class Breach
        {
            private readonly Transform _face, _cut, _seal, _arc, _welding;
            private readonly SpriteRenderer[] _spall;
            private readonly SpriteRenderer _heat, _electrode;
            private bool _active, _working, _new, _closed;

            internal Breach(LongGunEffects fx, Transform view, Material flat, int index)
            {
                // Both structural states are durable like the existing chip
                // marks. Disabling F hides only the moving shower / torch.
                _face = Node(view, "Range opening " + index);
                _cut = Rupture(index).Finish(_face, "Range breach " + index, flat).transform;
                _seal = Doubler().Finish(_face, "Range seal " + index, flat).transform;
                _arc = Node(fx.Body, "Range spall " + index);
                _welding = Node(_arc, "Range welding " + index);
                _spall = fx.Pool(_arc, 13, Mask.Spark, 12);
                _heat = fx.SpriteView(_arc, Mask.Glow, 10);
                _electrode = fx.SpriteView(_welding, Mask.Glow, 13);
                Hide();
            }

            internal void Bind(RangeHazardBreach hole, bool working)
            {
                var face = hole.Face;
                var frame = BastionLocalBoundarySegment.FromFace(face);
                var a = new Vector2((float)frame.StartX * 3, (float)frame.StartDeck * 2);
                var b = new Vector2((float)frame.EndX * 3, (float)frame.EndDeck * 2);
                _face.localPosition = _arc.localPosition = (a + b) * .5f;
                _face.localRotation = _arc.localRotation = Quaternion.AngleAxis(PlateAngle(face), Vector3.forward);
                _face.localScale = new Vector3((a - b).magnitude * .438f, 1, 1);
                _new = hole.New;
                _closed = hole.Sealed;
                _working = working && hole.Open;
                _active = true;
                Visible(_face, true);
                Visible(_cut, hole.Open);
                Visible(_seal, !hole.Open);
            }

            internal void Hide()
            {
                _active = false;
                Visible(_face, false);
                Visible(_arc, false);
            }

            internal void Sample(float time, float age)
            {
                if (!_active) return;
                bool torch = _working || _closed && age < .41f;
                Visible(_welding, torch);
                if (!Visible(_arc, torch || _new && age < .84f)) return;
                var at = torch ? new Vector2(.51f * Mathf.Cos(4.4f * time), -.37f) : new Vector2(0, -.29f);
                float glow = torch ? .77f + .23f * Mathf.Cos(time * 51.1f) : Mathf.Clamp01(1 - age / .84f);
                Draw(_heat, at, 0, 3.13f, 2.43f,
                    torch ? new Color(.336f, .733f, 1, glow) : new Color(1, .249f, .041f, glow));
                if (torch)
                    Draw(_electrode, at, 0, .666f, .493f, White(1));

                for (int i = 0; i < _spall.Length; i++)
                {
                    float f = torch ? Mathf.Repeat(time * 2.64f + i * .394f, 1) : age * 1.53f - (i % 6) * .059f;
                    float vx = .237f * (i - 6);
                    float vy = .872f + (i % 3) * .37f;
                    float speed = torch ? .612f : 1;
                    var point = at + new Vector2(vx * f, f * (vy - f * 2.08f)) * speed;
                    float angle = Mathf.Atan2(vy - 4.16f * f, vx) * Mathf.Rad2Deg;
                    Draw(_spall[i], point, angle, torch ? .329f : .469f, .143f,
                        new Color(1, .578f + .263f * glow, .162f, f < 0 ? 0 : 1 - f));
                }
            }

            private static ShowcaseBatch Rupture(int seed)
            {
                var b = new ShowcaseBatch();
                b.Disc(0, -.27f, .679f, .349f, -4.18f, 0x3b3028, 11);
                for (int i = 0; i < 13; i++)
                {
                    float a = Mathf.PI * (i + .4f) / 13;
                    float r = .73f + .287f * Mathf.Abs(Mathf.Cos(seed + 4.33f * i));
                    float x = Mathf.Cos(a) * r;
                    float y = -.107f - Mathf.Sin(a) * r;
                    b.Line(x * .31f, -.26f, x, y, .039f, -4.212f, 0x12181a);
                    b.Triangle(x * .367f - .082f, -.212f, x * .367f + .113f, -.122f, x, y,
                        -4.231f, i % 3 == 2 ? 0x76624a : 0x2a2923);
                    b.Line(x * .42f, -.219f, x * .774f, y * .813f, .036f, -4.256f,
                        i % 2 == 0 ? 0xcf8845 : 0x8e8470);
                }
                b.Disc(-.024f, -.221f, .529f, .262f, -4.28f, 0x121616, 9);
                b.Disc(.045f, -.26f, .341f, .236f, -4.316f, 0x080d0e, 8);
                b.Line(-.56f, -.126f, -.28f, -.056f, .061f, -4.334f, 0xad9d80);
                b.Line(-.28f, -.056f, -.13f, -.213f, .064f, -4.352f, 0x72604b);
                b.Line(.35f, -.31f, .491f, -.128f, .044f, -4.36f, 0xb66534);
                return b;
            }

            private static ShowcaseBatch Doubler()
            {
                var b = new ShowcaseBatch();
                b.Plate(-.716f, -.59f, 1.432f, .682f, -4.39f, 0x242925, .076f);
                b.Plate(-.677f, -.537f, 1.354f, .593f, -4.433f, 0x837750, .061f);
                b.Plate(-.534f, -.46f, 1.068f, .421f, -4.487f, 0x433f31, .038f);
                for (int i = 0; i < 4; i++)
                {
                    float x = -.45f + i * .225f;
                    b.Line(x, -.419f, x + .182f, -.085f, .126f, -4.51f, 0xd39b44);
                    b.Disc(i % 2 == 0 ? -.584f : .584f, i < 2 ? -.451f : -.055f,
                        .054f, .062f, -4.52f, 0x242424, 6);
                    b.Disc(i % 2 == 0 ? -.594f : .574f, i < 2 ? -.432f : -.036f,
                        .03f, .036f, -4.54f, 0xc3b082, 6);
                }
                return b;
            }
        }
    }
}
