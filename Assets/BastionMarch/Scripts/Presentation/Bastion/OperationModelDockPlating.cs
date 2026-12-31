using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            // The metalwork of the fixed fleet has authored absolute coordinates.
            // A yard-built hull instead gets one run of panels per actual deck.
            // Keep the decorative boxes inside the straight part of that deck.
            private void WorkshopDeck(Press m, OperationHull hull, bool owner, int deck, float left, float right)
            {
                float y = deck * Deck;
                m.Panel(left, y, right, y + Deck, 1.751f, _shadow, .073f);
                MarchStringer(m, left + .069f, right - .069f, y + .112f);
                if (!owner)
                {
                    Gallery(m, left, right, y, deck);
                    return;
                }

                foreach (var room in hull.Rooms)
                {
                    if (room.Y != deck) continue;
                    float l = (float)room.Min.X, r = (float)room.Max.X;
                    float x = (l + r) * .5f;
                    int finish = (room.X + deck) % 3 == 2 ? Steel : _paint;
                    m.Panel(l + .042f, y + .093f, r - .039f, y + 1.963f, 1.881f, finish, .108f);
                    m.Box(l + .209f, y + 1.834f, r - .222f, y + 1.886f, 1.897f, Bare);
                    m.Studs(P(l + .184f, y + .25f), P(r - .184f, y + .25f), room.Width * 4, 1.92f, .039f);
                    Wear(m, l + .27f, r - .33f, y + 1.792f, 1.963f, room.Width * 8);
                    for (int j = 0; j < 2; j++)
                    {
                        float seam = j == 0 ? l + .16f : r - .16f;
                        m.Stud(seam, y + 1.769f, 1.93f);
                        m.Panel(seam - .053f, y + .635f, seam + .053f, y + 1.326f, 1.989f, Shade, .039f);
                        m.Box(seam - .017f, y + .67f, seam + .012f, y + 1.267f, 2.013f, Bare);
                    }
                    if (room.Role == OpRole.Turret && room.Width >= 2)
                    {
                        OilStation(m, l, y, r - l);
                        Slats(m, l + .369f, y + .568f, l + 1.85f, y + 1.398f, 2.053f, 5);
                        continue;
                    }
                    if (room.Role is OpRole.Helm or OpRole.Command or OpRole.Radio or OpRole.Scouts)
                    {
                        MarchPort(m, l + .294f, y + 1.026f, room.Width * 2, (r - l - .502f) / (room.Width * 2));
                        m.Panel(l + .423f, y + .493f, r - .404f, y + .824f, 2.196f, Shade, .044f);
                        m.Box(l + .53f, y + .596f, r - .507f, y + .685f, 2.219f, _stripe);
                        continue;
                    }
                    if (room.Role == OpRole.Hangar)
                    {
                        m.Panel(l + .26f, y + .082f, r - .264f, y + 1.77f, 2.12f, Coal, .158f);
                        for (int i = 0; i < 7; i++)
                        {
                            float floor = y + .159f + i * .201f;
                            m.Panel(l + .421f, floor, r - .422f, floor + .182f,
                                2.16f, i == 5 ? _stripe : Steel, .043f, .023f);
                        }
                        Chevrons(m, x - .856f, y + 1.551f, 14, .213f, 2.261f);
                        m.Lamp(l + .37f, y + 1.62f, l + .539f, y + 1.704f, 2.299f, Amber);
                        m.Lamp(r - .537f, y + 1.62f, r - .361f, y + 1.704f, 2.299f, Amber);
                        continue;
                    }
                    for (int cell = 0; cell < room.Width; cell++)
                    {
                        float c = l + Pitch * (cell + .5f);
                        float mid = y + 1.036f;
                        switch (room.Role)
                        {
                            case OpRole.Vent when !_fans[1]:
                                WorkshopFan(m, c, mid);
                                break;
                            case OpRole.Engine:
                                GearAccess(m, c, mid);
                                break;
                            case OpRole.Battery:
                            case OpRole.Generator:
                            case OpRole.Vent:
                            case OpRole.Pump:
                                m.Panel(c - 1.124f, mid - .53f, c + 1.09f, mid + .558f, 1.999f, Shade, .12f);
                                Slats(m, c - .963f, mid - .408f, c + .947f, mid + .432f, 2.067f, 5);
                                m.Pipe(2.287f, Bare, .051f, P(c - 1.048f, mid - .269f), P(c - .866f, mid - .581f),
                                    P(c + .538f, mid - .581f), P(c + .753f, mid - .408f));
                                break;
                            case OpRole.Feed:
                            case OpRole.Fuel:
                                ServicePipe(m, c - 1.128f, c + .751f, mid + .077f);
                                break;
                            default:
                                ServiceDoor(m, c, mid, room.Role is OpRole.Magazine or OpRole.Gun);
                                break;
                        }
                    }
                }
            }

            private void WorkshopFan(Press m, float x, float y)
            {
                int i = _fans[0] ? 1 : 0;
                m.Panel(x - 1.165f, y - .773f, x + 1.165f, y + .773f, 2.26f, _shadow, .161f);
                m.Panel(x - 1.013f, y - .709f, x + 1.013f, y + .709f, 2.302f, Ink, .141f);
                var fan = new Press();
                Fan(fan, 0, 0, i == 0 ? 1 : -1);
                fan.Mount(_cover, "Operation ventilator " + i, _metal);
                var tr = _fans[i] = _cover.GetChild(_cover.childCount - 1);
                tr.localPosition = new Vector3(x, y, -.163f);
                tr.localScale = new Vector3(.71f, .71f, 1);
                for (int j = -2; j <= 2; j++)
                    m.Bar(P(x + j * .417f - .122f, y - .708f), P(x + j * .417f + .122f, y + .708f),
                        .049f, 2.821f, Bare, .011f);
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

            private void ServiceDoor(Press m, float x, float y, bool caution)
            {
                m.Panel(x - 1.167f, y - .621f, x + 1.167f, y + .604f, 2.001f, _shadow, .132f);
                m.Panel(x - 1.047f, y - .469f, x + 1.037f, y + .497f, 2.075f, _paint, .109f);
                m.Studs(P(x - .936f, y + .346f), P(x + .934f, y + .346f), 6, 2.113f);
                m.Pipe(2.153f, Bare, .048f, P(x - .362f, y - .079f), P(x - .247f, y + .076f),
                    P(x + .249f, y + .076f), P(x + .363f, y - .079f));
                if (caution) Chevrons(m, x - .703f, y - .436f, 8, .286f, 2.183f);
                else m.Box(x + .653f, y - .367f, x + .953f, y - .233f, 2.195f, 0xb18a5c);
            }
        }
    }
}
