using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Explicit affine mapping between the shared battle plane and one Unity
    /// world XY plane. The local view may choose a different reference origin
    /// and uniform positive scale. No Camera.main, physics or grid snapping.
    /// Float scene/screen coordinates are approximate; battle intentions
    /// retain Simulation's decimal coordinates.
    /// </summary>
    public sealed class BattleSceneCoordinateProjection
    {
        public BattlePosition BattleOrigin { get; }
        public Vector3 SceneOrigin { get; }
        public float UnityUnitsPerBattleUnit { get; }

        public BattleSceneCoordinateProjection(BattlePosition battleOrigin, Vector3 sceneOrigin,
            float unityUnitsPerBattleUnit)
        {
            if (!IsFinite(sceneOrigin))
                throw new ArgumentOutOfRangeException(nameof(sceneOrigin));
            if (!IsFinite(unityUnitsPerBattleUnit) || unityUnitsPerBattleUnit <= 0f)
                throw new ArgumentOutOfRangeException(nameof(unityUnitsPerBattleUnit));

            BattleOrigin = battleOrigin;
            SceneOrigin = sceneOrigin;
            UnityUnitsPerBattleUnit = unityUnitsPerBattleUnit;
        }

        public bool TryBattleToScene(BattlePosition battlePoint, out Vector3 scenePoint)
        {
            scenePoint = default;
            try
            {
                // Subtract in decimal before conversion, preserving small
                // local offsets around a large battle-coordinate origin.
                float x = (float)(SceneOrigin.x + (double)(battlePoint.X - BattleOrigin.X) * UnityUnitsPerBattleUnit);
                float y = (float)(SceneOrigin.y + (double)(battlePoint.Y - BattleOrigin.Y) * UnityUnitsPerBattleUnit);
                if (!IsFinite(x) || !IsFinite(y))
                    return false;

                scenePoint = new Vector3(x, y, SceneOrigin.z);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        /// <summary>Convert XY on this projection's plane, not an arbitrary depth.</summary>
        public bool TrySceneToBattle(Vector2 scenePoint, out BattlePosition battlePoint)
        {
            battlePoint = default;
            if (!IsFinite(scenePoint.x) || !IsFinite(scenePoint.y))
                return false;

            try
            {
                decimal x = (decimal)(((double)scenePoint.x - SceneOrigin.x) / UnityUnitsPerBattleUnit);
                decimal y = (decimal)(((double)scenePoint.y - SceneOrigin.y) / UnityUnitsPerBattleUnit);
                battlePoint = new BattlePosition(BattleOrigin.X + x, BattleOrigin.Y + y);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        /// <summary>
        /// Projects a battle point into the explicitly supplied camera's
        /// visible pixel rectangle. Off-screen or clipped coordinates fail.
        /// Screen pixels must be in that camera's display/target coordinates.
        /// </summary>
        public bool TryBattleToScreen(UnityCamera camera, BattlePosition battlePoint, out Vector2 screenPoint)
        {
            screenPoint = default;
            if (camera == null || !TryBattleToScene(battlePoint, out var scenePoint))
                return false;

            var projected = camera.WorldToScreenPoint(scenePoint);
            if (!IsVisibleDepth(camera, projected) ||
                !camera.pixelRect.Contains(new Vector2(projected.x, projected.y)))
                return false;

            screenPoint = new Vector2(projected.x, projected.y);
            return true;
        }

        /// <summary>
        /// Intersects the camera ray with this projection's fixed XY plane,
        /// not an object, collider, guessed depth or other camera.
        /// </summary>
        public bool TryScreenToBattle(UnityCamera camera, Vector2 screenPoint, out BattlePosition battlePoint)
        {
            battlePoint = default;
            if (camera == null || !IsFinite(screenPoint.x) || !IsFinite(screenPoint.y) ||
                !camera.pixelRect.Contains(screenPoint))
                return false;

            var ray = camera.ScreenPointToRay(new Vector3(screenPoint.x, screenPoint.y, 0f));
            if (!IsFinite(ray.origin) || !IsFinite(ray.direction) || ray.direction.z == 0f)
                return false;

            float distance = (SceneOrigin.z - ray.origin.z) / ray.direction.z;
            if (!IsFinite(distance) || distance < 0f)
                return false;

            var hit = ray.GetPoint(distance);
            if (!IsFinite(hit) || !IsVisibleDepth(camera, camera.WorldToScreenPoint(hit)))
                return false;

            return TrySceneToBattle(new Vector2(hit.x, hit.y), out battlePoint);
        }

        private static bool IsVisibleDepth(UnityCamera camera, Vector3 projected) =>
            IsFinite(projected) && projected.z >= camera.nearClipPlane && projected.z <= camera.farClipPlane;

        private static bool IsFinite(Vector3 point) =>
            IsFinite(point.x) && IsFinite(point.y) && IsFinite(point.z);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
