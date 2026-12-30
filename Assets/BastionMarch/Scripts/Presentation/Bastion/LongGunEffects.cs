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

        internal LongGunEffects(Transform body, Material material)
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
