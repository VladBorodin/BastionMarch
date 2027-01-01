using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            private Transform FitSide(Press m, Press symbols, SideLayout layout, OperationHull hull, bool owner)
            {
                // The observer's telescope knows the silhouette, frame and
                // external weapons. Only our own body can sample the room plan.
                if (owner)
                {
                    foreach (var lift in hull.Lifts) layout.Column(lift.X);
                    foreach (var room in hull.Rooms)
                    {
                        if (room.Role == OpRole.Engine && layout.Fix(room))
                            GearAccess(m, (float)room.Center.X, (float)room.Center.Y);
                        if (room.Role == OpRole.Hangar && layout.Fix(room))
                            Shutter(m, (float)room.Min.X, (float)room.Max.X, room.Y * Deck);
                        var spec = hull.Design?.Modern == true ? OpWeapons.For(room.Key) : null;
                        if ((room.Role == OpRole.Turret || spec?.Turret == true || spec?.Heavy == true) &&
                            room.Width >= 2 && layout.Fix(room))
                            BatteryWell(m, (float)room.Min.X, (float)room.Max.X, room.Y * Deck,
                                room.Key == 'T' || spec?.Heavy == true);
                    }
                    var pilot = hull.Find(OpRole.Helm);
                    if (layout.Fix(pilot))
                        Wheelhouse(m, (float)pilot.Min.X, (float)pilot.Max.X, pilot.Y * Deck);
                }
                else
                {
                    var pilot = layout.Fit(_width * .734f, _height - 3, 3, 1, 1);
                    if (pilot.width > 0) Wheelhouse(m, pilot.x * Pitch, pilot.xMax * Pitch, pilot.y * Deck);
                }

                layout.ReserveSignals();
                string text = hull.Design?.Marking ?? "";
                var sign = layout.Fit(_width * .69f, _height * .422f,
                    hull.Columns >= 18 ? 6 : 5, 2, 2);
                // Even when every straight panel is occupied, the centre
                // of the service trunk is reserved for an identity stencil.
                if (sign.width == 0)
                    sign = new RectInt(owner && hull.Lifts.Count > 0 ? hull.Lifts[0].X : hull.Columns / 2, 0, 1, 2);
                if (owner)
                    foreach (var lift in hull.Lifts)
                        if (sign.width > 1 || sign.x != lift.X) CableRun(m, (lift.X + .5f) * Pitch);
                var number = Register(m, symbols, sign, text, owner);

                var kit = layout.Fit(_width * .307f, _height * .716f, 4, 2, 2, 2);
                if (kit.width > 0) Rig(m, kit);

                var generator = owner ? hull.Find(OpRole.Generator) : null;
                var intake = layout.Fit(generator != null ? (float)generator.Center.X : _width * .218f,
                    3, 4, 2, 1);
                if (intake.width > 0) Radiator(m, intake);

                // Recessed power lines, with coupling boxes at both ends.
                // Long hulls receive one extra run on the opposite flank.
                for (int i = 0; i < (_width >= 60 ? 2 : 1); i++)
                {
                    var run = layout.Fit(_width * (i == 0 ? .363f : .802f),
                        i == 0 ? _height - 1 : 2, i == 0 ? 4 : 3, 1, 2);
                    if (run.width > 0) Manifold(m, run);
                }
                var cheek = layout.Fit(_width - 7, 3, 3, 2, 2);
                if (cheek.width > 0) Cheek(m, cheek);
                Signals(m);
                return number;
            }

            private void Signals(Press m)
            {
                for (int i = 0; i < 2; i++)
                {
                    float x = i == 0 ? .317f : _width - 2.778f;
                    m.Panel(x, .416f, x + .495f, 1.574f, 2.716f, Coal, .098f);
                    for (int k = 0; k < 3; k++)
                        m.Lamp(x + .094f, .584f + .298f * k, x + .39f, .823f + .298f * k,
                            2.746f, i == 0 ? 0xcd672a : Amber);
                }
            }

            private void CableRun(Press m, float x)
            {
                float high = _height - .497f;
                m.Panel(x - .865f, .497f, x + .867f, high, 1.997f, _shadow, .153f);
                m.Panel(x - .682f, .629f, x + .681f, high - .117f, 2.013f, Ink, .136f);
                for (int j = -1; j <= 1; j++)
                {
                    float a = x + j * .417f;
                    m.Bar(P(a, .764f), P(a, high - .264f), j == 0 ? .372f : .255f, 2.15f,
                        j < 0 ? 0x965437 : Steel, .087f);
                    m.Bar(P(a - .073f, .765f), P(a - .073f, high - .264f), .045f, 2.17f, Bare);
                }
                for (float y = 1.08f; y < high; y += 2.393f)
                {
                    m.Panel(x - .922f, y - .127f, x + .922f, y + .127f, 2.237f, Steel, .059f);
                    m.Stud(x - .785f, y, 2.254f, .056f);
                    m.Stud(x + .785f, y, 2.254f, .056f);
                }
                m.Panel(x - .954f, high - 1.536f, x + .954f, high - .094f, 2.368f, _shadow, .154f);
                Slats(m, x - .778f, high - 1.371f, x + .778f, high - .25f, 2.429f, 6);
            }

            private void BatteryWell(Press m, float l, float r, float y, bool main)
            {
                m.Panel(l + .107f, y + .128f, r - .103f, y + 1.824f, 1.944f, Coal, .24f);
                m.Panel(l + .219f, y + .239f, r - .22f, y + 1.731f, 2.028f, Press.Coated(_shadow), .17f);
                m.Bar(P(l + .41f, y + .39f), P(r - .633f, y + .39f), .058f, 2.087f, Bare);
                if (!main)
                {
                    Slats(m, l + .516f, y + .617f, r - 2.179f, y + 1.497f, 2.11f, 5);
                    m.Disk(r - 1.311f, y + 1.037f, .582f, 2.206f, Steel, 22, .051f, .204f);
                    m.Disk(r - 1.311f, y + 1.037f, .397f, 2.24f, Coal, 16);
                    m.Stud(r - 1.311f, y + 1.037f, 2.267f, .146f);
                    return;
                }
                OilStation(m, l, y, r - l);
                if (r - l > 7.4f)
                    Slats(m, l + 3.275f, y + .653f, r - 3.388f, y + 1.324f, 2.12f, 4);
                Chevrons(m, l + .516f, y + .708f, 4, .447f, 2.15f);
            }

            private void Shutter(Press m, float l, float r, float y)
            {
                m.Panel(l + .094f, y + .093f, r - .093f, y + 1.86f, 2.12f, Coal, .158f);
                float mid = (l + r) * .5f;
                for (int i = 0; i < 7; i++)
                {
                    float b = y + .208f + i * .203f;
                    m.Panel(l + .32f, b, r - .328f, b + .179f,
                        2.19f, i == 3 ? _stripe : i == 4 ? _shadow : Steel, .043f, .023f);
                }
                if (r - l > 4)
                {
                    m.Panel(mid - .157f, y + .117f, mid + .157f, y + 1.684f, 2.25f, Shade, .047f);
                    for (int j = -1; j <= 1; j += 2)
                        m.Stud(mid, y + .953f + .548f * j, 2.279f, .076f);
                }
                Chevrons(m, mid - .856f, y + 1.551f, 14, .213f, 2.261f);
                m.Lamp(l + .37f, y + 1.62f, l + .539f, y + 1.704f, 2.299f, Amber);
                m.Lamp(r - .537f, y + 1.62f, r - .361f, y + 1.704f, 2.299f, Amber);
            }

            private void Wheelhouse(Press m, float l, float r, float y)
            {
                // A raked armoured hood shields the single band of glass.
                m.Plate(2.033f, Coal, .21f, .058f, P(l + .143f, y + .303f),
                    P(l + .61f, y + 1.851f), P(r - .195f, y + 1.851f), P(r - .623f, y + .303f));
                m.Plate(2.151f, Press.Coated(_shadow), .18f, .06f, P(l + .304f, y + .392f),
                    P(l + .698f, y + 1.748f), P(r - .313f, y + 1.748f), P(r - .689f, y + .392f));
                int count = Mathf.Max(1, Mathf.RoundToInt((r - l - 1.3f) / 1.543f));
                MarchPort(m, l + .75f, y + .851f, count, (r - l - 1.277f) / count);
                m.Bar(P(l + .493f, y + 1.642f), P(r - .189f, y + 1.642f), .234f, 2.488f, _paint, .059f);
                m.Bar(P(l + .634f, y + .591f), P(r - .891f, y + .591f), .123f, 2.365f, _stripe);
            }

            private void GearAccess(Press m, float x, float y)
            {
                m.Plate(2.229f, _shadow, .32f, .052f, P(x - 1.242f, y - .732f), P(x - .965f, y + .676f),
                    P(x + .989f, y + .676f), P(x + 1.221f, y - .732f));
                if (_frame == OpFrame.Gravity)
                {
                    for (int j = -1; j <= 1; j++)
                    {
                        float c = x + j * .642f;
                        m.Panel(c - .298f, y - .511f, c + .292f, y + .543f, 2.304f, Coal);
                        for (int k = 0; k < 5; k++)
                            m.Tube(c - .206f, c + .203f, y - .352f + k * .181f, 2.38f, .083f, Rust);
                        m.Lamp(c - .042f, y - .369f, c + .042f, y + .381f, 2.53f, 0x9de7ca);
                    }
                    return;
                }
                if (_frame == OpFrame.Walker)
                {
                    for (int i = -1; i <= 1; i += 2)
                    {
                        var a = P(x + i * .841f, y - .526f);
                        var b = P(x + i * .156f, y + .412f);
                        m.Bar(a, b, .214f, 2.377f, Bare);
                        m.Bar(Vector2.Lerp(a, b, .427f), b, .33f, 2.429f, _stripe);
                        m.Stud(b.x, b.y, 2.572f, .087f);
                        m.Stud(a.x, a.y, 2.434f, .12f);
                    }
                    return;
                }
                m.Disk(x, y, .592f, 2.309f, Steel, 24);
                m.Disk(x, y, .461f, 2.369f, Ink, 24);
                m.Disk(x, y, .384f, 2.414f, _stripe, 12);
                m.Disk(x, y, .29f, 2.489f, Shade, 10);
                m.Stud(x, y, 2.52f, .119f);
                foreach (int side in new[] { -1, 1 })
                    m.Studs(P(x + .914f * side, y - .433f), P(x + .768f * side, y + .416f), 4, 2.39f);
            }
        }
    }
}
