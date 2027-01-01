using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        private sealed partial class Press
        {
            // The rigid solid comes from the same closed contour as fire
            // clearance and hit testing. Press accepts convex plates, so slice
            // the mounting across its height and the barrel along its axis.
            // These outlines are monotone in the corresponding direction.
            internal void Casting(IReadOnlyList<OpPoint> profile, bool tube,
                float depth, int colour)
            {
                var levels = new SortedSet<double>();
                double Level(OpPoint p) => tube ? p.X : p.Y;
                foreach (var p in profile) levels.Add(Level(p));
                double start = levels.Min;
                foreach (double end in levels)
                {
                    if (start == end) continue;
                    Vector2 a = default, b = default, c = default, d = default;
                    bool found = false;
                    for (int i = 0, j = profile.Count - 1; i < profile.Count; j = i++)
                    {
                        var from = profile[j];
                        var to = profile[i];
                        if (Level(to) < Level(from)) (from, to) = (to, from);
                        if (Level(from) > start || Level(to) < end) continue;
                        Vector2 At(double level)
                        {
                            double t = (level - Level(from)) / (Level(to) - Level(from));
                            return P((float)(from.X + t * (to.X - from.X)), (float)(from.Y + t * (to.Y - from.Y)));
                        }
                        if (!found)
                        {
                            found = true;
                            a = At(start);
                            b = At(end);
                            continue;
                        }
                        c = At(end);
                        d = At(start);
                        break;
                    }
                    if (a == d) Plate(depth, colour, .42f, 0, a, b, c);
                    else if (b == c) Plate(depth, colour, .42f, 0, a, b, d);
                    else Plate(depth, colour, .42f, 0, a, b, c, d);
                    start = end;
                }
            }
        }

        internal sealed partial class OperationWeapons
        {
            private static Transform Seat(Transform parent, OpMount post, Material steel)
            {
                var m = new Press();
                var spec = post.Spec;
                float r = (float)OperationBallistics.SeatRadius(post), h = (float)spec.Elevation;
                m.Casting(post.BaseProfile, false, 2.96f, Shade);
                if (post.InBow)
                {
                    m.Panel(-1.37f, -.55f, -.32f, .571f, 3.04f, Moss, .119f);
                    Slats(m, -1.27f, -.38f, -.57f, .324f, 3.069f, 5);
                    m.Studs(P(-1.21f, .445f), P(-.721f, .445f), 3, 3.087f);
                    m.Bar(P(-1.26f, -.461f), P(-.621f, -.461f), .04f, 3.088f, CastMetal);
                }
                else
                {
                    m.Panel(-r, -h, r, -.83f * h, 3.063f, Bare, .039f);
                    m.Box(-.94f * r, -.974f * h, .94f * r, -.95f * h, 3.078f, Coal);
                    m.Studs(P(-.91f * r, -.912f * h), P(.91f * r, -.912f * h),
                        Mathf.CeilToInt(r * 4) + 2, 3.088f, .038f * h);
                    if (spec.Turret) TurretShell(m, r, h, spec);
                    else
                    {
                        // Armoured tripod with the feed channel between braces.
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var foot = P(side * r * .635f, -h * .785f);
                            m.Bar(foot, P(side * .198f, 0), .107f, 3.033f, Bare, .026f);
                            m.Stud(foot.x, foot.y, 3.06f, .047f);
                        }
                        m.Panel(-.145f, -.813f * h, .145f, -.1f, 3.047f, Steel, .044f);
                        for (float y = -.72f * h; y < -.1f; y += .094f)
                            m.Box(-.097f, y, .098f, y + .053f, 3.068f, spec.Energy ? Bare : CastMetal);
                    }
                }
                float hub = post.InBow ? .51f : spec.Turret ? h * .49f : .155f;
                m.Disk(0, 0, hub, 3.126f, Bare, 20, .018f, .122f);
                m.Disk(0, 0, hub * .836f, 3.16f, Ink, 20);
                m.Disk(0, 0, hub * .571f, 3.173f, Steel, 16, .014f, .073f);
                if (hub > .3f)
                    for (int j = 0; j < 12; j++)
                    {
                        var p = Polar(j * Mathf.PI / 6) * (hub * .72f);
                        m.Stud(p.x, p.y, 3.182f, hub * .079f);
                    }
                // The bearing cap is fixed to the seat. The slide moves
                // behind it, without carrying the trunnion back on recoil.
                float cap = .78f * hub;
                m.Disk(0, 0, cap, 3.766f, Bare, 20, .018f, .42f);
                m.Disk(0, 0, cap * .826f, 3.781f, Shade, 20);
                m.Stud(0, 0, 3.797f, cap * .416f);
                if (cap > .27f)
                    for (int j = 0; j < 6; j++)
                    {
                        var p = Polar(j * Mathf.PI / 3) * (cap * .694f);
                        m.Stud(p.x, p.y, 3.809f, cap * .078f);
                    }
                if (spec.Turret) Trunnion(m, h, r, spec);
                m.Mount(parent, "Operation ring", steel);
                return parent.GetChild(parent.childCount - 1);
            }

            private static void TurretShell(Press m, float r, float h, OpWeaponSpec spec)
            {
                Vector2 V(float x, float y) => P(x * r, y * h);
                int paint = spec.Energy ? 0x4e6361 : spec.Rotary ? Steel : Moss;
                m.Panel(-.753f * r, -.828f * h, .753f * r, -.645f * h, 3.026f, Ink, .028f);
                for (float x = -.69f * r; x < .70f * r; x += .137f)
                    m.Box(x, -.801f * h, x + .036f, -.693f * h, 3.038f, Bare);
                m.Plate(3.045f, paint, .22f, .048f,
                    V(-.84f, -.39f), V(-.824f, .31f), V(-.572f, .56f), V(.632f, .56f),
                    V(.81f, .212f), V(.81f, -.472f), V(.694f, -.608f), V(-.715f, -.608f));
                m.Bar(V(-.551f, .508f), V(.59f, .508f), .042f, 3.067f, Rim);
                m.Bar(V(.137f, .447f), V(.332f, -.56f), .054f, 3.067f, Coal);
                m.Bar(V(.161f, .447f), V(.356f, -.56f), .024f, 3.072f, Bare);
                m.Panel(-.776f * r, -.418f * h, -.28f * r, .313f * h, 3.091f, Steel, .105f);
                Slats(m, -.718f * r, -.272f * h, -.369f * r, .175f * h, 3.105f, spec.Heavy ? 6 : 4);
                m.Studs(V(-.679f, -.36f), V(-.392f, -.36f), 3, 3.11f, .029f * h);
                m.Panel(.399f * r, -.467f * h, .693f * r, .335f * h, 3.077f, Bare, .085f);
                m.Panel(.444f * r, -.393f * h, .661f * r, .283f * h, 3.101f, Shade, .046f);
                m.Box(.485f * r, .102f * h, .633f * r, .211f * h, 3.115f, spec.Energy ? 0x8cced2 : Amber);
                m.Stud(.554f * r, -.233f * h, 3.12f, .093f * h);
                if (!spec.Heavy) return;
                // Reinforced skirt and a separate strip of ablation plates.
                for (int i = 0; i < 10; i++)
                {
                    float x = (-.693f + .137f * i) * r;
                    m.Panel(x, -.623f * h, x + .123f * r, -.408f * h, 3.127f, i % 2 == 0 ? Olive : Steel, .04f);
                    m.Stud(x + .062f * r, -.52f * h, 3.14f, .058f);
                }
                m.Pipe(3.166f, CastMetal, .051f, V(-.74f, .272f), V(-.51f, .405f), V(-.246f, .405f));
            }

            private static void Ordnance(Transform parent, OpMount post, Material metal, Material flat)
            {
                var m = new Press();
                float length = (float)post.Length;
                float radius = (float)OperationBallistics.BarrelRadius(post);
                var spec = post.Spec;
                m.Casting(post.BarrelProfile, true, 3.196f, Ink);
                float rear = 0;
                foreach (var vertex in post.BarrelProfile) rear = Mathf.Min(rear, (float)vertex.X);
                string name;
                if (spec.Rocket)
                {
                    Launcher(m, length, radius, rear, spec);
                    name = spec.Height > 1 ? "Operation launch sleeve" : "Operation rocket pack";
                }
                else
                {
                    if (spec.Rotary)
                    {
                        Gatling(m, length, radius);
                        name = "Operation rotary cannon";
                    }
                    else if (spec.Energy)
                    {
                        bool plasma = post.Weapon == RangeWeapon.Plasma;
                        Projector(m, parent, flat, length, radius, plasma);
                        name = plasma ? "Operation plasma projector" : "Operation laser projector";
                    }
                    else
                    {
                        Cannon(m, length, radius, spec);
                        name = spec.Key == 'h' ? "Operation mortar" : spec.Flak ? "Operation flak" :
                            spec.Light ? "Operation belt gun" : spec.Heavy ? "Operation siege gun" : "Operation cannon";
                    }
                    float start = post.InBow ? .065f * length : rear + .039f * length;
                    m.Panel(start, -.923f * radius, .366f * length, .921f * radius,
                        3.597f, spec.Heavy ? Moss : Steel, radius * .461f, .042f, .367f);
                    m.Panel(.139f * length, -.612f * radius, .333f * length, .604f * radius,
                        3.635f, Coal, radius * .25f, .019f);
                    for (int j = 0; j < 5; j++)
                    {
                        float u = (.16f + .032f * j) * length;
                        m.Bar(P(u, -.408f * radius), P(u + .009f * length, .414f * radius),
                            .013f * length, 3.657f, j == 4 ? CastMetal : Bare);
                    }
                    if (spec.Heavy || spec.Turret)
                    {
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float y = side * radius * .752f;
                            m.Tube(start + .137f, .346f * length, y, 3.649f, .089f * radius, Bare);
                            m.Tube(.129f * length, .196f * length, y, 3.662f, .12f * radius, CastMetal);
                            m.Stud(.338f * length, y, 3.696f, .126f * radius);
                        }
                    }
                }
                if (!spec.Rocket) SlideDetails(m, length, radius, spec);
                m.Mount(parent, name, metal);
            }

            private static void Launcher(Press m, float l, float r, float back, OpWeaponSpec spec)
            {
                m.Panel(back + l * .043f, -.928f * r, l * .972f, .927f * r, 3.314f, Moss, .092f, .032f);
                int rows = spec.Height > 1 ? 1 : 3;
                for (int i = 0; i < rows; i++)
                {
                    float y = (i - (rows - 1) * .5f) * r * .594f;
                    m.Tube(back + .063f * l, .973f * l, y, 3.34f, r * .814f / rows, Bare);
                }
                foreach (float factor in new[] { back / l + .078f, .262f, .726f, .916f })
                {
                    float x = l * factor;
                    m.Panel(x, -.987f * r, x + l * .044f, .987f * r, 3.619f, Shade, .037f);
                    m.Stud(x + .022f * l, .44f * r, 3.643f, .031f);
                }
                m.Panel(.334f * l, -.608f * r, .685f * l, .597f * r, 3.617f, Olive, .051f);
                Chevrons(m, .393f * l, -.272f * r, 3, .46f * r, 3.651f);
            }

            private static void Gatling(Press m, float l, float r)
            {
                for (int i = -1; i <= 1; i++)
                {
                    float y = i * .544f * r;
                    m.Tube(.318f * l, l, y, 3.259f, .229f * r, i == 0 ? Bare : Steel);
                    m.Tube(.848f * l, .974f * l, y, 3.35f, .248f * r, Bare);
                }
                foreach (float u in new[] { .351f, .579f, .858f })
                {
                    float w = u < .4f ? .075f : .046f;
                    m.Panel(u * l, -.807f * r, (u + w) * l, .807f * r, 3.435f, Steel, .026f);
                    m.Box(u * l, -.468f * r, (u + w) * l, -.26f * r, 3.45f, CastMetal);
                    m.Box(u * l, .191f * r, (u + w) * l, .381f * r, 3.45f, Rim);
                }
            }

            private static void Projector(Press m, Transform parent, Material flat, float l, float r, bool plasma)
            {
                int ring = plasma ? CastMetal : 0x889d96;
                m.Tube(.297f * l, l, 0, 3.237f, .655f * r, Shade);
                m.Tube(.846f * l, .971f * l, 0, 3.257f, .774f * r, Steel);
                int n = plasma ? 8 : 4;
                for (int i = 0; i < n; i++)
                {
                    float x = (.384f + .385f * i / n) * l;
                    m.Tube(x, x + l * .201f / n, 0, 3.218f, r * .713f, ring);
                }
                m.Tube(.88f * l, .913f * l, 0, 3.316f, r * .773f, ring);
                var lens = new Press();
                int light = plasma ? 0x6abbd3 : 0xe3754c;
                lens.Box(.949f * l, -.563f * r, .971f * l, .563f * r, 3.639f, light);
                lens.Box(.97f * l, -.428f * r, .982f * l, .428f * r, 3.647f, Chalk);
                lens.Mount(parent, "Operation focusing lens", flat);
            }

            private static void Cannon(Press m, float l, float r, OpWeaponSpec spec)
            {
                bool mortar = spec.Key == 'h';
                m.Tube(.258f * l, l, 0, 3.224f, .487f * r, mortar ? Steel : Bare);
                m.Tube(.27f * l, .427f * l, 0, 3.243f, .72f * r, Steel);
                m.Tube(.426f * l, .483f * l, 0, 3.288f, .487f * r, CastMetal);
                m.Tube(.842f * l, .979f * l, 0, 3.277f, .771f * r, mortar ? Bare : Steel);
                m.Tube(.948f * l, .978f * l, 0, 3.29f, .779f * r, Bare);
                if (!mortar)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float x = l * (.853f + .032f * i);
                        m.Box(x, -.312f * r, x + .016f * l, .319f * r, 3.609f, Ink);
                    }
                }
                if (!spec.Heavy) return;
                for (int i = 0; i < 4; i++)
                {
                    float u = (.539f + .048f * i) * l;
                    m.Tube(u, u + .018f * l, 0, 3.271f, .49f * r, i == 3 ? CastMetal : Steel);
                }
            }
        }
    }
}
