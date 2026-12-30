using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private const int MarchKhaki = 0x7d7e63;
        private const int MarchRed = 0x9f4f30;
        private const int MarchPine = 0x586252;

        private static void MarchAft(Press m, Transform cover, FirstMarchBattery battery, Material steel,
            Transform[] fans)
        {
            // Rear sill, recessed tow rail and protected tail lamp.
            m.Panel(.06f, .12f, 47.96f, .83f, 1.99f, Coal, .17f);
            m.Panel(.09f, .38f, 7.64f, 1.94f, 2.03f, MarchPine, .206f);
            m.Panel(.08f, .42f, .62f, 1.87f, 2.15f, Steel, .13f);
            m.Panel(.15f, .86f, .52f, 1.77f, 2.19f, Ink, .08f);
            m.Lamp(.203f, 1.17f, .47f, 1.65f, 2.21f, 0xe56835);
            m.Box(.18f, 1.41f, .49f, 1.47f, 2.24f, Shade);
            Slats(m, .82f, .72f, 3.04f, 1.72f, 2.13f, 5);
            m.Pipe(2.26f, Bare, .101f, P(.35f, .56f), P(.49f, .34f), P(2.67f, .34f), P(2.86f, .57f));

            // Three filter cartridges under a removable cover, plumbed into
            // the longitudinal manifold with two distinct return lines.
            m.Panel(3.13f, .54f, 8.67f, 3.87f, 2.09f, Olive, .28f);
            m.Panel(3.36f, 1.41f, 8.23f, 3.65f, 2.15f, Coal, .19f);
            for (int i = 0; i < 3; i++)
            {
                float x = 3.55f + i * 1.51f;
                m.Panel(x, 1.51f, x + 1.26f, 3.49f, 2.23f, i == 0 ? 0x91623c : Steel, .19f, .076f);
                m.Box(x + .17f, 1.72f, x + .24f, 3.3f, 2.25f, Bare);
                for (int j = 0; j < 2; j++)
                {
                    float y = 1.87f + j * 1.13f;
                    m.Panel(x - .08f, y, x + 1.34f, y + .17f, 2.33f, Shade, .047f);
                    m.Studs(P(x + .046f, y + .075f), P(x + 1.21f, y + .075f), 2, 2.35f);
                }
                m.Box(x + .46f, 2.41f, x + .92f, 2.65f, 2.27f, Coal);
                m.Box(x + .53f, 2.48f, x + .84f, 2.56f, 2.28f, Chalk);
            }
            for (int i = 0; i < 2; i++)
            {
                float y = .90f + .246f * i;
                m.Pipe(2.43f, i == 0 ? Bare : 0xb1764b, .086f, P(3.33f, y), P(7.98f - i * .24f, y),
                    P(8.68f - i * .24f, y + .7f), P(8.68f - i * .24f, 4.32f));
            }

            m.Panel(8.56f, .44f, 14.7f, 3.87f, 2.11f, MarchKhaki, .19f);
            MarchHatch(m, 9.02f, 1.13f, 11.32f, 3.48f);
            MarchHatch(m, 11.55f, 1.13f, 13.89f, 3.48f);
            m.Studs(P(9.26f, 3.69f), P(13.81f, 3.69f), 8, 2.16f);
            Wear(m, 9.03f, 13.75f, 3.791f, 2.17f, 21);

            m.Panel(14.24f, .53f, 21.63f, 4.15f, 2.14f, MarchPine, .23f, .096f);
            if (battery.Vent != null)
                MarchCooling(m, cover, steel, fans);
            else Slats(m, 14.68f, 1.31f, 20.66f, 3.65f, 2.23f, 9);

            // A long shallow casing follows the descending rear shoulder.
            m.Panel(6.11f, 3.92f, 21.4f, 5.94f, 2.05f, MarchPine, .157f);
            m.Plate(2.17f, MarchKhaki, .29f, .071f, P(6.23f, 4.11f), P(6.23f, 5.51f),
                P(6.56f, 5.8f), P(13.41f, 5.8f), P(12.06f, 4.11f));
            Slats(m, 6.61f, 4.35f, 11.72f, 5.59f, 2.23f, 6);
            m.Bar(P(12.07f, 4.29f), P(13.13f, 5.63f), .129f, 2.26f, Ochre);
            m.Plate(2.18f, Olive, .36f, .063f, P(12.2f, 4.09f), P(13.55f, 5.8f),
                P(21.33f, 5.8f), P(21.33f, 4.09f));
            for (int i = 0; i < 3; i++)
            {
                float x = 13.64f + i * 2.31f;
                m.Panel(x, 4.34f, x + 2.09f, 5.55f, 2.24f, Steel, .127f);
                Slats(m, x + .16f, 4.51f, x + 1.94f, 5.39f, 2.31f, 4);
                m.Lamp(x + .35f, 4.23f, x + 1.74f, 4.28f, 2.26f, Amber);
            }
            m.Panel(12.05f, 5.89f, 21.59f, 7.94f, 2.08f, Olive, .189f);
            m.Panel(12.24f, 6.15f, 16.65f, 7.72f, 2.14f, Steel, .191f);
            Slats(m, 12.52f, 6.35f, 16.42f, 7.56f, 2.19f, 8);
            MarchPort(m, 17.02f, 6.53f, 3, 1.09f);
            m.Studs(P(17.13f, 7.69f), P(20.35f, 7.69f), 6, 2.21f);

            MarchStringer(m, 3.16f, 20.89f, 3.93f);
            MarchStringer(m, 12.14f, 20.89f, 5.94f);
            Skirts(m, 3.1f, 20.97f, 6);
        }

        private static void MarchCooling(Press m, Transform cover, Material steel, Transform[] fans)
        {
            m.Panel(14.53f, 1.01f, 20.91f, 3.86f, 2.20f, Coal, .24f);
            for (int j = 0; j < 2; j++)
            {
                float x = 16.16f + 3.03f * j;
                m.Disk(x, 2.39f, 1.327f, 2.24f, Steel, 44, .075f, .15f);
                m.Disk(x, 2.39f, 1.183f, 2.26f, Ink, 44);
                var fan = new Press();
                for (int i = 0; i < 10; i++)
                {
                    var r = Polar(i * Mathf.PI / 5);
                    var t = Left(r) * (j == 0 ? 1f : -1f);
                    fan.Plate(2.31f, 0x5e6459, .06f, .018f, r * .19f, r * .22f + t * .13f,
                        r * .99f + t * .44f, r * 1.129f + t * .046f);
                    m.Disk(x + 1.255f * r.x, 2.39f + 1.255f * r.y, .042f, 2.27f, Coal, 8);
                }
                fan.Mount(cover, "March cooling " + j, steel);
                fans[j] = cover.GetChild(cover.childCount - 1);
                fans[j].localPosition = P(x, 2.39f);
                m.Disk(x, 2.39f, .314f, 2.41f, Bare, 14, .048f, .13f);
                m.Disk(x, 2.39f, .205f, 2.43f, Shade, 12);
                m.Stud(x, 2.39f, 2.45f, .109f);
                m.Lamp(x - 1.19f, 1.109f, x - .63f, 1.187f, 2.45f, Amber);
            }
            for (int i = 0; i < 4; i++)
            {
                float y = 1.59f + i * .54f;
                m.Bar(P(14.59f, y), P(20.83f, y), .062f, 2.55f, Steel, .017f);
            }
            Chevrons(m, 14.86f, .76f, 12, .238f, 2.26f);
        }

        private static void MarchHatch(Press m, float x, float y, float right, float top)
        {
            m.Panel(x, y, right, top, 2.22f, Shade, .17f);
            m.Panel(x + .109f, y + .114f, right - .11f, top - .111f, 2.29f, MarchPine, .11f);
            Slats(m, x + .318f, top - .914f, right - .31f, top - .312f, 2.33f, 3);
            float mid = (x + right) * .5f;
            m.Pipe(2.42f, Bare, .058f, P(mid - .41f, y + .58f), P(mid - .307f, y + .72f),
                P(mid + .33f, y + .72f), P(mid + .43f, y + .58f));
            m.Studs(P(x + .228f, y + .27f), P(right - .228f, y + .27f), 3, 2.33f);
        }

        private static void MarchStringer(Press m, float x, float right, float y)
        {
            m.Panel(x, y - .08f, right, y + .093f, 2.51f, Steel, .054f, .027f);
            m.Box(x + .24f, y + .044f, right - .24f, y + .067f, 2.523f, Bare);
            m.Studs(P(x + .19f, y), P(right - .19f, y), Mathf.CeilToInt(right - x), 2.54f, .036f);
        }

        private static void MarchPort(Press m, float x, float y, int count, float step)
        {
            for (int i = 0; i < count; i++)
            {
                float a = x + i * step;
                m.Panel(a, y, a + step - .12f, y + .589f, 2.33f, Steel, .109f);
                m.Panel(a + .07f, y + .09f, a + step - .19f, y + .493f, 2.37f, Ink, .067f);
                m.Lamp(a + .162f, y + .179f, a + step - .264f, y + .38f, 2.414f,
                    i % 3 == 1 ? 0x9e6d3e : 0x675439);
                m.Lamp(a + .158f, y + .161f, a + step - .264f, y + .234f, 2.42f, Amber);
                m.Box(a - .027f, y + .472f, a + step - .099f, y + .54f, 2.45f, Bare);
            }
        }

        private static void MarchBow(Press m, Press stencil, FirstMarchBattery battery)
        {
            // Stagger the armour joints across decks. The broad name panel and
            // the two angled bands point into the nose above the main gun.
            m.Panel(23.41f, .29f, 44.91f, 3.94f, 2.02f, Steel, .165f);
            m.Panel(24, 3.85f, 41.92f, 5.94f, 2.03f, MarchPine, .164f);
            m.Panel(23.4f, 5.88f, 35.88f, 7.93f, 2.06f, Olive, .17f);
            m.Plate(2.16f, MarchKhaki, .45f, .08f, P(23.67f, .625f), P(23.67f, 4.93f),
                P(25.05f, 5.86f), P(34.56f, 5.86f), P(31.52f, .625f));
            m.Plate(2.17f, 0x686f58, .36f, .07f, P(31.68f, .625f), P(34.71f, 5.86f),
                P(37.56f, 5.86f), P(39.82f, 4.22f), P(39.82f, .625f));
            m.Studs(P(24.68f, 1.011f), P(30.90f, 1.011f), 9, 2.23f);
            m.Studs(P(25.25f, 5.621f), P(34.14f, 5.621f), 12, 2.21f);
            m.Bar(P(31.51f, .948f), P(34.26f, 5.67f), .133f, 2.23f, Bare, .04f);
            m.Bar(P(31.12f, .912f), P(33.81f, 5.586f), .324f, 2.26f, Ochre);
            m.Bar(P(30.75f, .918f), P(33.44f, 5.598f), .114f, 2.28f, Chalk);
            m.Pipe(2.31f, Steel, .072f, P(24.75f, 4.98f), P(24.95f, 4.78f),
                P(24.95f, 1.56f), P(24.75f, 1.36f));
            Mark24(stencil);
            Wear(m, 25.57f, 32.55f, 5.38f, 2.35f, 24);
            Wear(m, 25.62f, 30.39f, 1.66f, 2.37f, 15);

            MarchHatch(m, 34.67f, 1.25f, 36.88f, 3.38f);
            MarchHatch(m, 37.03f, 1.25f, 39.27f, 3.38f);
            m.Panel(39.61f, .85f, 42.64f, 3.71f, 2.24f, Steel, .26f);
            Slats(m, 39.88f, 1.29f, 42.34f, 3.39f, 2.32f, 9);
            m.Pipe(2.53f, Bare, .087f, P(42.89f, 3.56f), P(42.89f, 1.36f),
                P(42.44f, .9f), P(33.81f, .9f));
            for (int i = 0; i < 4; i++)
            {
                float x = 34.99f + i * 2.171f;
                m.Panel(x, .73f, x + .19f, 1.13f, 2.59f, Steel, .05f);
                m.Stud(x + .097f, 1.01f, 2.61f);
            }

            // Narrow, recessed bridge glazing above the angled cheek.
            m.Plate(2.26f, MarchPine, .42f, .079f, P(34.11f, 3.72f), P(35.26f, 5.72f),
                P(41.55f, 5.72f), P(41.85f, 5.48f), P(41.85f, 3.72f));
            if (battery.Helm != null)
                MarchPort(m, 35.27f, 4.57f, 6, 1.05f);
            else Slats(m, 35.27f, 4.57f, 41.3f, 5.15f, 2.31f, 3);
            m.Studs(P(34.88f, 4.09f), P(41.48f, 4.09f), 9, 2.31f);
            m.Panel(34.81f, 5.34f, 41.76f, 5.58f, 2.49f, Steel, .07f);
            MarchStringer(m, 35.36f, 44.72f, 3.79f);
            MarchStringer(m, 24.09f, 35.79f, 5.93f);
            m.Panel(24.09f, 6.11f, 28.41f, 7.74f, 2.14f, MarchPine, .136f);
            Slats(m, 24.33f, 6.32f, 28.13f, 7.56f, 2.18f, 6);
            MarchPort(m, 28.73f, 6.69f, 4, 1.04f);
            m.Panel(33.14f, 6.19f, 35.72f, 7.68f, 2.13f, Steel, .17f);
            m.Panel(33.28f, 6.35f, 35.53f, 7.54f, 2.21f, MarchKhaki, .19f);
            Chevrons(m, 33.67f, 6.87f, 6, .39f, 2.26f);
            m.Studs(P(33.55f, 6.59f), P(35.33f, 6.59f), 4, 2.25f);

            m.Panel(43.16f, 2.18f, 44.89f, 3.61f, 2.31f, Olive, .24f);
            m.Panel(43.33f, 2.42f, 44.79f, 3.37f, 2.36f, Shade, .18f);
            m.Tube(43.51f, 44.72f, 2.89f, 2.48f, .313f, Steel);
            m.Panel(44.51f, 2.49f, 44.84f, 3.28f, 2.81f, Ink, .085f);
            m.Lamp(44.64f, 2.59f, 44.817f, 3.18f, 2.83f, Glow);
            m.Box(44.61f, 2.881f, 44.863f, 2.941f, 2.84f, Shade);
            if (battery.Gun == null)
            {
                m.Panel(42.93f, .14f, 47.87f, 1.86f, 2.08f, Moss, .21f);
                Slats(m, 43.26f, .48f, 47.44f, 1.61f, 2.14f, 6);
            }
            Skirts(m, 23.88f, 42.9f, 6);
            MarchLift(m, stencil);
        }

        private static void MarchLift(Press m, Press stencil)
        {
            // The service spine protects the shaft. Its mark repeats the
            // foundry's rising sun and three quarry benches from machine 17.
            m.Panel(20.82f, .09f, 24.23f, 7.93f, 2.57f, Coal, .31f, .09f, .73f);
            m.Panel(21.024f, .23f, 24.06f, 7.84f, 2.65f, Steel, .229f, .07f);
            m.Panel(21.24f, 1.71f, 23.83f, 7.55f, 2.72f, 0x6a392a, .21f);
            m.Panel(21.39f, 1.86f, 23.68f, 7.39f, 2.77f, MarchRed, .18f);
            stencil.Disk(22.54f, 5.62f, .81f, 2.81f, Chalk, 36);
            stencil.Box(21.66f, 4.72f, 23.42f, 5.39f, 2.83f, MarchRed);
            for (int j = 0; j < 3; j++)
            {
                float y = 4.96f - j * .46f, w = .96f - j * .189f;
                stencil.Plate(2.84f, Chalk, 0, 0, P(22.54f - w, y + .289f),
                    P(22.54f + w, y + .289f), P(22.39f + w, y), P(22.69f - w, y));
            }
            stencil.Box(22.469f, 3.59f, 22.621f, 5.69f, 2.85f, MarchRed);
            stencil.Bar(P(21.934f, 3.68f), P(22.54f, 3.36f), .146f, 2.86f, Chalk);
            stencil.Bar(P(23.146f, 3.68f), P(22.54f, 3.36f), .146f, 2.87f, Chalk);
            for (int i = 0; i < 2; i++)
            {
                float x = 21.126f + i * 2.819f;
                m.Studs(P(x, .62f), P(x, 7.49f), 12, 2.69f, .056f);
            }
            Wear(m, 21.59f, 23.47f, 7.31f, 2.87f, 8);
            Wear(m, 21.73f, 23.42f, 5.19f, 2.89f, 7);
            Slats(m, 21.54f, .52f, 23.52f, 1.423f, 2.74f, 5);
        }

        private static void Mark24(Press m)
        {
            // Broken bridges and rubbed edges of a two-pass steel stencil.
            m.Plate(2.29f, Chalk, 0, 0, P(25.83f, 4.18f), P(26.19f, 4.57f),
                P(27.54f, 4.57f), P(27.97f, 4.18f));
            m.Box(25.83f, 3.78f, 26.28f, 4.182f, 2.3f, Chalk);
            m.Box(27.53f, 3.56f, 27.97f, 4.182f, 2.3f, Chalk);
            m.Plate(2.31f, Chalk, 0, 0, P(27.54f, 3.58f), P(27.97f, 3.58f),
                P(27.97f, 3.31f), P(27.13f, 2.91f), P(26.81f, 3.23f));
            m.Plate(2.31f, Chalk, 0, 0, P(26.7f, 3.172f), P(27.02f, 2.854f),
                P(26.31f, 2.49f), P(25.83f, 2.49f), P(25.83f, 2.71f));
            m.Box(25.83f, 1.92f, 26.28f, 2.5f, 2.32f, Chalk);
            m.Box(25.85f, 1.92f, 27.98f, 2.311f, 2.33f, Chalk);
            m.Plate(2.31f, Chalk, 0, 0, P(28.29f, 2.94f), P(29.48f, 4.57f),
                P(29.94f, 4.57f), P(28.81f, 2.94f));
            m.Box(28.29f, 2.56f, 30.54f, 2.966f, 2.32f, Chalk);
            m.Box(29.69f, 3.05f, 30.13f, 4.57f, 2.34f, Chalk);
            m.Box(29.69f, 1.92f, 30.13f, 2.479f, 2.34f, Chalk);
            Wear(m, 26.01f, 27.87f, 4.43f, 2.38f, 8);
            Wear(m, 28.39f, 30.19f, 2.72f, 2.38f, 7);
        }
    }
}
