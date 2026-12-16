using UnityEngine;

namespace BastionMarch.Presentation.Visuals
{
    /// <summary>
    /// Optional visual layers inside the existing normalized ModuleView root.
    /// Explicitly driven by presentation; never changes the footprint or collider.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModuleVisualLayers : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _fallback;
        [SerializeField] private SpriteRenderer _body;
        [SerializeField] private SpriteRenderer _equipment;
        [SerializeField] private SpriteRenderer _foreground;
        [SerializeField] private Transform _damageOverlay;
        [SerializeField] private Transform _effects;
        [SerializeField] private Transform _attachmentPoints;

        public SpriteRenderer Fallback => _fallback;
        public SpriteRenderer Body => _body;
        public SpriteRenderer Equipment => _equipment;
        public SpriteRenderer Foreground => _foreground;
        public Transform DamageOverlay => _damageOverlay;
        public Transform Effects => _effects;
        public Transform AttachmentPoints => _attachmentPoints;

        public bool HasValidBindings
        {
            get
            {
                if (_fallback == null || _fallback.transform != transform ||
                    _body == null || _equipment == null || _foreground == null)
                    return false;

                var children = new[] { _body.transform, _equipment.transform,
                    _foreground.transform, _damageOverlay, _effects, _attachmentPoints };
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i] == null || children[i].parent != transform)
                        return false;
                    for (int j = 0; j < i; j++)
                        if (children[i] == children[j])
                            return false;
                }
                return true;
            }
        }

        /// <summary>
        /// Shows the complete visual profile, or restores the technical fallback.
        /// A broken binding is not modified. No implicit lookup or state changes.
        /// </summary>
        public bool TryShowProfile(ModuleVisualProfile profile)
        {
            if (!HasValidBindings)
                return false;

            bool show = profile != null && profile.IsValid &&
                CanFit(profile.Body) && CanFit(profile.Equipment) && CanFit(profile.Foreground);
            SetLayer(_body, show ? profile.Body : null);
            SetLayer(_equipment, show ? profile.Equipment : null);
            SetLayer(_foreground, show ? profile.Foreground : null);
            _fallback.enabled = !show;
            return show;
        }

        private static bool CanFit(Sprite sprite)
        {
            if (sprite == null)
                return true;
            Vector2 size = sprite.rect.size / sprite.pixelsPerUnit;
            return size.x > 0f && size.y > 0f &&
                !float.IsInfinity(size.x) && !float.IsInfinity(size.y);
        }

        private static void SetLayer(SpriteRenderer renderer, Sprite sprite)
        {
            renderer.enabled = false;
            renderer.sprite = sprite;
            Transform layer = renderer.transform;
            layer.localRotation = Quaternion.identity;
            layer.localPosition = Vector3.zero;
            layer.localScale = Vector3.one;
            if (sprite == null)
                return;

            // Normalize the source canvas, not the opaque geometry. Transparent
            // padding and off-center pivots must not shift one layer against another.
            Vector2 size = sprite.rect.size / sprite.pixelsPerUnit;
            Vector2 center = (sprite.rect.size * 0.5f - sprite.pivot) / sprite.pixelsPerUnit;
            layer.localScale = new Vector3(1f / size.x, 1f / size.y, 1f);
            layer.localPosition = new Vector3(-center.x / size.x, -center.y / size.y, 0f);
            renderer.drawMode = SpriteDrawMode.Simple;
            renderer.enabled = true;
        }
    }
}
