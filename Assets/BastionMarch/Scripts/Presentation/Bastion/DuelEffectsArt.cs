using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class DuelEffects
    {
        // The nose of the tracer, the throat of the flame and the centre
        // of the scar all sit at their respective simulation coordinates.
        private static ShowcaseBatch Bolt()
        {
            var b = new ShowcaseBatch();
            b.Triangle(-6.34f, 0, -.38f, .227f, -.38f, -.227f, 0, 0x80391e);
            b.Triangle(-5.78f, .04f, -.41f, .163f, -.41f, -.186f, -.009f, 0xe66322);
            b.Disc(-.412f, 0, .396f, .231f, -.013f, 0x4f3425, 16);
            b.Disc(-.382f, .012f, .374f, .182f, -.017f, 0xf59638, 16);
            b.Triangle(-4.311f, 0, -.37f, .139f, -.37f, -.13f, -.022f, 0xffcb43);
            b.Triangle(-3.446f, 0, -.363f, .086f, -.363f, -.076f, -.027f, 0xfffbd6);
            b.Disc(-.396f, 0, .29f, .117f, -.031f, 0xffffe8, 14);
            b.Line(-.74f, -.161f, -.74f, .159f, .056f, -.036f, 0xffdc5c);
            return b;
        }

        private static ShowcaseBatch Jet()
        {
            var b = new ShowcaseBatch();
            // The broad pressure front breaks into a long central jet and
            // two shorter tongues. The muzzle end stays flush as it expands.
            b.Disc(.817f, 0, .832f, .686f, 0, 0xff8a30, 11);
            b.Triangle(.42f, -.534f, 6.74f, .14f, 1.08f, .674f, -.01f, 0xf87921);
            b.Triangle(.207f, .084f, 2.98f, 1.71f, 1.963f, -.036f, -.02f, 0xff8d2a);
            b.Triangle(.142f, -.067f, 2.14f, .041f, 3.65f, -1.49f, -.023f, 0xe67321);
            b.Triangle(1.19f, .16f, 4.93f, .965f, 2.36f, -.355f, -.027f, 0xffbf36);
            b.Triangle(1.51f, -.129f, 4.42f, -.817f, 2.66f, .071f, -.029f, 0xffce3e);
            b.Disc(.863f, 0, .854f, .444f, -.032f, 0xffde55);
            b.Triangle(.661f, -.411f, 5.85f, .086f, 1.017f, .441f, -.034f, 0xffdf55);
            b.Triangle(.116f, -.248f, 4.78f, .044f, .121f, .247f, -.041f, 0xfffbd0);
            b.Triangle(.058f, -.17f, 2.77f, .304f, .066f, .152f, -.046f, 0xffffff);
            return b;
        }

        private static ShowcaseBatch Scar()
        {
            var b = new ShowcaseBatch();
            b.Disc(0, 0, .64f, .749f, 0, 0x371e18, 11);
            for (int i = 0; i < 9; i++)
            {
                float a = i * (2 * Mathf.PI / 9);
                var along = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var side = new Vector2(-along.y, along.x) * .282f;
                var tip = along * (1.087f + (i * 3 % 5) * .293f);
                b.Triangle(side.x, side.y, tip.x, tip.y, -side.x, -side.y, -.009f,
                    i % 2 == 0 ? 0xffad31 : 0xec6023);
            }
            b.Disc(0, 0, .497f, .561f, -.017f, 0x67271b);
            b.Disc(0, .036f, .353f, .426f, -.021f, 0xffdf82, 8);
            b.Disc(.04f, .047f, .236f, .238f, -.024f, 0xffffe4, 8);
            return b;
        }

        // Soft gas, hot bloom and a tapered streak share one sprite sheet.
        // Leave transparent borders so reduced mip levels do not join masks.
        private Sprite _gas, _halo, _spark;
        private Texture2D _sheet;

        private void CreateMasks()
        {
            const int size = 128, width = size * 3;
            var pixels = new Color32[width * size];
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = 2 * (i + .5f) / size - 1, y = 2 * (j + .5f) / size - 1;
                float r = x * x + y * y;
                float cloud = Mathf.PerlinNoise(3 + 2.47f * x, 5 + 2.54f * y) * .71f +
                    Mathf.PerlinNoise(9 + 7.24f * x, 11 + 7.11f * y) * .29f;
                float mask = Mathf.Clamp01(1 - r * 1.118f);
                float billow = Mathf.SmoothStep(0, 1, (mask + cloud * 1.44f - .953f) * 1.52f);
                int p = i + j * width;
                pixels[p] = White(mask * (.18f + .82f * billow));
                pixels[p + size] = White(mask * Mathf.Exp(-5 * r));
                float core = Mathf.Clamp01(1 - Mathf.Abs(y) * (2.34f - 1.14f * x));
                pixels[p + 2 * size] = White(core * Mathf.Clamp01(mask * 4) * (.72f + x * .26f));
            }

            _sheet = new Texture2D(width, size, TextureFormat.RGBA32, true)
            {
                name = "Duel gases and sparks", hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            _sheet.SetPixels32(pixels);
            _sheet.Apply(true, true);
            _gas = Cut(0);
            _halo = Cut(1);
            _spark = Cut(2);

            static Color32 White(float a) => new(255, 255, 255, (byte)(255 * a));
            Sprite Cut(int column)
            {
                var cell = new Rect(column * size, 0, size, size);
                var sprite = Sprite.Create(_sheet, cell, new Vector2(.5f, .5f),
                    size, 0, SpriteMeshType.FullRect, Vector4.zero, false);
                sprite.hideFlags = HideFlags.DontSave;
                return sprite;
            }
        }
    }
}
