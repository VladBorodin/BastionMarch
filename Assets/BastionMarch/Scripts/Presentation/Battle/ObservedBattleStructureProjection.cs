using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Joins two independently disclosed reports for the same viewer and
    /// participant. Never fits an old plan to a different envelope or resolves
    /// a true participant. Grid coordinates follow the observed facing.
    /// </summary>
    public sealed class ObservedBattleStructureProjection
    {
        private readonly BattleParticipantCoordinateProjection _pose;

        public ObservedBattleStructureState Structure { get; }
        public ObservedBattleContactState Contact { get; }
        public BattleBounds GridBattleBounds { get; }

        private ObservedBattleStructureProjection(ObservedBattleStructureState structure,
            ObservedBattleContactState contact, BattleParticipantCoordinateProjection pose, BattleBounds bounds)
        {
            Structure = structure;
            Contact = contact;
            _pose = pose;
            GridBattleBounds = bounds;
        }

        public static bool TryCreate(BattleIntelPresentationState intel, Guid participantId,
            out ObservedBattleStructureProjection projection)
        {
            projection = null;
            if (intel == null || !intel.TryGetStructure(participantId, out var structure) ||
                !intel.TryGetContact(participantId, out var contact) ||
                !BattleParticipantCoordinateProjection.TryCreate(contact, out var pose) ||
                !pose.TryLocalBoundsToBattle(structure.Plan.LocalGridBounds, out var bounds))
                return false;

            projection = new ObservedBattleStructureProjection(structure, contact, pose, bounds);
            return true;
        }

        public bool TryGetCellBounds(GridPosition cell, out BattleBounds bounds)
        {
            bounds = default;
            return Structure.Plan.Contains(cell) && TryGetBounds(cell, new GridSize(1, 1), out bounds);
        }

        public bool TryGetModuleBounds(BattleIntelModuleFootprint module, out BattleBounds bounds)
        {
            bounds = default;
            // Do not accept an unrelated footprint, even if its coordinates fit.
            return module != null && Structure.Plan.Modules.Contains(module) &&
                TryGetBounds(module.Position, module.Size, out bounds);
        }

        private bool TryGetBounds(GridPosition position, GridSize size, out BattleBounds bounds)
        {
            bounds = default;
            try
            {
                var plan = Structure.Plan;
                var min = new BattlePosition(plan.LocalGridOrigin.X + position.X * plan.CellWidth,
                    plan.LocalGridOrigin.Y + position.Deck * plan.DeckHeight);
                var max = new BattlePosition(plan.LocalGridOrigin.X + ((decimal)position.X + size.Width) * plan.CellWidth,
                    plan.LocalGridOrigin.Y + ((decimal)position.Deck + size.Height) * plan.DeckHeight);
                if (max.X <= min.X || max.Y <= min.Y)
                    return false;
                return _pose.TryLocalBoundsToBattle(new BattleBounds(min, max), out bounds);
            }
            catch (OverflowException)
            {
                return false;
            }
        }
    }

    /// <summary>One technical region of disclosed grid evidence, not a live module or hit target.</summary>
    public readonly struct TechnicalBattleStructureRegion
    {
        public Guid ParticipantId { get; }
        public GridPosition Position { get; }
        public GridSize Size { get; }
        public BattleIntelStructuralCellKnowledge Knowledge { get; }
        public string DefinitionId { get; }
        public BattleBounds Bounds { get; }
        public BattleStructureFreshness StructureFreshness { get; }
        public BattleContactFreshness ContactFreshness { get; }

        internal TechnicalBattleStructureRegion(ObservedBattleStructureProjection projection,
            GridPosition position, GridSize size, BattleIntelStructuralCellKnowledge knowledge,
            string definitionId, BattleBounds bounds)
        {
            ParticipantId = projection.Structure.ParticipantId;
            Position = position;
            Size = size;
            Knowledge = knowledge;
            DefinitionId = definitionId;
            Bounds = bounds;
            StructureFreshness = projection.Structure.Freshness;
            ContactFreshness = projection.Contact.Freshness;
        }
    }

    public static class TechnicalBattleStructureGeometry
    {
        // Only this temporary region-per-cell renderer has a preview budget.
        // Oversized disclosed plans remain intact in the intel read model.
        public const int MaxPreviewCells = 2048;

        public static bool TryGetRegions(ObservedBattleStructureProjection projection,
            out IReadOnlyList<TechnicalBattleStructureRegion> regions)
        {
            regions = Array.Empty<TechnicalBattleStructureRegion>();
            if (projection == null)
                return false;
            var plan = projection.Structure.Plan;
            if ((long)plan.Width * plan.DeckCount > MaxPreviewCells)
                return false;

            var result = new List<TechnicalBattleStructureRegion>();
            foreach (var module in plan.Modules)
            {
                if (!projection.TryGetModuleBounds(module, out var bounds))
                    return false;
                result.Add(new TechnicalBattleStructureRegion(projection, module.Position, module.Size,
                    BattleIntelStructuralCellKnowledge.ObservedModule, module.DefinitionId, bounds));
            }

            var cellSize = new GridSize(1, 1);
            for (int deck = 0; deck < plan.DeckCount; deck++)
                for (int x = 0; x < plan.Width; x++)
                {
                    var cell = new GridPosition(x, deck);
                    var knowledge = plan.GetCellKnowledge(cell);
                    // Known void is not a compartment. Multi-cell modules get
                    // one region for their whole disclosed footprint.
                    if (knowledge == BattleIntelStructuralCellKnowledge.OutsideHull ||
                        knowledge == BattleIntelStructuralCellKnowledge.ObservedModule)
                        continue;
                    if (!projection.TryGetCellBounds(cell, out var bounds))
                        return false;
                    result.Add(new TechnicalBattleStructureRegion(projection, cell, cellSize, knowledge, null, bounds));
                }
            regions = result.AsReadOnly();
            return true;
        }
    }
}
