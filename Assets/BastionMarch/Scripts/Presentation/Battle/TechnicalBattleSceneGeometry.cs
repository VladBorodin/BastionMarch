using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Technical scene placement from declared read-model geometry. Neither
    /// scene decoration nor a grid's dimensions establishes an enemy pose.
    /// </summary>
    public static class TechnicalBattleSceneGeometry
    {
        public static void GetOwnGridPose(OwnedBattleBastionState own, TechnicalBattleGridLayout grid,
            BattleSceneCoordinateProjection projection, Vector2 viewCellSize, Vector2 viewOrigin,
            out Vector3 position, out Vector3 scale)
        {
            if (own == null || grid == null || projection == null ||
                own.ParticipantId != grid.ParticipantId ||
                !BattleParticipantCoordinateProjection.TryCreate(own, out var participant))
                throw new ArgumentException("Own grid must match a participant with declared geometry.");
            if (!FinitePositive(viewCellSize.x) || !FinitePositive(viewCellSize.y))
                throw new ArgumentException("Scene grid cell size must be finite and positive.", nameof(viewCellSize));

            if (!participant.TryLocalToBattle(grid.LocalGridOrigin, out var origin) ||
                !projection.TryBattleToScene(origin, out var sceneOrigin))
                throw new InvalidOperationException("Cannot project the declared grid origin.");

            float x = (float)grid.CellWidth * projection.UnityUnitsPerBattleUnit / viewCellSize.x;
            float y = (float)grid.DeckHeight * projection.UnityUnitsPerBattleUnit / viewCellSize.y;
            if (!FinitePositive(x) || !FinitePositive(y))
                throw new InvalidOperationException("Grid scale exceeds scene precision.");

            scale = new Vector3(participant.Facing == BattleFacing.Left ? -x : x, y,
                projection.UnityUnitsPerBattleUnit);
            position = sceneOrigin - Vector3.Scale(new Vector3(viewOrigin.x, viewOrigin.y, 0f), scale);
            if (!Finite(position.x) || !Finite(position.y) || !Finite(position.z))
                throw new InvalidOperationException("Grid position exceeds scene precision.");
        }

        // A contact with no disclosed geometry has no drawable envelope.
        // An area's bounds are its own observation, not an inferred contact.
        public static IReadOnlyList<TechnicalBattleIntelOutline> GetIntelOutlines(BattleIntelPresentationState intel)
        {
            if (intel == null)
                throw new ArgumentNullException(nameof(intel));

            var result = new List<TechnicalBattleIntelOutline>();
            foreach (var contact in intel.Contacts)
            {
                if (BattleParticipantCoordinateProjection.TryCreate(contact, out var projection) &&
                    projection.TryGetBattleBounds(out var bounds))
                    result.Add(new TechnicalBattleIntelOutline(contact.ParticipantId, bounds, false, contact.Freshness, contact.Plane));
            }
            foreach (var area in intel.Areas)
                result.Add(new TechnicalBattleIntelOutline(area.AreaId, area.Bounds, true, area.Freshness, area.Plane));
            return result.AsReadOnly();
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool FinitePositive(float value) => Finite(value) && value > 0f;
    }

    public readonly struct TechnicalBattleIntelOutline
    {
        public Guid ObservationId { get; }
        public int Plane { get; }
        public BattleBounds Bounds { get; }
        public bool IsArea { get; }
        public BattleContactFreshness Freshness { get; }

        internal TechnicalBattleIntelOutline(Guid id, BattleBounds bounds, bool isArea,
            BattleContactFreshness freshness, int plane)
        {
            ObservationId = id;
            Plane = plane;
            Bounds = bounds;
            IsArea = isArea;
            Freshness = freshness;
        }
    }
}
