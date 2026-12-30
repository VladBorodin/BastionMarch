using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class RangeFx
    {
        private sealed class Aid
        {
            private sealed class Roll
            {
                internal readonly Brigade Team;
                internal int Wounded, Severe;
                internal Roll(Brigade team) => Team = team;
            }

            private readonly Dictionary<int, Roll> _roster = new();
            private readonly List<SpriteRenderer> _markers = new();
            private readonly LongGunEffects _fx;
            private readonly Transform _kit;
            private readonly SpriteRenderer _lamp;
            private readonly Sprite _sling, _seated;
            private int _medics;

            internal Aid(LongGunEffects fx, Material flat)
            {
                _fx = fx;
                _sling = Dressing(false);
                _seated = Dressing(true);
                _kit = Node(fx.Body, "Range aid");
                var box = new ShowcaseBatch();
                box.Plate(-.168f, -.062f, .336f, .207f, -5.831f, 0x171f20);
                box.Plate(-.143f, -.044f, .286f, .17f, -5.864f, 0x34716c);
                box.Rect(-.109f, .07f, .218f, .037f, -5.89f, 0xffe2a2);
                box.Rect(-.103f, -.027f, .147f, .061f, -5.89f, 0x1e3331);
                for (int i = 0; i < 3; i++)
                    box.Rect(-.09f + .043f * i, -.019f, .021f, .044f, -5.92f, 0xaaf1d5);
                box.Line(-.094f, .144f, -.078f, .182f, .022f, -5.844f, 0x252928);
                box.Line(-.082f, .182f, .084f, .182f, .024f, -5.844f, 0x93865e);
                box.Line(.079f, .182f, .092f, .144f, .022f, -5.844f, 0x252928);
                box.Finish(_kit, "Emergency bag", flat);
                _lamp = fx.SpriteView(_kit, Mask.Glow, 9);
                Visible(_kit, false);
            }

            internal void Bind(FirstMarchBattery battery)
            {
                _roster.Clear();
                _medics = -1;
                foreach (var team in battery.Hull.Brigades)
                {
                    _roster.Add(team.Number, new Roll(team));
                    if (team.Type == BrigadeType.Medical) _medics = team.Number;
                }
            }

            internal void Capture(RangeHazardReport report)
            {
                int count = 0;
                foreach (var entry in _roster.Values)
                {
                    entry.Severe = report == null ? 0 : entry.Team.SeverelyWoundedPersonnel;
                    entry.Wounded = report == null ? 0 : entry.Severe + entry.Team.LightlyWoundedPersonnel;
                    // ShowcaseRooms draws at most three representatives per team.
                    count += Mathf.Min(3, entry.Wounded);
                }
                while (_markers.Count < count)
                {
                    var node = Node(_fx.Body, "Range casualty " + _markers.Count);
                    _markers.Add(_fx.SpriteView(node, Mask.Glow, 5));
                }
            }

            internal void Sample(List<Watch> crew, RangeHazardReport report, float time, float age, bool cut,
                Sprite kneel)
            {
                int used = 0;
                Watch medic = null, patient = null;
                if (cut && report != null && report.TotalWounded > 0)
                {
                    foreach (var w in crew)
                    {
                        if (!w.Valid || !_roster.TryGetValue(w.Number, out var roll)) continue;
                        if (w.Rank >= roll.Wounded)
                        {
                            if (w.Number == _medics && medic == null) medic = w;
                            continue;
                        }
                        bool severe = w.Rank < roll.Severe;
                        // Never add a new person to the room. A lightly
                        // wounded member can still run an assigned hose.
                        w.Dress(severe ? _seated : _sling, severe);
                        if (used >= _markers.Count) continue;
                        var mark = _markers[used++];
                        var at = mark.transform.parent;
                        Visible(at, true);
                        at.localPosition = new Vector2(w.At.x, w.At.y - (severe ? .21f : 0));
                        float pulse = .29f + .114f * Mathf.Cos(time * 7.29f + w.Number);
                        bool helped = report.AidedTeam == w.Number && age < .89f;
                        if (w.Number == report.AidedTeam && patient == null) patient = w;
                        Draw(mark, default, 0, .967f, .97f, helped ?
                            new Color(.141f, .954f, .796f, .417f) :
                            new Color(1, severe ? .172f : .671f, .076f, pulse));
                    }
                }
                for (; used < _markers.Count; used++) Visible(_markers[used].transform.parent, false);
                if (!Visible(_kit, medic != null && report.MedicalAt.HasValue &&
                    (report.MedicalTarget.HasValue || report.AidedTeam > 0))) return;
                bool treating = patient != null && Mathf.Abs(patient.At.y - medic.At.y) < .1f &&
                    Mathf.Abs(patient.At.x - medic.At.x) < 6;
                float x = medic.At.x;
                float side = 1;
                if (treating)
                {
                    // The medical watch is already in this compartment.
                    // Kneel on its own side of the patient, facing them.
                    side = x < patient.At.x ? 1 : -1;
                    x = patient.At.x - side * .47f;
                    medic.Attend(kneel, x, side < 0);
                }
                _kit.localPosition = new Vector2(x + side * .173f, medic.At.y - (treating ? .344f : .189f));
                Draw(_lamp, new Vector2(.083f, .023f), 0, .91f, .713f,
                    new Color(.228f, 1, .917f, .7f + .268f * Mathf.Cos(12.51f * time)));
            }

            // Match the existing 80 px/unit watch and the same boot line.
            // A standing sling and a slumped seated figure read differently
            // even without their amber and red reflected light.
            private static Sprite Dressing(bool seated)
            {
                const int ink = 0x161b1a, cloth = 0x838361, light = 0xf0dda8, edge = 0x9d8b63;
                const int w = 48, h = 72;
                var pixels = new Color32[w * h];
                void Stroke(int x, int y, int u, int v, int width, int paint)
                {
                    var tint = ShowcaseBatch.Paint(paint);
                    int n = Mathf.Max(1, Mathf.Max(System.Math.Abs(u - x), System.Math.Abs(v - y)));
                    for (int i = 0; i <= n; i++)
                    {
                        int cx = x + (u - x) * i / n, cy = y + (v - y) * i / n;
                        for (int j = -width; j <= width; j++)
                        for (int k = -width; k <= width; k++)
                            pixels[(cy + j) * w + cx + k] = tint;
                    }
                }
                void Part(int x, int y, int u, int v, int width, int paint)
                {
                    Stroke(x, y, u, v, width + 1, ink);
                    Stroke(x, y, u, v, width, paint);
                }
                int hip = seated ? 9 : 30;
                int shoulder = hip + (seated ? 16 : 17);
                int x = seated ? 18 : 23;
                if (seated)
                {
                    Part(14, 8, 30, 8, 4, 0x575a48);
                    Part(29, 8, 41, 5, 3, 0x575a48);
                    Part(16, 8, 26, 19, 3, cloth);
                    Part(26, 19, 34, 6, 3, 0x685b46);
                    Stroke(33, 4, 39, 4, 2, ink);
                    Stroke(27, 16, 31, 12, 2, light);
                }
                else
                {
                    Part(x - 3, hip, 16, 6, 3, 0x585443);
                    Part(x + 2, hip, 31, 6, 3, 0x666548);
                    Stroke(14, 4, 20, 4, 2, ink);
                    Stroke(30, 4, 37, 4, 2, ink);
                    Stroke(15, 5, 19, 5, 0, edge);
                }
                Part(x - 6, hip + 3, x - 5, shoulder - 4, 5, 0x604e37);
                Part(x - 2, hip + 4, x, shoulder, 6, cloth);
                Stroke(x - 5, hip + 1, x + 5, hip + 1, 1, 0x3e382b);
                Part(x - 4, shoulder, x, hip + 8, 3, 0xa79c6f);
                Part(x, hip + 8, x + 9, hip + 11, 3, edge);
                Stroke(x - 2, shoulder + 1, x + 7, hip + 11, 1, light);
                Stroke(x - 1, hip + 9, x + 8, hip + 12, 2, light);
                Stroke(x + 2, hip + 8, x + 3, hip + 12, 0, edge);
                Part(x + 5, shoulder + 5, x + 8, shoulder + 10, 4, 0xc48152);
                Stroke(x + 8, shoulder + 8, x + 11, shoulder + 7, 1, 0x3a3430);
                Part(x + 1, shoulder + 13, x + 9, shoulder + 13, 3, 0xb0672d);
                Stroke(x + 1, shoulder + 14, x + 11, shoulder + 14, 1, light);
                Stroke(x + 7, shoulder + 13, x + 7, shoulder + 15, 0, 0xcd6232);
                Stroke(x + 1, shoulder + 10, x + 13, shoulder + 10, 0, 0xe7b765);
                var sheet = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave, name = "Range field dressing"
                };
                sheet.SetPixels32(pixels);
                sheet.Apply(false, true);
                var sprite = Sprite.Create(sheet, new Rect(0, 0, w, h), new Vector2(.5f, .5f),
                    80, 0, SpriteMeshType.FullRect);
                sprite.name = seated ? "In recovery" : "In sling";
                sprite.hideFlags = HideFlags.DontSave;
                return sprite;
            }

            internal void Release()
            {
                Destroy(_seated);
                Destroy(_sling);
            }

            private static void Destroy(Sprite sprite)
            {
                if (sprite == null) return;
                var sheet = sprite.texture;
                if (Application.isPlaying) { Object.Destroy(sprite); Object.Destroy(sheet); }
                else { Object.DestroyImmediate(sprite); Object.DestroyImmediate(sheet); }
            }
        }
    }
}
