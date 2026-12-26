using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Technical sprite view for an explicitly supplied owned external
    /// participant. The root is anchored at the center of the lower edge;
    /// the sprite is fitted to the envelope regardless of its pivot.
    /// Parent coordinates must use the caller's common battle-space scale.
    /// No module layout, Collider, movement or target-selection logic.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExternalParticipantView : MonoBehaviour
    {
        private SpriteRenderer _body;

        public OwnedExternalParticipantState State { get; private set; }
        public bool IsBound => State != null;

        internal readonly struct PreparedRender
        {
            public OwnedExternalParticipantState State { get; }
            public Sprite Sprite { get; }
            public Vector2 Position { get; }
            public Vector3 BodyOffset { get; }
            public Vector3 BodyScale { get; }

            public PreparedRender(OwnedExternalParticipantState state, Sprite sprite,
                Vector2 position, Vector3 bodyOffset, Vector3 bodyScale)
            {
                State = state;
                Sprite = sprite;
                Position = position;
                BodyOffset = bodyOffset;
                BodyScale = bodyScale;
            }
        }

        public void Render(OwnedExternalParticipantState state, Sprite sprite, float unityUnitsPerBattleUnit) =>
            ApplyPrepared(PrepareRender(state, sprite, unityUnitsPerBattleUnit));

        // The roster can prepare every projection before changing any view.
        internal static PreparedRender PrepareRender(OwnedExternalParticipantState state,
            Sprite sprite, float unityUnitsPerBattleUnit)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (sprite == null)
                throw new ArgumentNullException(nameof(sprite));
            ValidateScale(unityUnitsPerBattleUnit);

            var bounds = sprite.bounds;
            if (!IsFinitePositive(bounds.size.x) || !IsFinitePositive(bounds.size.y))
                throw new ArgumentException("Sprite requires nonzero finite bounds.", nameof(sprite));

            // Validate the entire projection before changing the current view.
            float x = ToSceneUnits(state.Position.X, unityUnitsPerBattleUnit);
            float y = ToSceneUnits(state.Position.Y, unityUnitsPerBattleUnit);
            float width = ToSceneUnits(state.Width, unityUnitsPerBattleUnit);
            float height = ToSceneUnits(state.Height, unityUnitsPerBattleUnit);
            float scaleX = width / bounds.size.x;
            float scaleY = height / bounds.size.y;
            float signedScaleX = state.Facing == BattleFacing.Left ? -scaleX : scaleX;
            float offsetX = -bounds.center.x * signedScaleX;
            float offsetY = -bounds.min.y * scaleY;

            if (!IsFinitePositive(scaleX) || !IsFinitePositive(scaleY) ||
                !IsFinite(offsetX) || !IsFinite(offsetY))
                throw new ArgumentOutOfRangeException(nameof(unityUnitsPerBattleUnit), "Sprite projection exceeds scene precision.");

            return new PreparedRender(state, sprite, new Vector2(x, y),
                new Vector3(offsetX, offsetY, 0f), new Vector3(signedScaleX, scaleY, 1f));
        }

        internal void ApplyPrepared(PreparedRender prepared)
        {
            if (_body == null)
            {
                var body = new GameObject("External participant body");
                body.transform.SetParent(transform, false);
                _body = body.AddComponent<SpriteRenderer>();
            }

            transform.localPosition = new Vector3(prepared.Position.x, prepared.Position.y, transform.localPosition.z);
            _body.sprite = prepared.Sprite;
            _body.transform.localPosition = prepared.BodyOffset;
            _body.transform.localScale = prepared.BodyScale;
            _body.enabled = true;
            State = prepared.State;
        }

        public void Clear()
        {
            State = null;
            if (_body != null)
            {
                _body.enabled = false;
                _body.sprite = null;
            }
        }

        internal static void ValidateScale(float unityUnitsPerBattleUnit)
        {
            if (!IsFinitePositive(unityUnitsPerBattleUnit))
                throw new ArgumentOutOfRangeException(nameof(unityUnitsPerBattleUnit));
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool IsFinitePositive(float value) => IsFinite(value) && value > 0f;

        private static float ToSceneUnits(decimal value, float scale)
        {
            float result = (float)((double)value * scale);
            if (!IsFinite(result))
                throw new ArgumentOutOfRangeException(nameof(scale), "Battle coordinate exceeds scene precision.");
            return result;
        }
    }
}
