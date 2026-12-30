using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Explicit grid-to-envelope configuration for one own structure.
    /// No live BastionBattleGridMapping, participant or module is retained.
    /// </summary>
    public sealed class TechnicalBattleGridLayout
    {
        public Guid ParticipantId { get; }
        public decimal CellWidth { get; }
        public decimal DeckHeight { get; }
        public BattlePosition LocalGridOrigin { get; }
        public BattleBounds LocalGridBounds { get; }

        public TechnicalBattleGridLayout(BastionBattleGridMapping mapping)
        {
            if (mapping == null)
                throw new ArgumentNullException(nameof(mapping));
            ParticipantId = mapping.Participant.Id;
            CellWidth = mapping.CellWidth;
            DeckHeight = mapping.DeckHeight;
            LocalGridOrigin = mapping.LocalGridOrigin;
            LocalGridBounds = mapping.LocalGridBounds;
        }
    }

    /// <summary>
    /// Only the read models allowed into the technical battle presentation.
    /// The external profile mapping is explicitly supplied by the scenario;
    /// absent grids do not imply an infantry/vehicle classification.
    /// </summary>
    public sealed class TechnicalBattleScenarioSnapshot
    {
        public OwnedBattlePresentationState Owned { get; }
        public BattleIntelPresentationState Intel { get; }
        public IReadOnlyList<TechnicalBattleGridLayout> OwnGridLayouts { get; }
        public IReadOnlyDictionary<Guid, string> OwnExternalVisualProfiles { get; }
        public IReadOnlyList<TechnicalBattlePlannedFireState> OwnFirePlan { get; }
        public bool IsFirePlanConfirmed { get; }
        public IReadOnlyList<TechnicalBattleWeaponWorkState> OwnWeaponWork { get; }
        public IReadOnlyList<TechnicalBattleFireOutcomeState> OwnFireOutcomes { get; }
        public TechnicalBattleDeliveryFrame LastDelivery { get; }
        public IReadOnlyList<TechnicalBattleDeliveryContact> ContactHistory { get; }

        internal TechnicalBattleScenarioSnapshot(OwnedBattlePresentationState owned,
            BattleIntelPresentationState intel, IReadOnlyList<TechnicalBattleGridLayout> ownGridLayouts,
            IReadOnlyDictionary<Guid, string> ownExternalVisualProfiles,
            IReadOnlyList<TechnicalBattlePlannedFireState> ownFirePlan, bool isFirePlanConfirmed,
            IReadOnlyList<TechnicalBattleWeaponWorkState> ownWeaponWork,
            IReadOnlyList<TechnicalBattleFireOutcomeState> ownFireOutcomes, TechnicalBattleDeliveryFrame lastDelivery,
            IReadOnlyList<TechnicalBattleDeliveryContact> contactHistory)
        {
            Owned = owned;
            Intel = intel;
            OwnGridLayouts = ownGridLayouts;
            OwnExternalVisualProfiles = ownExternalVisualProfiles;
            OwnFirePlan = ownFirePlan;
            IsFirePlanConfirmed = isFirePlanConfirmed;
            OwnWeaponWork = ownWeaponWork;
            OwnFireOutcomes = ownFireOutcomes;
            LastDelivery = lastDelivery;
            ContactHistory = contactHistory;
        }
    }
}
