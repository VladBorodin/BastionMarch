using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private static void Mantlet(Press m, float x, float y, bool beam)
        {
            if (!beam)
            {
                Cradle(m, x, y);
                return;
            }

            // Fixed port in the removable skin. The open view uses its own interior breech.
            m.Panel(x - 5.12f, y - .96f, x - .03f, y + .95f, 2.03f, Coal, .28f);
            m.Panel(x - 4.93f, y - .8f, x - .12f, y + .81f, 2.12f, Ink, .22f);
            m.Panel(x - 4.6f, y - .37f, x - .07f, y + .38f, 2.20f, Steel, .09f);
            m.Box(x - 4.5f, y + .21f, x - .22f, y + .29f, 2.21f, Bare);
            for (int dir = -1; dir <= 1; dir += 2)
            {
                var a = P(x - 4.76f, y + .595f * dir);
                var b = P(x - .46f, a.y);
                m.Bar(a, b, .16f, 2.29f, Rim, .045f);
                m.Bar(a, P(x - 2.5f, a.y), .29f, 2.35f, Steel, .05f);
                m.Panel(x - 2.78f, a.y - .17f, x - 2.48f, a.y + .17f, 2.41f, Rust, .05f);
                m.Stud(x - 2.64f, a.y, 2.42f, .059f);
            }
            m.Plate(2.48f, Olive, .49f, .065f,
                P(x - 5.28f, y - .63f), P(x - 5.28f, y + .57f),
                P(x - 4.88f, y + .91f), P(x - 3.02f, y + .91f),
                P(x - 2.89f, y - .50f), P(x - 3.31f, y - .88f), P(x - 4.97f, y - .88f));
            m.Panel(x - 1.27f, y - .78f, x - .05f, y + .83f, 2.52f, 0x76765E, .24f, .071f, .52f);
            m.Panel(x - 1.12f, y - .59f, x - .11f, y + .62f, 2.62f, Shade, .14f);
            m.Disk(x - .664f, y, .48f, 2.66f, Bare, 20, .052f, .11f);
            m.Disk(x - .664f, y, .375f, 2.73f, Coal, 16, .055f, .2f);
            m.Disk(x - .664f, y, .231f, 2.76f, Steel, 8, .03f, .1f);
            m.Stud(x - .664f, y, 2.81f, .091f);
            m.Studs(P(x - 4.88f, y + .74f), P(x - 3.25f, y + .74f), 5, 2.52f);
            Slats(m, x - 4.93f, y - .46f, x - 3.22f, y + .53f, 2.51f, 7);
            for (int i = 0; i < 5; i++)
            {
                float q = x - 2.32f + i * .203f;
                m.Panel(q, y - .37f, q + .111f, y + .37f, 2.34f, Bare, .043f, .018f);
                m.Box(q, y - .14f, q + .109f, y + .14f, 2.37f, 0xBB6732);
            }
        }

        private static void Cradle(Press m, float x, float y)
        {
            // Fixed shield and trunnion. A long undercut shows the cylinder returning
            // into the housing without moving the real muzzle or the compartment.
            m.Panel(x - 5.2f, y - .98f, x - .012f, y + .97f, 2.04f, Ink, .26f);
            m.Panel(x - 5.1f, y - .87f, x - .032f, y + .89f, 2.10f, Coal, .19f);
            m.Tube(x - 3.62f, x + .057f, y, 2.21f, .264f, Bare);
            m.Tube(x - 3.7f, x - 1.94f, y, 2.21f, .468f, Steel);
            m.Tube(x - 2.15f, x - 1.89f, y, 2.21f, .506f, 0x686D5E);
            m.Tube(x - 1.88f, x - 1.77f, y, 2.21f, .342f, Shade);
            m.Tube(x - .48f, x - .38f, y, 2.21f, .28f, Ochre);
            m.Tube(x - .34f, x + .057f, y, 2.21f, .456f, Steel);
            for (int i = 0; i < 5; i++)
            {
                float q = x - 3.53f + i * .249f;
                m.Tube(q, q + .114f, y, 2.21f, .50f, Shade);
            }
            m.Tube(x - 2.66f, x - .18f, y + .53f, 2.33f, .126f, Rim);
            m.Tube(x - 3.25f, x - 1.61f, y + .53f, 2.33f, .187f, Bare);
            m.Plate(2.72f, Moss, .26f, .055f,
                P(x - 5.24f,y + .12f), P(x - 4.82f,y + .89f), P(x - .84f,y + .89f),
                P(x - .21f,y + .668f), P(x - 2.88f,y + .25f), P(x - 4.51f,y + .12f));
            m.Panel(x - 4.92f, y - .35f, x - 2.68f, y + .45f, 2.73f, Shade, .16f);
            m.Disk(x - 4.10f, y, .76f, 2.78f, Bare, 24, .085f, .44f);
            m.Disk(x - 4.10f, y, .63f, 2.8f, Coal, 24);
            m.Disk(x - 4.10f, y, .48f, 2.88f, Olive, 10, .051f, .18f);
            m.Disk(x - 4.10f, y, .264f, 2.91f, Shade, 10);
            m.Disk(x - 4.10f, y, .17f, 2.94f, Bare, 8, .048f, .21f);
            for (int i = 0; i < 10; i++)
            {
                var q = P(x-4.1f,y) + Polar(i * Mathf.PI / 5) * .555f;
                m.Stud(q.x, q.y, 2.85f, .045f);
            }
            m.Studs(P(x - 3.3f, y + .75f), P(x - 1.16f, y + .75f), 5, 2.79f);
            m.Panel(x - 2.76f, y - .75f, x - .08f, y - .34f, 2.71f, Steel, .1f);
            Chevrons(m, x - 2.38f, y - .68f, 10, .30f, 2.73f);
        }

        private static void Barrel(Press m, float x, float muzzle, float y)
        {
            m.Panel(x - .04f, y - .63f, x + .24f, y + .63f, 1.4f, Coal, .085f, .045f, .92f);
            m.Tube(x - .03f, x + .35f, y, 1, .459f, Steel);
            m.Tube(x + .31f, x + .42f, y, 1, .47f, Shade);
            m.Tube(x + .41f, muzzle, y, 1, .264f, Bare);
            m.Tube(muzzle - .68f, muzzle - .576f, y, 1, .273f, Coal);
            m.Tube(muzzle - .54f, muzzle - .38f, y, 1, .273f, Ochre);
            m.Tube(muzzle - .34f, muzzle, y, 1, .421f, Shade);
            m.Tube(muzzle - .36f, muzzle - .264f, y, 1, .439f, Steel);
            // Slotted muzzle brake. The open channel keeps the launch anchor clear.
            foreach (int side in new[] { -1, 1 })
            {
                float q = y + side * .255f;
                m.Plate(1.40f, 0x555B50, .72f, .036f,
                    P(muzzle - .09f, q - .155f * side), P(muzzle + .84f, q - .155f * side),
                    P(muzzle + .74f, q + .181f * side), P(muzzle - .09f, q + .181f * side));
                m.Box(muzzle + .06f, q - .067f, muzzle + .41f, q + .058f, 1.417f, Ink);
                m.Bar(P(muzzle + .601f, q - .1f*side), P(muzzle + .53f, q + .119f*side), .071f, 1.429f, Bare);
            }
        }

        private static void Emitter(Press m, float x, float mouth, float y)
        {
            m.Panel(x - .03f, y - .72f, x + .46f, y + .66f, 1.33f, Steel, .16f, .058f, .84f);
            m.Panel(x + .28f, y - .47f, mouth, y + .47f, 1.40f, Coal, .15f, .036f, .88f);
            m.Panel(x + .42f, y - .23f, mouth - .03f, y + .23f, 1.45f, 0x7B583D, .12f);
            for (int i = 0; i < 4; i++)
            {
                float rib = x + .47f + i * .245f;
                m.Panel(rib, y - .365f, rib + .126f, y + .365f, 1.61f, Steel, .043f, .024f);
                m.Box(rib + .035f, y - .19f, rib + .092f, y + .19f, 1.65f, 0xA27645);
            }
            for (int dir = -1; dir <= 1; dir += 2)
            {
                float q = y + dir * .462f;
                m.Panel(x + .13f, q - .138f, mouth + .268f, q + .138f, 1.75f, Moss, .118f, .044f, .65f);
                m.Box(x + .4f, q - .028f, mouth + .07f, q + .031f, 1.78f, Bare);
                m.Stud(x + .31f, q, 1.8f);
            }
            m.Lamp(mouth - .11f, y - .27f, mouth, y + .27f, 1.78f, 0x87B2AC);
        }
    }
}
