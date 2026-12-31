using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        internal sealed partial class OperationSkin
        {
            private void Radiator(Press m, RectInt area)
            {
                float l = area.x * Pitch, r = area.xMax * Pitch;
                float b = area.y * Deck, t = area.yMax * Deck;
                float cy = (t + b) * .5f;
                bool high = area.height > 1, wide = area.width >= 3;
                int count = area.width > 1 ? 2 : 1;
                float scale = high ? 1.218f : .674f;
                float center = wide ? l + (high ? 3.14f : 2.195f) : (l + r) * .5f;
                float end = wide ? center * 2 - l : r;
                m.Panel(l + .107f, b + .197f, r - .103f, t - .133f, 2.061f,
                    Press.Coated(_shadow), high ? .542f : .197f, .085f);
                m.Panel(l + .231f, b + .317f, end - .197f, t - .264f, 2.151f, Ink, .27f);
                for (int j = 0; j < count; j++)
                {
                    float x = center + (j - (count - 1) * .5f) * 2.184f * scale;
                    m.Disk(x, cy, 1.061f * scale, 2.212f, Steel, 32, .049f, .091f);
                    var rotor = new Press();
                    Fan(rotor, 0, 0, j == 0 ? 1 : -1);
                    rotor.Mount(_cover, "Operation ventilator " + j, _metal);
                    _fans[j] = _cover.GetChild(_cover.childCount - 1);
                    _fans[j].localScale = new Vector3(scale, scale, 1);
                    _fans[j].localPosition = P(x, cy);
                }
                int bars = high ? 6 : 4;
                for (int i = 0; i < bars; i++)
                {
                    float x = Mathf.Lerp(l + .43f, end - .839f, (float)i / (bars - 1));
                    m.Bar(P(x, b + .282f), P(x + .454f, t - .295f), .059f,
                        2.686f, Bare, .014f);
                }
                if (wide)
                {
                    Slats(m, end + .139f, b + .49f, r - .437f, t - .543f, 2.274f, high ? 10 : 5);
                    float signal = r - .732f;
                    m.Box(end + .448f, t - .455f, signal, t - .343f, 2.321f, _stripe);
                    m.Lamp(signal - .403f, t - .455f, signal, t - .341f, 2.351f, Amber);
                }
                if (!high) return;
                m.Pipe(2.729f, 0x9b6244, .103f, P(l + .137f, cy + .98f), P(l + .137f, cy - 1.24f),
                    P(l + .659f, b + .22f), P(r - .681f, b + .22f), P(r - .18f, cy - 1.19f));
                for (float x = l + 1.07f; x < r - 1; x += 2.613f)
                    m.Panel(x, b + .076f, x + .126f, b + .402f, 2.798f, Bare, .042f);
            }

            // A single, frame-specific two-deck installation. These are
            // accessories for the running gear, not additional engine rooms.
            private void Rig(Press m, RectInt area)
            {
                float l = area.x * Pitch, r = area.xMax * Pitch, b = area.y * Deck;
                float mid = (l + r) * .5f;
                m.Plate(1.989f, Press.Coated(_shadow), .266f, .072f, P(l + .121f, b + .142f),
                    P(l + .861f, b + 3.862f), P(r - .811f, b + 3.862f), P(r - .143f, b + .142f));
                switch (_frame)
                {
                    case OpFrame.Walker:
                        // The clevis pins land inside the ends of the recess.
                        m.Panel(l + .837f, b + .433f, r - .818f, b + 3.592f, 2.199f, Shade, .364f);
                        for (int i = -1; i <= 1; i += 2)
                            Damper(m, i == 1 ? l + .945f : r - .945f, i, b, mid - l - 1.849f);
                        break;
                    case OpFrame.Wheeled:
                        Spare(m, l + 2.026f, b + 1.984f);
                        float far = r - 1.015f;
                        Slats(m, l + 3.819f, b + .721f, far, b + 3.187f, 2.27f, 9);
                        m.Pipe(2.485f, Bare, .093f, P(l + 3.625f, b + 1.121f),
                            P(l + 3.625f, b + 3.082f), P(l + 3.918f, b + 3.385f), P(far, b + 3.385f));
                        break;
                    case OpFrame.Gravity:
                        for (int j = 0; j < 3; j++)
                        {
                            float span = (r - l - 1.947f) / 3;
                            float x = l + .927f + (j + .5f) * span;
                            m.Panel(x - span * .447f, b + .479f, x + span * .447f, b + 3.481f, 2.214f, Ink, .181f);
                            for (int k = 0; k < 10; k++)
                                m.Tube(x - .378f * span, x + .378f * span, b + .74f + k * .276f,
                                    2.302f, .111f, k % 2 == 0 ? Rust : 0xb76e47);
                            m.Panel(x - .149f, b + .41f, x + .149f, b + 3.598f, 2.473f, Steel, .053f);
                            m.Lamp(x - .061f, b + 1.79f, x + .061f, b + 3.28f, 2.501f, 0x9de7ca);
                        }
                        break;
                    default:
                        // Spare track shoes on a transverse retaining frame.
                        m.Panel(l + .519f, b + .707f, r - .515f, b + 2.931f, 2.182f, Shade, .217f);
                        int count = Mathf.RoundToInt((r - l - 1.582f) / .881f);
                        float pitch = (r - l - 1.582f) / count;
                        for (int j = 0; j < count; j++)
                        {
                            float u = l + .797f + pitch * j;
                            m.Panel(u, b + .806f, u + pitch - .051f, b + 2.823f, 2.351f, Coal, .158f);
                            m.Panel(u + .061f, b + .913f, u + pitch - .127f, b + 2.724f, 2.44f,
                                j % 3 == 0 ? 0x816c56 : Steel, .11f);
                            m.Bar(P(u + .223f, b + 1.2f), P(u + .223f, b + 2.363f), .129f, 2.486f, Ink);
                            m.Stud(u + .49f, b + 1.172f, 2.509f);
                            m.Stud(u + .49f, b + 2.511f, 2.509f);
                        }
                        m.Pipe(2.608f, Bare, .079f, P(l + .616f, b + 2.439f), P(l + .616f, b + 1.177f),
                            P(r - .689f, b + 1.177f), P(r - .689f, b + 2.439f));
                        m.Box(l + 1.056f, b + 3.21f, mid, b + 3.401f, 2.024f, _stripe);
                        m.Box(mid + .083f, b + 3.21f, r - 1.058f, b + 3.401f, 2.024f, _trim);
                        break;
                }
            }

            private void Manifold(Press m, RectInt area)
            {
                float l = area.x * Pitch, r = area.xMax * Pitch, y = area.y * Deck;
                m.Panel(l + .128f, y + .303f, r - .144f, y + 1.731f, 2.226f, _shadow, .212f);
                m.Panel(l + .254f, y + .412f, r - .279f, y + 1.607f, 2.283f, Coal, .184f);
                ServicePipe(m, l + .666f, r - .839f, y + 1.007f);
                m.Panel(r - 1.645f, y + .381f, r - .732f, y + 1.681f, 2.543f, _paint, .078f);
                Chevrons(m, r - 1.541f, y + .72f, 3, .337f, 2.56f);
                m.Stud(r - 1.48f, y + 1.468f, 2.621f);
                m.Stud(r - .917f, y + 1.468f, 2.621f);
            }

            private void Cheek(Press m, RectInt area)
            {
                float l = area.x * Pitch, r = area.xMax * Pitch;
                float b = area.y * Deck, t = area.yMax * Deck;
                m.Plate(2.121f, Press.Coated(_paint), .317f, .073f, P(l + .173f, b + .153f),
                    P(l + .821f, t - .213f), P(r - .233f, t - .213f), P(r - 1.711f, b + .153f));
                float line = t - b > 3 ? 1.174f : .537f;
                for (int j = 0; j < 3; j++)
                {
                    float x = l + .821f + j * .789f;
                    m.Bar(P(x, b + .469f), P(x + line, t - .419f),
                        j == 2 ? .164f : .485f, 2.164f, j == 2 ? _trim : _stripe);
                }
                if (r - l > 7)
                    Slats(m, r - 4.528f, b + .511f, r - 1.957f, t - .569f, 2.219f,
                        (area.height == 1 ? 4 : 9));
                Wear(m, l + 1.263f, r - 1.346f, t - .268f, 2.182f, 27);
            }
        }
    }
}
