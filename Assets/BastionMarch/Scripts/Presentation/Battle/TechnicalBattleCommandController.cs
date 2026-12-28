using System;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Explicit runtime boundary between the technical HUD and its scenario.
    /// The scene view remains a snapshot renderer. The controller never
    /// exposes the live coordinator or the local turn sessions.
    /// </summary>
    public sealed class TechnicalBattleCommandController
    {
        private readonly TechnicalBattleScenario _scenario;
        private readonly TechnicalBattleSceneView _view;
        private TechnicalBattleScenarioSnapshot _published;

        public TechnicalBattleCommandController(TechnicalBattleScenario scenario, TechnicalBattleSceneView view)
        {
            _scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
            _view = view != null ? view : throw new ArgumentNullException(nameof(view));
            Publish();
        }

        internal bool IsBoundTo(ITechnicalBattleHudSource source) => ReferenceEquals(_view, source);
        internal TechnicalBattleScenarioSnapshot Snapshot =>
            _view != null && ReferenceEquals(_view.State, _published) ? _published : null;

        private void Publish()
        {
            _published = _scenario.Capture();
            _view.Render(_published);
        }

        private TechnicalBattlePlanningFailure Execute(TechnicalBattleScenarioSnapshot expected,
            Func<TechnicalBattlePlanningFailure> command)
        {
            if (expected == null || !ReferenceEquals(expected, Snapshot))
                return TechnicalBattlePlanningFailure.StaleSnapshot;
            var result = command();
            // Even a rejected phase attempt can create a canonical power
            // budget. Always renew the token and render authoritative facts.
            Publish();
            return result;
        }

        internal TechnicalBattlePlanningFailure Prepare(TechnicalBattleScenarioSnapshot expected,
            TechnicalBattleAimDraft aim, int phase, Guid crew) =>
            Execute(expected, () => _scenario.TryQueuePreparation(expected, aim, phase, crew));

        internal TechnicalBattlePlanningFailure Reload(TechnicalBattleScenarioSnapshot expected,
            Guid participant, Guid module, string mount, int phase, Guid crew) =>
            Execute(expected, () => _scenario.TryQueueReload(expected, participant, module, mount, phase, crew));

        internal TechnicalBattlePlanningFailure Fire(TechnicalBattleScenarioSnapshot expected,
            TechnicalBattleAimDraft aim, int phase, Guid? crew) =>
            Execute(expected, () => _scenario.TryQueueFire(expected, aim, phase, crew));

        internal TechnicalBattlePlanningFailure Cancel(TechnicalBattleScenarioSnapshot expected, Guid orderId, bool fire) =>
            Execute(expected, () => fire ? _scenario.TryCancelFire(expected, orderId) :
                _scenario.TryCancelWeaponWork(expected, orderId));

        internal TechnicalBattlePlanningFailure Confirm(TechnicalBattleScenarioSnapshot expected) =>
            Execute(expected, () => _scenario.TryConfirmPlanning(expected));

        internal TechnicalBattlePlanningFailure Advance(TechnicalBattleScenarioSnapshot expected) =>
            Execute(expected, () => _scenario.TryAdvancePhase(expected));

        internal TechnicalBattlePlanningFailure NextTurn(TechnicalBattleScenarioSnapshot expected) =>
            Execute(expected, () => _scenario.TryBeginNextTurn(expected));
    }
}
