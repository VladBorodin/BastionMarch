using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // Hull-local paint and scars remain attached when the machine moves.
    // The scene owns these Showcase meshes alongside the armour.
    internal sealed class DuelLivery
    {
        private readonly Transform _body;
        private readonly Material _flat;
        private readonly Transform[] _marks = new Transform[8];
        private int _next;

        internal DuelLivery(Transform body, bool east, Material flat)
        {
            _body = body;
            _flat = flat;
            if (!east) return;
            var shell = body.Find("March armour");
            if (shell == null) return;
            var old = shell.Find("March foundry stencils");
            if (old != null) old.gameObject.SetActive(false);
            var paint = new ShowcaseBatch();
            Crosshead(paint);
            Stripes(paint);
            paint.Finish(shell, "Duel eastern works", flat);
        }

        private static void Stripes(ShowcaseBatch b)
        {
            // The forward plate is a trapezoid following the sloping strap.
            // Two stencilled charges point to the bow even on a mirrored hull.
            const int red = 0xa43e25, ivory = 0xf0dfb8, shade = 0x6a2c20;
            b.Triangle(25.19f, 1.17f, 25.19f, 5.41f, 30.69f, 1.17f, -2.274f, red);
            b.Triangle(25.19f, 5.41f, 32.92f, 5.41f, 30.69f, 1.17f, -2.274f, red);
            b.Rect(25.19f, 1.17f, .293f, 4.24f, -2.281f, shade);
            b.Rect(25.48f, 1.17f, .135f, 4.24f, -2.283f, ivory);
            b.Line(30.642f, 1.17f, 32.871f, 5.41f, .11f, -2.292f, shade);
            b.Line(30.792f, 1.17f, 33.021f, 5.41f, .23f, -2.32f, ivory);
            for (int i = 0; i < 2; i++)
            {
                float x = 26.31f + 2.118f * i;
                for (int k = -1; k <= 1; k += 2)
                {
                    float y = 3.26f + k * 1.68f;
                    b.Line(x, y, x + 1.625f, 3.26f + k * .105f, .924f, -2.306f, shade);
                    b.Line(x, y, x + 1.725f, 3.26f + k * .105f, .681f, -2.325f, ivory);
                }
                b.Rect(x + 1.18f, 3.19f, .907f, .147f, -2.331f, red);
                b.Line(x + .47f, 4.17f, x + .893f, 4.31f, .064f, -2.335f, red);
                b.Triangle(x + .116f, 1.936f, x + .28f, 1.897f, x + .405f, 2.289f, -2.34f, red);
            }
            // Marker bands aft bracket the air intake without hiding the fans.
            for (int i = 0; i < 3; i++)
            {
                float x = 9.502f + i * .828f;
                b.Line(x, 4.227f, x + .921f, 5.708f, .481f, -2.326f, i == 2 ? ivory : red);
                for (int j = 0; j < 5; j++)
                {
                    float u = x + .107f + j * .186f;
                    b.Rect(u - .218f, 4.383f + j * .296f, .459f, .053f, -2.329f, 0x372f29);
                }
            }
        }

        private static void Crosshead(ShowcaseBatch b)
        {
            // A screw press, hot billet and anvil on the service cover.
            const int bone = 0xd7c6a1, iron = 0x362a26;
            b.Rect(21.442f, 2.115f, 2.192f, 4.993f, -2.802f, iron);
            b.Rect(21.55f, 6.62f, 1.98f, .232f, -2.824f, bone);
            b.Rect(22.295f, 5.443f, .489f, 1.181f, -2.824f, bone);
            for (int i = 0; i < 3; i++)
                b.Line(22.26f, 5.6f + i * .323f, 22.88f, 5.862f + i * .323f, .092f, -2.849f, iron);
            b.Rect(21.79f, 4.97f, 1.51f, .477f, -2.837f, bone);
            b.Rect(22.039f, 4.39f, 1.002f, .58f, -2.829f, bone);
            b.Rect(21.761f, 3.921f, 1.25f, .229f, -2.836f, 0xd96a32);
            b.Rect(22.213f, 3.98f, .726f, .116f, -2.845f, 0xffc777);
            b.Rect(21.679f, 3.381f, 1.333f, .416f, -2.829f, bone);
            b.Triangle(23.01f, 3.797f, 23.56f, 3.797f, 23.01f, 3.382f, -2.829f, bone);
            b.Triangle(21.68f, 3.381f, 23.01f, 3.381f, 22.406f, 2.832f, -2.829f, bone);
            b.Rect(22.157f, 2.733f, .466f, .65f, -2.844f, bone);
            b.Rect(21.823f, 2.429f, 1.105f, .306f, -2.837f, bone);
            b.Line(23.19f, 4.128f, 23.479f, 4.463f, .081f, -2.829f, bone);
        }

        internal void Mark(DuelTrace hit)
        {
            if (!hit.Contact || _body == null) return;
            var point = new Vector3((float)hit.End.X, (float)hit.End.Y, 0);
            if (_body.parent != null) point = _body.parent.TransformPoint(point);
            var local = _body.InverseTransformPoint(point);
            local.z = 0;
            // Impacts at the same firing port enlarge its damage, rather
            // than accumulating coplanar decals or drifting off the hull.
            int slot = _next;
            float size = hit.Penetrated ? 1 : .79f;
            for (int i = 0; i < _marks.Length; i++)
            {
                if (_marks[i] == null) continue;
                var delta = _marks[i].localPosition - local;
                if (delta.x * delta.x + delta.y * delta.y >= .112f) continue;
                slot = i;
                size = Mathf.Min(1.63f, _marks[i].localScale.x + .21f);
                break;
            }
            if (_marks[slot] == null)
                _marks[slot] = Dent(slot).Finish(_body, "Duel dent", _flat).transform;
            if (slot == _next) _next = (_next + 1) % _marks.Length;
            local.z = -3.321f - slot * .061f;
            _marks[slot].localPosition = local;
            // Keep the fan of soot below the nearest step in the armour.
            // Its point remains on the confirmed edge of contact.
            float ceiling = Mathf.Ceil(local.y / 2f) * 2;
            float above = ceiling - local.y;
            float height = Mathf.Min(size, Mathf.Min(above, local.y) / .637f);
            _marks[slot].localScale = new Vector3(size, Mathf.Max(.157f, height), 1);
        }

        private static ShowcaseBatch Dent(int seed)
        {
            var b = new ShowcaseBatch();
            const int soot = 0x231f1d, charcoal = 0x382a23;
            // Negative local X runs into both hulls. Ragged spatter on
            // the paint surrounds an asymmetric dish and a torn metal lip.
            for (int i = 0; i < 17; i++)
            {
                float a = i * 2.4f + seed;
                float r = .142f + (i * 3 % 8) * .047f;
                float x = -.868f + Mathf.Cos(a) * r * 1.32f;
                float y = Mathf.Sin(a) * r;
                float w = .094f + .127f * Mathf.Cos(a) * Mathf.Cos(a);
                b.Disc(x, y, w, w * .74f, -.001f, charcoal, 8);
            }
            b.Disc(-.577f, 0, .572f, .429f, -.003f, soot, 11);
            b.Triangle(-.157f, .166f, -1.779f, .475f, -.69f, -.013f, -.005f, soot);
            b.Triangle(-.174f, -.121f, -1.673f, -.316f, -.472f, .14f, -.006f, soot);
            b.Disc(-.412f, -.035f, .384f, .327f, -.008f, 0x8c4f30, 9);
            b.Disc(-.37f, .063f, .358f, .254f, -.012f, 0x130f10, 9);
            b.Triangle(-.981f, .13f, -.083f, .15f, -.357f, .047f, -.016f, 0x0d1110);
            b.Triangle(-.847f, -.213f, -.141f, -.244f, -.563f, -.331f, -.019f, 0xb59269);
            b.Line(-.332f, -.121f, -.161f, -.087f, .063f, -.021f, 0xe59c54);
            b.Line(-.378f, .23f, -.224f, .188f, .052f, -.022f, 0x8c5c37);
            return b;
        }
    }
}
