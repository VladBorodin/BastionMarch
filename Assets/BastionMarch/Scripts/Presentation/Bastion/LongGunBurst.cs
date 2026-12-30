using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class LongGunEffects
    {
        internal sealed class Discharge
        {
            private readonly Transform _root;
            private readonly SpriteRenderer[] _jet, _core, _gas, _grit;
            private readonly SpriteRenderer _glow;

            internal Discharge(LongGunEffects fx)
            {
                _root = Node(fx.Body, "Long gun firing");
                _jet = fx.Pool(_root, 3, Mask.Flame, 12);
                _core = fx.Pool(_root, 3, Mask.Flame, 13);
                _gas = fx.Pool(_root, 9, Mask.Smoke, 9);
                _grit = fx.Pool(_root, 7, Mask.Spark, 14);
                _glow = fx.SpriteView(_root, Mask.Glow, 11);
                Visible(_root, false);
            }

            internal void Sample(Vector2 origin, Vector2 along, float degrees, float age)
            {
                if (!Visible(_root, age >= 0 && age < Lifetime)) return;
                _root.localPosition = origin;
                float light = Mathf.Clamp01(1 - age * 4.65f);
                Vector2 across = new(-along.y, along.x);
                Draw(_glow, along * 1.6f, degrees, 15, 11, new Color(1, .61f, .22f, light));
                for (int i = 0; i < _jet.Length; i++)
                {
                    // The side jets leave the two cheeks of the muzzle brake.
                    int side = i == 0 ? 0 : i == 1 ? 1 : -1;
                    float t = Mathf.Clamp01(1 - age * (side == 0 ? 5.85f : 7.72f));
                    Vector2 v = side == 0 ? along : across * side;
                    Vector2 mouth = side == 0 ? default : along * -.819f + v * .229f;
                    float width = (side == 0 ? 7.88f : 3.32f) * (.54f + .46f * t);
                    float height = (side == 0 ? 3.258f : 1.83f) * (1.32f - .32f * t);
                    float theta = degrees + side * 90;
                    Draw(_jet[i], mouth + v * (.432f * width), theta, width, height,
                        new Color(1, .46f, .056f, t));
                    Draw(_core[i], mouth + v * (.313f * width), theta, width * .73f, height * .552f,
                        new Color(1, .955f, .775f, Mathf.Clamp01(t * 1.68f)));
                }
                float f = age / Lifetime;
                float expansion = 1 - Mathf.Exp(-5 * f);
                for (int i = 0; i < _gas.Length; i++)
                {
                    int side = i % 3 - 1;
                    float spread = side * (.214f + (1.25f + i * .203f) * expansion);
                    float axial = side == 0 ? .561f + (2.1f + .448f * i) * expansion :
                        -.88f + (i * .38f - .391f) * expansion;
                    float radius = 1.03f + expansion * (2.3f + i * .24f) + 2.71f * f;
                    float shade = .473f + .061f * (i % 5);
                    float fade = Mathf.Clamp01(18 * f) * (1 - f) * (1 - f);
                    var drift = new Vector2(-1.64f * f, f * (1.17f + f * 3.7f));
                    Draw(_gas[i], along * axial + across * spread + drift, 137 * i + f * 70,
                        radius, radius * .861f, new Color(shade, shade * .94f, shade * .844f, fade * .88f));
                }
                for (int i = 0; i < _grit.Length; i++)
                {
                    var v = along * (8.3f + i * 2.33f) + across * (i % 2 == 0 ? -4.17f : 4.81f);
                    var p = v * age + new Vector2(0, -7.3f * age * age);
                    Draw(_grit[i], p, Mathf.Atan2(v.y - 14.6f * age, v.x) * Mathf.Rad2Deg,
                        1.16f, .108f, new Color(1, .834f, .403f, Mathf.Clamp01(1.43f - age * 4.3f)));
                }
            }
        }

        internal sealed class Burst
        {
            private readonly Transform _root;
            private readonly SpriteRenderer _glow;
            private readonly SpriteRenderer[] _fire, _dust, _spall;

            internal Burst(LongGunEffects fx)
            {
                _root = Node(fx.Body, "Long gun impact");
                _glow = fx.SpriteView(_root, Mask.Glow, 14);
                _fire = fx.Pool(_root, 6, Mask.Flame, 15);
                _dust = fx.Pool(_root, 10, Mask.Smoke, 13);
                _spall = fx.Pool(_root, 21, Mask.Spark, 16);
                Visible(_root, false);
            }

            internal void Sample(Vector2 point, float age)
            {
                if (!Visible(_root, age >= 0 && age < Lifetime)) return;
                _root.localPosition = point;
                float f = age / Lifetime;
                float heat = Mathf.Clamp01(1 - 2.81f * age);
                float rise = 1 - Mathf.Exp(-6.19f * f);
                float radius = 6.24f + 9.17f * rise;
                Draw(_glow, default, 0, radius, radius, new Color(1, .543f, .113f, heat));
                for (int i = 0; i < _fire.Length; i++)
                {
                    float angle = -32 + i * 41;
                    float a = angle * Mathf.Deg2Rad;
                    float length = (.735f + rise * 3.31f) * (1.86f + .24f * (i % 3));
                    var at = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (length * .333f);
                    Draw(_fire[i], at, angle, length, length * .676f,
                        new Color(1, .338f + .6f * heat, .073f + .518f * heat, heat));
                }
                // Follow the measured strike on either the roof or the flank.
                // Heavy flakes lose height while incandescent splinters fade.
                for (int i = 0; i < _spall.Length; i++)
                {
                    float vx = .542f + Mathf.Cos(i * 2.381f) * (3.25f + i % 7);
                    float vy = -1.279f + (i * 11 % 17) * .801f;
                    var p = new Vector2(vx * age, (vy - 9.79f * age) * age);
                    bool hot = i % 3 != 0;
                    float alpha = Mathf.Clamp01((hot ? .529f : .89f) * 4 - age * 4);
                    float angle = hot ? Mathf.Atan2(vy - 19.58f * age, vx) * Mathf.Rad2Deg : 114 * i + age * 492;
                    Draw(_spall[i], p, angle, hot ? .65f + heat : .65f, hot ? .163f : .442f,
                        hot ? new Color(1, .569f + .36f * heat, .204f, alpha) :
                            new Color(.234f, .176f, .123f, alpha));
                }
                for (int i = 0; i < _dust.Length; i++)
                {
                    float x = Mathf.Cos(i * 2.381f) * rise * (.57f + .393f * i) - .823f * f;
                    float y = (i % 4 - 1) * .971f * rise + (i % 3 + .8f) * 1.78f * f;
                    float diameter = .87f + 3.44f * rise + f * (2.61f + .337f * i);
                    float c = .188f + .067f * (i % 5);
                    Draw(_dust[i], new Vector2(x, y), 137 * i + f * 73, diameter, diameter * .913f,
                        new Color(c + heat * .56f, c * .9f + heat * .13f, c * .78f,
                            .966f * Mathf.Clamp01(1.45f * (1 - f))));
                }
            }
        }
    }
}
