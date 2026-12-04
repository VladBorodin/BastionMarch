using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Immutable outcome published only after a successful phase.</summary>
    public sealed class BattleExternalEncounterResult
    {
        public BattleExternalEncounterRequest Request { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public int PersonnelBefore { get; }
        public bool EncounterOccurred { get; }
        public int Casualties { get; }
        public int PersonnelAfter => PersonnelBefore - Casualties;
        public bool IsTotalLoss => PersonnelAfter == 0;

        internal BattleExternalEncounterResult(BattleExternalEncounterRequest request, int turnNumber, int actionPhase, int personnelBefore)
        {
            if (personnelBefore <= 0)
                throw new ArgumentOutOfRangeException(nameof(personnelBefore));

            Request = request;
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;
            PersonnelBefore = personnelBefore;
            EncounterOccurred = request.Sample < request.Probability;
            Casualties = EncounterOccurred ? Math.Min(request.CasualtiesOnEncounter, personnelBefore) : 0;
        }
    }
}
