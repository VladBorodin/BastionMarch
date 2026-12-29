using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns.Resolution;
using BastionMarch.Simulation.Turns;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Battle
{
    public sealed partial class TechnicalBattleHud
    {
        // One extra pair of compact rows, plus weapon actions only when
        // the weapon roster is open. Leave both battlefield panes unblocked.
        private const float CommandRowFraction = 0.047f;
        private TechnicalBattleCommandController _commands;
        private RectTransform _commandStrip, _cycleRow, _planRow, _actionRow;
        private Button _confirmPlan, _advancePhase, _nextTurn, _cycleOrder, _cancelOrder;
        private Button _cyclePhase, _cycleCrew, _prepareWeapon, _reloadWeapon, _queueFire;
        private Text _phaseStatus, _commandStatus, _orderStatus, _orderCount;
        private Text _confirmLabel, _advanceLabel, _nextTurnLabel, _cycleOrderLabel, _cancelLabel;
        private Text _phaseLabel, _crewLabel, _prepareLabel, _reloadLabel, _fireLabel;
        private TechnicalBattleScenarioSnapshot _commandSnapshot;
        private OwnedWeaponPresentationState _commandWeapon;
        private TechnicalBattleAimDraft _commandAim;
        private int _plannedPhase = 1;
        private Guid? _crewId, _selectedOrderId;
        private Guid? _crewSource, _crewModule;
        private string _crewMount;
        private Guid[] _availableCrews = Array.Empty<Guid>();
        private PlannedOrder[] _displayedOrders = Array.Empty<PlannedOrder>();
        private TechnicalBattlePlanningFailure? _lastCommandResult;
        private bool _commandActionsVisible;
        private bool _commandDirty = true;
        private string _commandLocale;
        private float CurrentHeaderFraction => _commands == null ? HeaderFraction :
            HeaderFraction + CommandRowFraction * (_weaponsOpen ? 3f : 2f);

        private sealed class PlannedOrder
        {
            public Guid Id;
            public Guid Source;
            public Guid Module;
            public string Mount;
            public int Phase;
            public Guid? Crew;
            public bool IsFire;
            public bool IsReload;
            public BattleAimTarget Target;
            public TechnicalBattleWeaponWorkResult WorkResult;
        }

        private void BuildCommands()
        {
            _commandStrip = MakeRect("Battle command strip", _canvasRoot.transform,
                0f, 1f - CurrentHeaderFraction, 1f, 1f - HeaderFraction);
            _commandStrip.gameObject.AddComponent<Image>().color = new Color(0.075f, 0.095f, 0.12f, 1f);
            _cycleRow = MakeRect("Turn commands", _commandStrip, 0f, 0.5f, 1f, 1f);
            _planRow = MakeRect("Own weapon plan", _commandStrip, 0f, 0f, 1f, 0.5f);
            _actionRow = MakeRect("Weapon commands", _commandStrip, 0f, 0f, 1f, 1f / 3f);
            _actionRow.gameObject.SetActive(false);

            _phaseStatus = MakeText("Battle phase status", _cycleRow, 0.015f, 0.06f, 0.19f, 0.94f, TextAnchor.MiddleLeft);
            _confirmPlan = MakeButton("Confirm battle plan", _cycleRow, 0.20f, 0.08f, 0.35f, 0.92f, "",
                () => RunCommand(() => _commands.Confirm(_commandSnapshot)), out _confirmLabel);
            _advancePhase = MakeButton("Resolve battle phase", _cycleRow, 0.36f, 0.08f, 0.51f, 0.92f, "",
                () => RunCommand(() => _commands.Advance(_commandSnapshot)), out _advanceLabel);
            _nextTurn = MakeButton("Begin next battle turn", _cycleRow, 0.52f, 0.08f, 0.69f, 0.92f, "",
                () => RunCommand(() => _commands.NextTurn(_commandSnapshot)), out _nextTurnLabel);
            _commandStatus = MakeText("Battle command status", _cycleRow, 0.70f, 0.06f, 0.99f, 0.94f, TextAnchor.MiddleLeft);

            _orderCount = MakeText("Own fire outcome count", _planRow, 0.015f, 0.06f, 0.21f, 0.94f, TextAnchor.MiddleLeft);
            _orderStatus = MakeText("Selected own weapon order", _planRow, 0.22f, 0.06f, 0.72f, 0.94f, TextAnchor.MiddleLeft);
            _cycleOrder = MakeButton("Next own weapon order", _planRow, 0.73f, 0.08f, 0.84f, 0.92f, "",
                CycleOrder, out _cycleOrderLabel);
            _cancelOrder = MakeButton("Cancel own weapon order", _planRow, 0.85f, 0.08f, 0.99f, 0.92f, "",
                CancelOrder, out _cancelLabel);

            _cyclePhase = MakeButton("Choose planned action phase", _actionRow, 0.015f, 0.08f, 0.16f, 0.92f, "",
                () =>
                {
                    if (_commandSnapshot != null)
                        _plannedPhase = _plannedPhase % _commandSnapshot.Owned.Phase.ActionPhaseCount + 1;
                    _commandDirty = true;
                    RefreshCommands();
                }, out _phaseLabel);
            _cycleCrew = MakeButton("Choose weapon crew", _actionRow, 0.17f, 0.08f, 0.40f, 0.92f, "",
                CycleCrew, out _crewLabel);
            _prepareWeapon = MakeButton("Queue weapon preparation", _actionRow, 0.41f, 0.08f, 0.60f, 0.92f, "",
                () =>
                {
                    if (_crewId.HasValue)
                        RunCommand(() => _commands.Prepare(_commandSnapshot, _commandAim, _plannedPhase, _crewId.Value));
                }, out _prepareLabel);
            _reloadWeapon = MakeButton("Queue weapon reload", _actionRow, 0.61f, 0.08f, 0.78f, 0.92f, "",
                () =>
                {
                    if (_crewId.HasValue && _crewSource.HasValue && _commandWeapon != null && _commandSnapshot != null)
                        RunCommand(() => _commands.Reload(_commandSnapshot, _crewSource.Value,
                            _commandWeapon.ModuleId, _commandWeapon.MountKey, _plannedPhase, _crewId.Value));
                }, out _reloadLabel);
            _queueFire = MakeButton("Queue weapon fire", _actionRow, 0.79f, 0.08f, 0.99f, 0.92f, "",
                () =>
                {
                    if (_commandWeapon != null)
                        RunCommand(() => _commands.Fire(_commandSnapshot, _commandAim, _plannedPhase,
                            _commandWeapon.RequiredGunners > 0 ? _crewId : null));
                }, out _fireLabel);
        }

        private void RunCommand(Func<TechnicalBattlePlanningFailure> command)
        {
            _lastCommandResult = command();
            _commandDirty = true;
            Refresh();
        }

        private void CycleCrew()
        {
            int index = _crewId.HasValue ? Array.IndexOf(_availableCrews, _crewId.Value) : -1;
            _crewId = index + 1 < _availableCrews.Length ? _availableCrews[index + 1] : (Guid?)null;
            _commandDirty = true;
            RefreshCommands();
            RefreshWeapons();
        }

        private void CycleOrder()
        {
            int index = Array.FindIndex(_displayedOrders, item => item.Id == _selectedOrderId);
            if (_displayedOrders.Length != 0)
                _selectedOrderId = _displayedOrders[(index + 1) % _displayedOrders.Length].Id;
            _commandDirty = true;
            RefreshCommands();
        }

        private void CancelOrder()
        {
            var order = _displayedOrders.FirstOrDefault(item => item.Id == _selectedOrderId);
            if (order != null)
                RunCommand(() => _commands.Cancel(_commandSnapshot, order.Id, order.IsFire));
        }

        private static void SetRow(RectTransform row, float bottom, float top)
        {
            row.anchorMin = new Vector2(0f, bottom);
            row.anchorMax = new Vector2(1f, top);
        }

        // The intention is already disclosed and frozen. Never resolve a
        // contact-local point against authoritative enemy coordinates.
        private static string FormatOrderTarget(BattleAimTarget target, bool ready)
        {
            string Point(BattlePosition p) => "[" + p.X.ToString("0.#") + ", " + p.Y.ToString("0.#") + "]";
            if (target.Kind == BattleAimKind.WorldArea && target.Area.HasValue)
                return Label(ready, UiTextKeys.BattleAimArea, "Area") + " " +
                    Point(target.Area.Value.Min) + " – " + Point(target.Area.Value.Max);
            if (target.Kind == BattleAimKind.ParticipantLocalPoint && target.ParticipantId.HasValue)
                return Label(ready, UiTextKeys.BattleAimContact, "Contact") + " " +
                    target.ParticipantId.Value.ToString("N").Substring(0, 8) + " " + Point(target.Point.Value);
            return Label(ready, UiTextKeys.BattleAimWorld, "World") + " " + Point(target.Point.Value);
        }

        private static string FormatWorkFailure(TechnicalBattleWeaponWorkResult result, bool ready)
        {
            if (ready)
            {
                if (result.PreparationFailureReason is WeaponMountPreparationFailureReason preparation &&
                    preparation != WeaponMountPreparationFailureReason.None)
                    return BastionTexts.EnumLabel(preparation);
                if (result.ReloadFailureReason is WeaponMountReloadFailureReason reload &&
                    reload != WeaponMountReloadFailureReason.None)
                    return BastionTexts.EnumLabel(reload);
                if (result.AssessmentFailureReason != OrderPhaseAssessmentFailureReason.None)
                    return BastionTexts.EnumLabel(result.AssessmentFailureReason);
            }
            return Label(ready, UiTextKeys.BattleFireUnspecified, "Reason unavailable");
        }

        private void RefreshCommands()
        {
            if (_commands == null || _commandStrip == null)
                return;
            _commandStrip.gameObject.SetActive(true);
            if (_commandActionsVisible != _weaponsOpen)
            {
                _commandActionsVisible = _weaponsOpen;
                _commandDirty = true;
                _commandStrip.anchorMin = new Vector2(0f, 1f - CurrentHeaderFraction);
                SetRow(_cycleRow, _weaponsOpen ? 2f / 3f : 0.5f, 1f);
                SetRow(_planRow, _weaponsOpen ? 1f / 3f : 0f, _weaponsOpen ? 2f / 3f : 0.5f);
                _actionRow.gameObject.SetActive(_weaponsOpen);
                _source.TrySetHudTopFraction(CurrentHeaderFraction);
            }

            var previous = _commandSnapshot;
            var snapshot = _commands.Snapshot;
            var weapon = _weaponsOpen && snapshot != null ? _weapons?.SelectedWeapon : null;
            var aim = weapon == null ? null : _aim?.AimDraft;
            bool ready = BastionTexts.IsReady;
            string locale = ready ? BastionTexts.CurrentLanguageCode : null;
            if (!_commandDirty && ReferenceEquals(previous, snapshot) && ReferenceEquals(_commandWeapon, weapon) &&
                ReferenceEquals(_commandAim, aim) && _commandLocale == locale)
                return;
            _commandDirty = false;
            _commandLocale = locale;
            _commandSnapshot = snapshot;
            var phase = snapshot?.Owned.Phase;
            if (phase != null && previous?.Owned.Phase.TurnNumber != phase.TurnNumber)
                _plannedPhase = 1;
            bool planning = phase?.Stage == TurnStage.Planning;
            string T(string key, string fallback) => Label(ready, key, fallback);
            _confirmLabel.text = T(UiTextKeys.TurnConfirmPlan, "Confirm plan");
            _advanceLabel.text = T(UiTextKeys.TurnResolvePhase, "Resolve phase");
            _nextTurnLabel.text = T(UiTextKeys.TurnNextTurn, "Start next turn");
            _confirmPlan.interactable = planning;
            _advancePhase.interactable = phase?.Stage == TurnStage.ActionResolution;
            _nextTurn.interactable = phase?.Stage == TurnStage.TurnEnd;
            _phaseStatus.text = phase == null ? T(UiTextKeys.BattleCommandUnavailable, "Commands unavailable") :
                planning ? T(UiTextKeys.BattleCommandPlanning, "Planning") :
                phase.Stage == TurnStage.TurnEnd ? T(UiTextKeys.TurnEnd, "Turn completed.") :
                T(UiTextKeys.ActionPhaseLabel, "Action phase:") + " " + phase.CurrentActionPhase + "/" + phase.ActionPhaseCount;
            _commandStatus.text = !_lastCommandResult.HasValue ? "" :
                _lastCommandResult.Value == TechnicalBattlePlanningFailure.None ?
                    T(UiTextKeys.BattleCommandAccepted, "Command accepted") :
                    T(UiTextKeys.BattleCommandRejected, "Command rejected") +
                    (ready ? "\n" + BastionTexts.EnumLabel(_lastCommandResult.Value) : "");

            // Reconcile by immutable identity, not by a row index. Rebuild
            // the list only at a new published boundary or command token.
            if (!ReferenceEquals(previous, snapshot))
            {
                _displayedOrders = snapshot == null ? Array.Empty<PlannedOrder>() :
                    snapshot.OwnWeaponWork.Select(work => new PlannedOrder
                    {
                        Id = work.OrderId, Source = work.SourceParticipantId, Module = work.ModuleId,
                        Mount = work.MountKey, Phase = work.ActionPhase,
                        Crew = work.BrigadeId, IsReload = work.Kind == TechnicalBattleWeaponWorkKind.Reload,
                        Target = work.Target, WorkResult = work.Result
                    }).Concat(snapshot.OwnFirePlan.Select(fire => new PlannedOrder
                    {
                        Id = fire.OrderId, Source = fire.SourceParticipantId, Module = fire.ModuleId,
                        Mount = fire.MountKey, Phase = fire.ActionPhase,
                        Crew = fire.BrigadeId, IsFire = true, Target = fire.Target
                    })).OrderBy(item => item.Phase).ThenBy(item => item.Id).ToArray();
            }
            int orderIndex = Array.FindIndex(_displayedOrders, item => item.Id == _selectedOrderId);
            if (orderIndex < 0 && _displayedOrders.Length > 0)
                orderIndex = 0;
            var order = orderIndex < 0 ? null : _displayedOrders[orderIndex];
            _selectedOrderId = order?.Id;
            _cycleOrderLabel.text = T(UiTextKeys.BattleCommandNextOrder, "Next order");
            _cancelLabel.text = T(UiTextKeys.BattleCommandCancel, "Cancel order");
            _cycleOrder.interactable = _displayedOrders.Length > 1;
            _cancelOrder.interactable = planning && order != null;
            int completed = (snapshot?.OwnFireOutcomes.Count(item => item.Outcome == TechnicalBattleFireOutcome.Fired) ?? 0)
                + _displayedOrders.Count(item => item.WorkResult?.WasCommitted == true);
            int skipped = (snapshot?.OwnFireOutcomes.Count(item => item.Outcome == TechnicalBattleFireOutcome.Skipped) ?? 0)
                + _displayedOrders.Count(item => item.WorkResult?.WasCommitted == false);
            _orderCount.text = T(UiTextKeys.BattleCommandOrders, "Weapon orders") + ": " + _displayedOrders.Length +
                "\n" + T(UiTextKeys.BattleOrdersCompleted, "Completed") + ": " + completed + " | " +
                T(UiTextKeys.BattleCommandSkipped, "Skipped") + ": " + skipped;
            if (order == null)
                _orderStatus.text = T(UiTextKeys.BattleCommandNoOrders, "No weapon orders");
            else
            {
                snapshot.Owned.TryGetBastion(order.Source, out var source);
                var outcome = order.IsFire ? snapshot.OwnFireOutcomes.FirstOrDefault(item =>
                    item.OrderId == order.Id && item.SourceParticipantId == order.Source &&
                    item.ModuleId == order.Module && item.MountKey == order.Mount) : null;
                OwnedWeaponPresentationState mount = null;
                source?.WeaponRoster.TryGetWeapon(order.Module, order.Mount, out mount);
                string description = order.IsFire ? T(UiTextKeys.BattleCommandFire, "Fire") :
                    order.IsReload ? T(UiTextKeys.BattleCommandReload, "Reload") :
                    T(UiTextKeys.BattleCommandPrepare, "Prepare / aim");
                string address = mount == null ? order.Mount : order.Mount + " [" + mount.Position.X + "," + mount.Position.Deck + "]";
                string crew = order.Crew.HasValue && source != null && source.BrigadeTasks.TryGetTask(order.Crew.Value, out var task)
                    ? " | #" + task.Brigade.Number : "";
                string result = "";
                string detail = order.Target == null ? "" : FormatOrderTarget(order.Target, ready);
                if (outcome?.Outcome == TechnicalBattleFireOutcome.Fired)
                    result = " | " + T(UiTextKeys.BattleCommandFired, "Fired");
                else if (order.WorkResult?.WasCommitted == true)
                    result = " | " + T(UiTextKeys.BattleWorkApplied, "Step completed");
                else if (outcome?.Outcome == TechnicalBattleFireOutcome.Skipped || order.WorkResult?.WasCommitted == false)
                {
                    result = " | " + T(UiTextKeys.BattleCommandSkipped, "Skipped");
                    string reason = order.IsFire ? BastionTexts.FireFailure(outcome.FailureReason)
                        : FormatWorkFailure(order.WorkResult, ready);
                    detail = detail.Length == 0 ? reason : reason + " | " + detail;
                }
                _orderStatus.text = (orderIndex + 1) + "/" + _displayedOrders.Length + " | " +
                    T(UiTextKeys.ActionPhaseLabel, "Action phase:") + " " + order.Phase + " | " +
                    description + " | " + address + crew + result +
                    (detail.Length == 0 ? "" : "\n" + detail);
            }

            // Selection stays local to the command surface. No automatic
            // assignment or implicit firing when a mount is selected.
            _commandWeapon = weapon;
            _commandAim = aim;
            var own = weapon == null ? null : _weapons.OwnBastion;
            if (_crewSource != own?.ParticipantId || _crewModule != weapon?.ModuleId || _crewMount != weapon?.MountKey)
            {
                _crewId = null;
                _crewSource = own?.ParticipantId;
                _crewModule = _commandWeapon?.ModuleId;
                _crewMount = _commandWeapon?.MountKey;
            }
            _availableCrews = own == null ? Array.Empty<Guid>() : own.Bastion.Brigades
                .Where(item => item.CurrentModuleId == _commandWeapon.ModuleId && !item.IsDisbanded &&
                    item.WorkCapablePersonnel > 0).OrderBy(item => item.Number).Select(item => item.BrigadeId).ToArray();
            if (_crewId.HasValue && !Array.Exists(_availableCrews, id => id == _crewId.Value))
                _crewId = null;
            _cyclePhase.interactable = planning;
            _cycleCrew.interactable = planning && _availableCrews.Length > 0;
            _phaseLabel.text = T(UiTextKeys.ActionPhaseLabel, "Action phase:") + " " + _plannedPhase;
            _crewLabel.text = _crewId.HasValue && own.BrigadeTasks.TryGetTask(_crewId.Value, out var selectedCrew)
                ? T(UiTextKeys.BattleCommandCrew, "Crew") + " #" + selectedCrew.Brigade.Number :
                T(UiTextKeys.BattleCommandChooseCrew, "Choose crew");
            string planPrefix = T(UiTextKeys.BattleCommandQueue, "Plan:") + " ";
            _prepareLabel.text = planPrefix + T(UiTextKeys.BattleCommandPrepare, "Prepare / aim");
            _reloadLabel.text = planPrefix + T(UiTextKeys.BattleCommandReload, "Reload");
            _fireLabel.text = planPrefix + T(UiTextKeys.BattleCommandFire, "Fire");
            var readiness = _commandWeapon != null ? _aim?.WeaponReadiness : null;
            bool hasAim = readiness != null && (readiness.Aim == TechnicalBattleAimCheck.Compatible ||
                readiness.Aim == TechnicalBattleAimCheck.NeedsPreparation);
            _prepareWeapon.interactable = planning && hasAim && _crewId.HasValue &&
                (_commandWeapon.Stage == WeaponMountStage.Idle || _commandWeapon.Stage == WeaponMountStage.Preparing ||
                 _commandWeapon.Stage == WeaponMountStage.Aiming || (_commandWeapon.Stage == WeaponMountStage.ReadyToFire &&
                    readiness.Aim == TechnicalBattleAimCheck.NeedsPreparation));
            _reloadWeapon.interactable = planning && _crewId.HasValue && _commandWeapon != null &&
                _commandWeapon.Stage == WeaponMountStage.Recovering && _commandWeapon.RemainingReloadPhases > 0;
            // Do not veto a future fire order based on present readiness,
            // ammunition or range. The confirmed phase preflight is authoritative.
            _queueFire.interactable = planning && hasAim && (_commandWeapon.RequiredGunners == 0 || _crewId.HasValue);
        }
    }
}
