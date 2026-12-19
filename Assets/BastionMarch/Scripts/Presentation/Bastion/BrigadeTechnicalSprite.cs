using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Shared, temporary crew silhouette. It carries no individual soldier
    /// identity, gameplay geometry, or imported asset dependency.
    /// </summary>
    internal static class BrigadeTechnicalSprite
    {
        private const int Width = 40;
        private const int Height = 64;
        private const int PixelsPerUnit = 64;
        private static Sprite _sprite;
        private static Texture2D _texture;
        private static int _owners;

        public static Sprite Acquire()
        {
            if (_sprite == null)
                Create();
            _owners++;
            return _sprite;
        }

        public static void Release(Sprite sprite)
        {
            if (!ReferenceEquals(sprite, _sprite) || _owners == 0)
                return;
            if (--_owners != 0)
                return;

            var oldSprite = _sprite;
            var oldTexture = _texture;
            _sprite = null;
            _texture = null;
            DestroyTransient(oldSprite);
            DestroyTransient(oldTexture);
        }

        private static void Create()
        {
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "Runtime Brigade Representative Texture",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            try
            {
                var pixels = new Color32[Width * Height];
                var outline = new Color32(42, 48, 56, 255);
                var body = new Color32(255, 255, 255, 255);
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    if (InsideBody(x, y))
                        pixels[y * Width + x] = body;
                    else if (InsideBody(x - 1, y) || InsideBody(x + 1, y) ||
                             InsideBody(x, y - 1) || InsideBody(x, y + 1))
                        pixels[y * Width + x] = outline;
                }

                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                var sprite = Sprite.Create(texture, new Rect(0f, 0f, Width, Height),
                    new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect,
                    Vector4.zero, false);
                if (sprite == null)
                    throw new System.InvalidOperationException("Failed to create brigade silhouette.");
                sprite.name = "Runtime Brigade Representative";
                sprite.hideFlags = HideFlags.DontSave;
                _texture = texture;
                _sprite = sprite;
            }
            catch
            {
                DestroyTransient(texture);
                throw;
            }
        }

        // Front-facing neutral pose. All coordinates are pixels within a
        // transparent 40x64 canvas. White fill receives the existing state
        // tint; the dark outline keeps it readable over module colors.
        private static bool InsideBody(int x, int y)
        {
            float dx = Mathf.Abs(x - 19.5f);
            float headY = (y - 53f) / 7f;
            bool helmet = dx * dx / 56.25f + headY * headY <= 1f;
            bool chin = y >= 45 && y <= 52 && dx <= 5.5f;
            bool neck = y >= 42 && y <= 46 && dx <= 3.5f;
            bool torso = y >= 24 && y <= 44 && dx <= (y >= 38 ? 8.5f : 7f);
            bool arms = y >= 27 && y <= 41 && Mathf.Abs(dx - (10.5f + (41 - y) * 0.18f)) <= 2.5f;
            bool legs = y >= 7 && y <= 25 && dx >= (y >= 22 ? 0f : 2f) && dx <= 7.5f;
            bool boots = y >= 4 && y <= 8 && dx >= 2.5f && dx <= 9.5f;
            return helmet || chin || neck || torso || arms || legs || boots;
        }

        private static void DestroyTransient(Object item)
        {
            if (item == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(item);
            else
                Object.DestroyImmediate(item);
        }
    }
}
