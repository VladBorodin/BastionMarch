using System;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Separate technical scene entry point. The scenario owns its coordinator;
    /// the view receives only a disclosed initial read model. No turn advances.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TechnicalBattleBootstrap : MonoBehaviour
    {
        [SerializeField] private TechnicalBattleSceneView _sceneView;
        [SerializeField] private TechnicalBattleScenarioKind _scenarioKind = TechnicalBattleScenarioKind.BastionDuel;
        [SerializeField] private TechnicalBattleIntelMode _intelMode = TechnicalBattleIntelMode.KnownContact;

        private TechnicalBattleScenario _scenario;

        private void Start()
        {
            if (_sceneView == null)
                throw new InvalidOperationException("Technical battle bootstrap requires its scene view.");
            _scenario = TechnicalBattleScenario.Create(_scenarioKind, _intelMode);
            _sceneView.Render(_scenario.Capture());
            if (_sceneView.SupportsTargetPane)
                TechnicalBattleHud.Attach(_sceneView.transform, _sceneView);
        }
    }
}
