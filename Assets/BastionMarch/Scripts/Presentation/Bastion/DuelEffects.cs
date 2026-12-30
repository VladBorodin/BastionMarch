using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Seekable presentation of committed direct-fire segments.</summary>
    internal sealed partial class DuelEffects : IDisposable
    {
        internal const float Fire = .35f;
        internal int InFlight { get; private set; }
        // Two single-round mounts, at most one launch per mount per phase.
        // A 110-unit round travelling 30 units per phase spans at most four.
        private readonly Salvo[] _pool = new Salvo[2 * 4];
        private readonly GameObject _root;
        private DuelReport _last;
        private float _time = -1;
        private bool _disposed;

        internal DuelEffects(Transform parent, Material flat, Material sprites)
        {
            _root = new GameObject("Duel effects");
            _root.transform.SetParent(parent, false);
            _root.SetActive(false);
            CreateMasks();
            for (int i = 0; i < _pool.Length; i++)
                _pool[i] = new Salvo(this, flat, sprites, i);
            _root.SetActive(true);
        }

        internal void Sample(DuelReport report, float t)
        {
            if (_disposed || _root == null) return;
            t = Mathf.Clamp01(t);
            if (ReferenceEquals(report, _last) && t == _time) return;
            _last = report;
            _time = t;
            int count = report?.Traces.Count ?? 0;
            InFlight = 0;
            for (int i = 0; i < _pool.Length; i++)
            {
                if (i < count)
                {
                    if (_pool[i].Show(report.Traces[i], t)) InFlight++;
                }
                else _pool[i].Hide();
            }
        }

        private sealed class Salvo
        {
            private readonly GameObject _group;
            private readonly Transform _bolt, _jet, _scar;
            private readonly SpriteRenderer _wake, _fire, _blast;
            private readonly SpriteRenderer[] _vapour = new SpriteRenderer[4];
            private readonly SpriteRenderer[] _dust = new SpriteRenderer[6];
            private readonly SpriteRenderer[] _chips = new SpriteRenderer[9];

            internal Salvo(DuelEffects owner, Material flat, Material sprites, int index)
            {
                _group = new GameObject("Duel segment " + index);
                _group.transform.SetParent(owner._root.transform, false);
                _group.SetActive(false);
                _bolt = Bolt().Finish(_group.transform, "Duel tracer", flat).transform;
                _jet = Jet().Finish(_group.transform, "Duel flash", flat).transform;
                _scar = Scar().Finish(_group.transform, "Duel contact", flat).transform;
                _wake = Mask(owner._halo, "Tracer glow", 10);
                _fire = Mask(owner._halo, "Muzzle glow", 9);
                _blast = Mask(owner._halo, "Impact glow", 9);
                for (int i = 0; i < _vapour.Length; i++) _vapour[i] = Mask(owner._gas, "Cordite", 7);
                for (int i = 0; i < _dust.Length; i++) _dust[i] = Mask(owner._gas, "Dust", 8);
                for (int i = 0; i < _chips.Length; i++) _chips[i] = Mask(owner._spark, "Spall", 11);

                SpriteRenderer Mask(Sprite sprite, string name, int order)
                {
                    var go = new GameObject(name, typeof(SpriteRenderer));
                    go.transform.SetParent(_group.transform, false);
                    var view = go.GetComponent<SpriteRenderer>();
                    view.sprite = sprite;
                    view.sharedMaterial = sprites;
                    view.sortingOrder = order;
                    return view;
                }
            }

            internal void Hide()
            {
                if (_group.activeSelf) _group.SetActive(false);
            }

            internal bool Show(DuelTrace trace, float t)
            {
                // A continuing shell is visible at its exact previous endpoint
                // throughout the initial movement interval, including turn end.
                if (trace.Launched && t < Fire || !trace.Continues && t >= 1 ||
                    !trace.Resolved && t >= Fire)
                {
                    Hide();
                    return false;
                }
                var start = new Vector2((float)trace.Start.X, (float)trace.Start.Y);
                var end = new Vector2((float)trace.End.X, (float)trace.End.Y);
                var v = end - start;
                float side = trace.FromWest ? 1 : -1;
                float degrees = v.sqrMagnitude > .000001f ?
                    Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg : side > 0 ? 0 : 180;
                float arrive = trace.Contact ? Mathf.Lerp(.44f, .7f, v.magnitude / 30f) : 1;
                float fraction = Mathf.Clamp01((t - Fire) / (arrive - Fire));
                float wake = trace.Launched ? Mathf.Clamp01(v.magnitude * fraction * .16f) : 1;
                if (!trace.Continues && !trace.Contact) wake *= Mathf.Clamp01((1 - t) * 9);
                if (!trace.Continues && t >= arrive) wake = 0;
                var point = fraction >= 1 ? end : Vector2.Lerp(start, end, fraction);
                Body(_bolt, point, -6.54f, degrees, wake, 1);
                Paint(_wake, point, -5.97f, degrees, 5.2f, 2.8f,
                    new Color(1, .52f, .145f, .72f * wake));
                Muzzle(start, side, degrees, trace.Launched ? (t - Fire) / .64f : 1);
                Impact(end, side, trace.Penetrated, trace.Contact ? (t - arrive) / (1 - arrive) : -1);
                if (!_group.activeSelf) _group.SetActive(true);
                return trace.Continues || t < arrive;
            }

            private void Muzzle(Vector2 point, float side, float degrees, float age)
            {
                float flash = Mathf.Clamp01(1 - age * 3.78f);
                Body(_jet, point, -6.16f, degrees, flash, Mathf.Sqrt(flash));
                Paint(_fire, point + Vector2.right * (side * 1.65f), -5.83f, degrees, 13, 9,
                    new Color(1, .603f, .123f, flash * .95f));
                for (int i = 0; i < _vapour.Length; i++)
                {
                    var puff = _vapour[i];
                    if (age >= 1) { puff.enabled = false; continue; }
                    float x = side * (.46f + (7 + i) * age / (1 + age)) - age * 1.36f;
                    float y = (i - 1) * (.36f + age * .43f) + 2.84f * age * age;
                    float size = 1.89f + age * (4.11f + i * .72f);
                    float c = .34f + .107f * i;
                    Paint(puff, point + new Vector2(x, y), -5.17f, i * 143 + age * 126,
                        size * 1.29f, size, new Color(c, c * .942f, c * .834f, (1 - age) * .74f));
                }
            }

            private void Impact(Vector2 point, float side, bool penetrated, float age)
            {
                if (age < 0 || age >= 1)
                {
                    if (_scar.gameObject.activeSelf) _scar.gameObject.SetActive(false);
                    _blast.enabled = false;
                    foreach (var puff in _dust) puff.enabled = false;
                    foreach (var fragment in _chips) fragment.enabled = false;
                    return;
                }

                float heat = Mathf.Clamp01(1 - 2.36f * age);
                float size = (.61f + heat) * (1 - age);
                Body(_scar, point, -6.25f, side * 114 * age, size, size);
                Paint(_blast, point, -5.77f, 0, 12, 12,
                    new Color(1, penetrated ? .376f : .652f, .184f, heat));
                // Throw the heavier debris back towards the shooter. The
                // hotter splinters stretch along their instantaneous velocity.
                for (int i = 0; i < _chips.Length; i++)
                {
                    float vx = -side * (2.31f + 1.32f * (i * 3 % 5));
                    float vy = -.638f + i * 1.04f;
                    float dy = vy - 8.6f * age;
                    var delta = new Vector2(vx * age, (vy - 4.3f * age) * age);
                    bool hot = i % 3 != 1;
                    float alpha = Mathf.Clamp01((.865f - age) * 3.86f);
                    var tint = hot ? new Color(1, .63f + heat * .34f, .18f, alpha) :
                        new Color(.229f, .166f, .142f, alpha);
                    float rotation = hot ? Mathf.Atan2(dy, vx) * Mathf.Rad2Deg : i * 97 + age * 515;
                    Paint(_chips[i], point + delta, -6.84f, rotation, hot ? .86f + 1.48f * heat : .72f,
                        hot ? .288f : .52f, tint);
                }

                for (int i = 0; i < _dust.Length; i++)
                {
                    float x = -side * (.28f + (2 + i * .67f) * age) - age * age;
                    float y = (i % 3 - 1) * (.48f + 2.46f * age) + age * (i % 2 == 0 ? 1.74f : 3.74f);
                    float radius = 1.24f + (7.5f + i * .343f) * age;
                    float shade = (penetrated ? .278f : .485f) + .064f * (i % 4);
                    Paint(_dust[i], point + new Vector2(x, y), -5.34f, 79 * i - age * 63,
                        radius, radius * .843f, new Color(shade, shade * .806f, shade * .64f,
                            .89f * Mathf.Clamp01((1 - age) * 1.44f)));
                }
            }

            private static void Body(Transform piece, Vector2 at, float depth, float degrees,
                float width, float height)
            {
                bool show = width > .001f;
                if (piece.gameObject.activeSelf != show) piece.gameObject.SetActive(show);
                if (show) Place(piece, at, depth, degrees, width, height);
            }

            private static void Paint(SpriteRenderer view, Vector2 at, float depth, float degrees,
                float width, float height, Color tint)
            {
                view.enabled = tint.a > .001f;
                if (!view.enabled) return;
                view.color = tint;
                Place(view.transform, at, depth, degrees, width, height);
            }

            private static void Place(Transform tr, Vector2 at, float depth, float degrees,
                float width, float height)
            {
                tr.localPosition = new Vector3(at.x, at.y, depth);
                tr.localRotation = Quaternion.AngleAxis(degrees, Vector3.forward);
                tr.localScale = new Vector3(width, height, 1);
            }

            internal void Clear()
            {
                ReleaseMesh(_bolt);
                ReleaseMesh(_jet);
                ReleaseMesh(_scar);
            }

            private static void ReleaseMesh(Transform node)
            {
                if (node == null) return;
                var filter = node.GetComponent<MeshFilter>();
                if (filter == null) return;
                var mesh = filter.sharedMesh;
                filter.sharedMesh = null;
                Release(mesh);
            }
        }

        private static void Release(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _last = null;
            if (_root != null) _root.SetActive(false);
            foreach (var slot in _pool) slot.Clear();
            Release(_root);
            Release(_gas);
            Release(_halo);
            Release(_spark);
            Release(_sheet);
        }
    }
}
