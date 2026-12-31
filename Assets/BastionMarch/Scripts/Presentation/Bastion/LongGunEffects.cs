using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>One atlas per owner. All effects use caller time, including
    /// the tails of emissions. No particle clock, coroutines or random draws.</summary>
    internal sealed partial class LongGunEffects : IDisposable
    {
        internal const float Lifetime = 1.5f;
        internal readonly Transform Body;
        internal bool Disposed { get; private set; }
        private readonly Material _material;
        private readonly Texture2D _sheet;
        private readonly Sprite[] _masks = new Sprite[4];
        internal enum Mask { Smoke, Glow, Spark, Flame }

        internal LongGunEffects(Transform body, Material material, bool turbulent = false)
        {
            Body = body;
            _material = material;
            const int size = 96, width = 4 * size;
            var pixels = new Color32[width * size];
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = 2 * (i + .5f) / size - 1, y = 2 * (j + .5f) / size - 1;
                float r2 = x * x + y * y;
                float mask = Mathf.Clamp01(1 - 1.117f * r2);
                float soft = Mathf.PerlinNoise(x * 2.67f + 6, y * 2.67f + 4);
                float grain = Mathf.PerlinNoise(17 + 9 * x, 19 + 10 * y);
                float eddy = .76f * soft + .24f * grain;
                int p = i + j * width;
                pixels[p] = White(mask * Mathf.SmoothStep(0, 1, mask * 1.46f + eddy * 2.4f - 1.29f));
                pixels[p + size] = White(mask * Mathf.Exp(-4.71f * r2));
                pixels[p + 2 * size] = White(Mathf.Clamp01(5 * mask) * (.69f + x * .29f) *
                    Mathf.Clamp01(1.13f - Mathf.Abs(y) * (2.21f - x * 1.15f)));
                // A ragged incandescent tongue pointing along local +X.
                float taper = .57f - .42f * x;
                float centre = (eddy - .5f) * (.28f + .2f * x);
                float fire = Mathf.Clamp01(1 - Mathf.Abs(y - centre) / taper);
                pixels[p + 3 * size] = White(Mathf.Clamp01(6 * mask) *
                    Mathf.SmoothStep(0, 1, (fire + eddy * .77f - .53f) * 1.43f));
                if (!turbulent) continue;
                // Coarse billows fold the fine turbulence. Both masks keep a
                // clear gutter for the mip chain and use straight alpha.
                float curl = Mathf.PerlinNoise(11 + 5.2f * x + 2.5f * soft, 13 + 5.4f * y + 1.7f * grain);
                float knots = Mathf.PerlinNoise(21 + 18 * x + curl, 30 + 22 * y + soft);
                float density = .39f * soft + .24f * curl + .21f * grain + .16f * knots;
                float air = Mathf.Clamp01((density * 1.58f - r2 - .077f) * 1.49f);
                float silver = Mathf.Clamp01(.49f + .42f * r2 + .44f * (curl - .45f) + .36f * (knots - .5f));
                pixels[p] = new Color(silver, silver, silver, air * Mathf.Min(1, mask * 5));
                float thread = .62f - .47f * x;
                float across = Mathf.Abs(y - (soft + curl * .45f - .72f) * (.55f + .38f * x));
                float bodyHeat = Mathf.Clamp01(1.09f - across / thread + (density - .54f) * 2 - .41f * x);
                float tongue = Mathf.SmoothStep(0, 1, (bodyHeat - .22f) * 2.1f) * Mathf.Min(1, mask * 5);
                pixels[p + 3 * size] = new Color(1, .32f + bodyHeat * .68f, .22f + bodyHeat * .78f, tongue);
            }

            _sheet = new Texture2D(width, size, TextureFormat.RGBA32, true)
            {
                name = "Long gun combustion", hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            _sheet.SetPixels32(pixels);
            _sheet.Apply(true, true);
            for (int i = 0; i < _masks.Length; i++)
            {
                var cell = new Rect(i * size, 0, size, size);
                var sprite = Sprite.Create(_sheet, cell, new Vector2(.5f, .5f), size, 0, SpriteMeshType.FullRect);
                sprite.hideFlags = HideFlags.DontSave;
                _masks[i] = sprite;
            }
        }

        private static Color32 White(float a) => new(255, 255, 255, (byte)(255 * Mathf.Clamp01(a)));

        internal static Transform Node(Transform parent, string name)
        {
            var obj = new GameObject(name) { layer = parent.gameObject.layer };
            obj.transform.SetParent(parent, false);
            return obj.transform;
        }

        internal SpriteRenderer SpriteView(Transform group, Mask mask, int order)
        {
            var node = Node(group, "Long gun " + mask);
            var view = node.gameObject.AddComponent<SpriteRenderer>();
            view.sprite = _masks[(int)mask];
            view.sharedMaterial = _material;
            view.sortingOrder = order;
            view.enabled = false;
            return view;
        }

        internal SpriteRenderer[] Pool(Transform group, int count, Mask mask, int order)
        {
            var views = new SpriteRenderer[count];
            for (int i = 0; i < count; i++) views[i] = SpriteView(group, mask, order);
            return views;
        }

        internal static bool Visible(Transform node, bool visible)
        {
            if (node.gameObject.activeSelf != visible) node.gameObject.SetActive(visible);
            return visible;
        }

        internal static void Draw(SpriteRenderer view, Vector2 at, float angle,
            float width, float height, Color paint)
        {
            bool visible = paint.a > .003f && width > 0 && height > 0;
            if (view.enabled != visible) view.enabled = visible;
            if (!visible) return;
            var tr = view.transform;
            tr.localPosition = new Vector3(at.x, at.y, -5.61f);
            tr.localScale = new Vector3(width, height, 1);
            tr.localRotation = Quaternion.AngleAxis(angle, Vector3.forward);
            view.color = paint;
        }

        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            foreach (var sprite in _masks) Release(sprite);
            Release(_sheet);
        }

        private static void Release(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
