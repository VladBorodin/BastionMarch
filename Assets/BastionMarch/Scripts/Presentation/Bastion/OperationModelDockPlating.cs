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
                        if (room.Role == OpRole.Hangar && layout.Fix(room) && !hull.FieldOps)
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
                AccessPanels(m, layout);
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
                float high = _height - .284f;
                // The exposed bus and the access ladder share the actual
                // lift axis. Their shoes run only inside this column.
                m.Recess(x - 1.261f, .236f, x + 1.259f, high, 2.273f, 1.962f,
                    .271f, .189f, Press.Coated(_shadow), Ink);
                for (int j = 0; j < 3; j++)
                {
                    float axis = x - .823f + j * .331f;
                    float width = j == 1 ? .317f : .224f;
                    int tint = j == 0 ? 0x9a6547 : j == 1 ? Bare : Steel;
                    m.Bar(P(axis, .497f), P(axis, high - .329f), width, 2.114f, tint, width * .381f);
                    m.Bar(P(axis - width * .217f, .531f), P(axis - width * .217f, high - .393f),
                        .035f, 2.122f, j == 0 ? 0xc98d5e : Rim);
                }
                for (int j = 0; j < 2; j++)
                {
                    float u = x + .158f + .714f * j;
                    m.Bar(P(u, .513f), P(u, high - .68f), .123f, 2.307f, Steel, .044f);
                }
                for (float y = .603f; y < high - 1.303f; y += .343f)
                    m.Tube(x + .166f, x + .894f, y, 2.312f, .044f, Bare);
                for (int deck = 0; deck < _hull.Decks - 1; deck++)
                {
                    float y = .682f + deck * Deck;
                    m.Panel(x - 1.371f, y - .194f, x + .16f, y + .181f, 2.398f,
                        Press.Coated(_paint), .101f, .054f);
                    m.Stud(x - 1.182f, y, 2.423f, .073f);
                    m.Stud(x - .037f, y, 2.423f, .073f);
                    m.Box(x - 1.006f, y - .083f, x - .257f, y + .094f, 2.411f, Shade);
                    m.Box(x - .947f, y - .04f, x - .327f, y + .044f, 2.421f, _stripe);
                    float pin = x + 1.137f;
                    m.Panel(pin - .164f, y - .221f, pin + .197f, y + .221f, 2.378f, Steel, .074f);
                    m.Lamp(pin - .043f, y - .112f, pin + .068f, y + .122f, 2.399f, Amber);
                }
                m.Panel(x - 1.302f, high - 1.462f, x + 1.309f, high - .024f, 2.46f,
                    Press.Coated(_paint), .191f, .079f);
                Slats(m, x - 1.097f, high - 1.234f, x + .579f, high - .211f, 2.502f, 5);
                m.Panel(x + .638f, high - 1.203f, x + 1.119f, high - .244f, 2.516f, Coal, .073f);
                for (int j = 0; j < 3; j++)
                {
                    float y = high - 1.057f + .259f * j;
                    m.Bar(P(x + .67f, y), P(x + .871f, y + .151f), .088f, 2.541f, _trim);
                    m.Bar(P(x + 1.065f, y), P(x + .871f, y + .151f), .088f, 2.541f, _trim);
                }
            }

            private void BatteryWell(Press m, float l, float r, float y, bool main)
            {
                m.Panel(l + .107f, y + .128f, r - .103f, y + 1.824f, 1.944f, Coal, .24f);
                m.Panel(l + .219f, y + .239f, r - .22f, y + 1.731f, 2.028f, Press.Coated(_shadow), .17f);
                m.Bar(P(l + .41f, y + .39f), P(r - .633f, y + .39f), .058f, 2.087f, Bare);
                if (!main)
                {
                    Slats(m, l + .516f, y + .617f, r - 2.179f, y + 1.497f, 2.11f, 5);
                    m.Turned(P(r - 1.311f, y + 1.037f), 24, (0, 2.178f, Ink), (.381f, 2.178f, Coal),
                        (.428f, 2.263f, Steel), (.518f, 2.266f, Bare), (.582f, 2.066f, Shade));
                    m.LoadPin(P(r - 1.311f, y + 1.037f), .22f, 2.21f, Steel);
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
                // The glass sits under a cantilevered visor. Small reflected
                // strips stay visible when the working lights go dark.
                m.Plate(2.031f, Coal, .217f, .068f, P(l + .099f, y + .184f),
                    P(l + .623f, y + 1.852f), P(r - .13f, y + 1.852f), P(r - .593f, y + .184f));
                m.Plate(2.177f, Press.Coated(_shadow), .22f, .078f, P(l + .213f, y + .269f),
                    P(l + .731f, y + 1.726f), P(r - .24f, y + 1.726f), P(r - .669f, y + .269f));
                int count = Mathf.Max(1, Mathf.RoundToInt((r - l - 1.3f) / 1.873f));
                float step = (r - l - 1.281f) / count;
                for (int i = 0; i < count; i++)
                {
                    float a = l + .811f + step * i, e = a + step - .067f;
                    m.Recess(a, y + .767f, e, y + 1.574f, 2.444f, 2.213f, .137f, .109f, Steel, Ink);
                    m.Box(a + .173f, y + .921f, e - .173f, y + 1.404f, 2.241f, 0x2d4445);
                    m.Lamp(a + .194f, y + .964f, e - .194f, y + 1.287f, 2.246f,
                        i % 3 == 1 ? 0x95673d : 0x785133);
                    m.Lamp(a + .192f, y + .956f, e - .181f, y + 1.083f, 2.266f, 0xf0b766);
                    m.Box(a + .165f, y + 1.284f, e - .184f, y + 1.352f, 2.281f, 0x73918c);
                    m.Plate(2.293f, 0x8c9985, 0, 0, P(a + .371f, y + 1.217f),
                        P(a + .543f, y + 1.355f), P(a + .732f, y + 1.355f), P(a + .569f, y + 1.217f));
                    m.Bar(P(a + .101f, y + 1.477f), P(e - .103f, y + 1.477f), .061f, 2.451f, Bare);
                    m.Stud(a + .066f, y + 1.132f, 2.457f, .04f);
                }
                m.Bar(P(l + .57f, y + 1.703f), P(r - .201f, y + 1.703f), .243f,
                    2.531f, Press.Coated(_paint), .072f);
                m.Bar(P(l + .591f, y + .493f), P(r - .811f, y + .493f), .193f, 2.355f, Shade, .039f);
                m.Box(l + .679f, y + .47f, r - .98f, y + .549f, 2.376f, _stripe);
                m.Studs(P(l + .697f, y + .313f), P(r - .913f, y + .313f),
                    Mathf.Max(2, Mathf.FloorToInt((r - l) * .81f)), 2.396f);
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
                        m.LoadPin(b, .14f, 2.482f, Steel);
                        m.LoadPin(a, .162f, 2.436f, Bare);
                    }
                    return;
                }
                // Recessed output flange, retaining ring, drive cover.
                m.Turned(P(x, y), 24, (0, 2.289f, Coal), (.231f, 2.291f, Shade),
                    (.278f, 2.361f, _stripe), (.339f, 2.361f, _stripe), (.379f, 2.308f, Ink),
                    (.422f, 2.328f, Shade), (.451f, 2.367f, Bare), (.549f, 2.357f, Steel),
                    (.609f, 2.294f, Shade), (.647f, 2.241f, Coal));
                m.LoadPin(P(x, y), .19f, 2.331f, Steel);
                for (int i = 0; i < 6; i++)
                {
                    var point = P(x, y) + Polar(i * Mathf.PI / 3) * .467f;
                    m.Stud(point.x, point.y, 2.39f, .047f);
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Bar(P(x + .888f * s, y - .543f), P(x + .766f * s, y + .471f),
                        .235f, 2.283f, Press.Coated(_paint), .054f);
                    m.Studs(P(x + .882f * s, y - .433f), P(x + .783f * s, y + .398f), 3, 2.316f);
                }
            }
        }
    }
}
