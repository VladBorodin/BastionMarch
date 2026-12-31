using System;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Separate technical scene entry point. The scenario owns its coordinator;
    /// the view receives only disclosed snapshots. No turn advances automatically.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TechnicalBattleBootstrap : MonoBehaviour
    {
        [SerializeField] private TechnicalBattleSceneView _sceneView;
        [SerializeField] private TechnicalBattleScenarioKind _scenarioKind = TechnicalBattleScenarioKind.BastionDuel;
        [SerializeField] private TechnicalBattleIntelMode _intelMode = TechnicalBattleIntelMode.KnownContact;

        [SerializeField, Tooltip("Register one real test route in the mobile own structure (optional).")]
        private bool _demoBrigadeRoute;

        [SerializeField, Tooltip("Include real installed technical weapons with deployed gun crews.")]
        private bool _demoWeapons = true;

        [SerializeField, Tooltip("With Demo Weapons, start with two loaded guns of different cycle lengths.")]
        private bool _demoIndependentWeaponCycles;

        [SerializeField, Tooltip("With Demo Weapons, use the open observation firing range. Overrides other scenario and intel settings.")]
        private bool _demoDelivery;

        private TechnicalBattleScenario _scenario;

        private void Start()
        {
            if (_sceneView == null)
                throw new InvalidOperationException("Technical battle bootstrap requires its scene view.");
            if (!_demoWeapons)
                _scenario = TechnicalBattleScenario.Create(_scenarioKind, _intelMode, _demoBrigadeRoute);
            else if (_demoDelivery)
                _scenario = TechnicalBattleScenario.CreateDeliveryScenario();
            else if (_demoIndependentWeaponCycles)
                _scenario = TechnicalBattleScenario.CreateIndependentWeaponScenario(_scenarioKind, _intelMode, _demoBrigadeRoute);
            else
                _scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario(_scenarioKind, _intelMode, _demoBrigadeRoute);
            var commands = new TechnicalBattleCommandController(_scenario, _sceneView);
            if (_sceneView.SupportsTargetPane)
                TechnicalBattleHud.Attach(_sceneView.transform, _sceneView, commands);
            GameSettingsPanel.Attach(this);
        }
    }
}
