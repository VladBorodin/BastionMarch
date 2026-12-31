using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationModel
    {
        private sealed partial class Interior
        {
            private sealed partial class Bay
            {
                private SpriteRenderer[] _lamps;
                private float[] _sources;
                private int _last = -1;
                private bool _alarm;
                private float _flicker;

                internal void Illuminate(Interior view, float time, bool power, bool effects)
                {
                    if (_lamps == null)
                    {
                        _lamps = new SpriteRenderer[Room.Width];
                        _sources = new float[Room.Width];
                        for (int j = 0; j < Room.Width; j++)
                        {
                            float origin = (Room.X + j) * 3;
                            _sources[j] = origin + ShowcaseExterior.SectionLamp(view._hull, Room, j);
                            var node = Node(view._inside, "Deck lamp " + Room.Id + "-" + j);
                            node.localPosition = new Vector3(origin + 1.5f, 2 * Room.Y + 1, -.642f);
                            var lamp = _lamps[j] = node.gameObject.AddComponent<SpriteRenderer>();
                            lamp.sharedMaterial = view._sprites;
                            lamp.sortingOrder = 3;
                        }
                    }

                    // The corridor lamps leave with the wall, exposing the
                    // shaft's own guide lights and both uninterrupted ladders.
                    if (Room.Role == OpRole.Shaft && view._hull.Design != null)
                        foreach (var lamp in _lamps) lamp.enabled = !view._shaftCutaway;
                    // Only use values captured at the last disclosed impact.
                    // Loss of the main grid leaves the battery exit lights on.
                    _alarm = !power || !Live || Condition < 55 || _fire > 0 || _smoke >= 2;
                    _flicker = _alarm && effects ? .5f + .5f * Mathf.Cos(time * 4.6f + Room.Y) : 1;
                    int mode = _alarm ? 1 : 0;
                    if (_last == mode && !_alarm) return;
                    for (int j = 0; j < _lamps.Length; j++)
                    {
                        bool shifted = _sources[j] - 3 * (Room.X + j) < 1;
                        if (_last != mode)
                            _lamps[j].sprite = view._kit.SectionLight(shifted, _alarm);
                        _lamps[j].color = _alarm
                            ? Color.Lerp(new Color(.54f, .43f, .49f), Color.white, _flicker)
                            : Color.white;
                    }
                    _last = mode;
                }

                internal Color BodyLight(float x, out float cast)
                {
                    float d = x - _sources[0];
                    for (int i = 1; i < _sources.Length; i++)
                    {
                        float next = x - _sources[i];
                        if (Mathf.Abs(next) < Mathf.Abs(d)) d = next;
                    }
                    cast = Mathf.Clamp(.17f * d, -.19f, .19f);
                    float strength = Mathf.Clamp01(1 - Mathf.Abs(d) * .68f);
                    if (!_alarm)
                        return Color.Lerp(new Color(.77f, .81f, .85f), new Color(1, .966f, .875f), strength);
                    float fire = Mathf.Clamp01(_fire / 4f);
                    return Color.Lerp(new Color(.52f, .58f, .65f), new Color(1, .56f, .31f),
                        (.58f + .42f * _flicker) * Mathf.Max(strength, fire));
                }
            }
        }
    }

    internal sealed partial class ShowcaseInterior
    {
        // Four shared, mipmapped light fields for the entire section. The
        // housing, glass, penumbra and deck reflection stay in hull space.
        internal Sprite SectionLight(bool shifted, bool alarm)
        {
            var key = ("operation.light", shifted ? 1 : 0, alarm, false);
            if (_images.TryGetValue(key, out var saved)) return saved.sprite;
            var art = new Art(1, true);
            art.BulkheadLight(shifted ? 52 : 120, alarm);
            return CacheSprite(key, art, new Vector2(.5f, .5f));
        }

        private sealed partial class Art
        {
            internal void BulkheadLight(int x, bool alarm)
            {
                int colour = alarm ? 0xff3516 : 0xffc270;
                for (int row = 7; row < 153; row++)
                {
                    float drop = Mathf.Max(0, row - 19);
                    float width = 32 + drop * .72f;
                    float falloff = 1 / (1 + drop * .049f);
                    float deck = Mathf.InverseLerp(135, 152, row);
                    for (int col = 0; col < Width; col++)
                    {
                        float offset = Mathf.Abs(col - x);
                        float cone = Mathf.Clamp01(1.38f - offset / width);
                        float edge = Mathf.Min(col, Width - 1 - col);
                        float shadow = Mathf.Lerp(.5f, 0, Mathf.Clamp01(edge * .04f));
                        float shade = Mathf.Max(shadow, .26f * deck);
                        shade += (1 - cone) * (alarm ? .38f : .155f) + (alarm ? .21f : 0);
                        Dot(col, row, 0x07121b, (int)(Mathf.Min(.76f, shade) * 255));
                        if (row < 17 || cone <= 0) continue;
                        float pool = cone * falloff * Mathf.Clamp01(edge / 22);
                        Dot(col, row, colour, (int)(pool * (alarm ? 116 : 66)));
                    }
                }
                // Reflected strip on the worn tread and the light under
                // the hood are separate from the direct beam.
                Pool(x, 146, 83, 7, colour, alarm ? 58 : 37);
                Pool(x, 21, 61, 31, colour, alarm ? 136 : 74);
                Rect(x - 25, 13, 51, 7, alarm ? 0xf02c15 : 0xdd923d);
                Rect(x - 24, 14, 49, 5, alarm ? 0xff6035 : 0xffdc81);
                Rect(x - 22, 16, 45, 3, alarm ? 0xffc385 : 0xfffce0);
                for (int i = -20; i <= 20; i += 10)
                    Rect(x + i, 13, 1, 7, 0x59432b);
            }
        }
    }
}
