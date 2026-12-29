using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Battle
{
    public sealed partial class TechnicalBattleHud
    {
        private TechnicalBattleSceneView _trajectoryView;
        private RectTransform _trajectories;
        private TechnicalBattleTrajectoryGraphic _ownTrace, _targetTrace, _overviewTrace;
        private Text _traceLegend;
        private TechnicalBattleScenarioSnapshot _traceSnapshot;
        private TechnicalBattleAimDraft _traceDraft;
        private TechnicalBattleTrajectoryPrediction _prediction;
        private TechnicalBattleIntelOutline? _overviewFocus;
        private string _traceLocale;

        private void BuildTrajectories(TechnicalBattleSceneView view)
        {
            _trajectoryView = view;
            _trajectories = MakeRect("Battle trajectories", _canvasRoot.transform, 0f, 0f, 1f, 1f);
            TechnicalBattleTrajectoryGraphic Pane(string name)
            {
                var clip = MakeRect(name, _trajectories, 0f, 0f, 1f, 1f);
                clip.gameObject.AddComponent<RectMask2D>();
                var rect = MakeRect("Path", clip, 0f, 0f, 1f, 1f);
                var graphic = rect.gameObject.AddComponent<TechnicalBattleTrajectoryGraphic>();
                graphic.raycastTarget = false;
                return graphic;
            }

            _ownTrace = Pane("Own trajectory pane");
            _targetTrace = Pane("Target trajectory pane");
            var overview = MakeRect("Delivery overview", _trajectories, 0.505f, 0.085f, 0.995f, 0.165f);
            var field = overview.gameObject.AddComponent<Image>();
            field.color = new Color(0.055f, 0.085f, 0.12f, 0.87f);
            field.raycastTarget = false;
            _overviewTrace = MakeRect("Observed path", overview, 0f, 0f, 1f, 1f)
                .gameObject.AddComponent<TechnicalBattleTrajectoryGraphic>();
            _overviewTrace.raycastTarget = false;
            var strip = MakeRect("Trajectory strip", _trajectories, 0.505f, 0.01f, 0.995f, 0.085f);
            var background = strip.gameObject.AddComponent<Image>();
            background.color = new Color(0.035f, 0.055f, 0.08f, 0.87f);
            background.raycastTarget = false;
            _traceLegend = MakeText("Trajectory legend", strip, 0.015f, 0.04f, 0.985f, 0.96f, TextAnchor.MiddleLeft);
            _traceLegend.resizeTextMaxSize = 16;
            _trajectories.gameObject.SetActive(false);
        }

        private void RefreshTrajectories()
        {
            if (_trajectories == null)
                return;
            var view = _trajectoryView;
            bool visible = view != null && view.isActiveAndEnabled && view.IsTargetPaneVisible;
            var snapshot = visible ? view.State : null;
            var draft = snapshot?.Owned.Phase.Stage == TurnStage.Planning && !view.IsPreviewingArea
                ? view.AimDraft : null;
            bool changed = !ReferenceEquals(snapshot, _traceSnapshot) || !ReferenceEquals(draft, _traceDraft);
            if (changed)
            {
                _traceSnapshot = snapshot;
                _traceDraft = draft;
                _prediction = draft == null ? null :
                    TechnicalBattleTrajectoryPrediction.Build(snapshot, view.SelectedWeapon, draft);
            }

            var frame = snapshot?.LastDelivery;
            bool show = frame != null || _prediction != null;
            if (_trajectories.gameObject.activeSelf != show)
                _trajectories.gameObject.SetActive(show);
            if (!show)
                return;

            _ownTrace.Show(view.OwnCamera, view.Projection, _prediction, frame);
            _targetTrace.Show(view.TargetCamera, view.Projection, _prediction, frame);
            var observation = view.FocusedObservation;
            if (changed || _overviewFocus.HasValue != observation.HasValue ||
                (observation.HasValue && !TechnicalBattleCameraFrame.SameObservation(_overviewFocus.Value, observation.Value)))
            {
                _overviewFocus = observation;
                var overview = _overviewTrace.transform.parent.gameObject;
                if (frame != null && observation is TechnicalBattleIntelOutline focus &&
                    BattleParticipantCoordinateProjection.TryCreate(view.OwnBastion, out var own) &&
                    own.TryGetBattleBounds(out var bounds))
                {
                    overview.SetActive(true);
                    _overviewTrace.ShowOverview(frame, bounds, focus.Bounds);
                }
                else
                    overview.SetActive(false);
            }
            bool ready = BastionTexts.IsReady;
            string locale = ready ? BastionTexts.CurrentLanguageCode : null;
            if (!changed && _traceLocale == locale)
                return;
            _traceLocale = locale;

            string forecast = _prediction == null ? "" :
                Label(ready, UiTextKeys.BattleForecast, "Forecast only") + "   " +
                string.Join("   ", _prediction.Spans.Select(span => span.Kind).Distinct()
                    .Select(kind => ready ? BastionTexts.EnumLabel(kind) : kind.ToString()));
            _traceLegend.text = forecast + (frame == null ? "" :
                (forecast.Length > 0 ? "\n" : "") + FormatDelivery(frame, ready));
        }

        private static string FormatDelivery(TechnicalBattleDeliveryFrame frame, bool ready)
        {
            string T(string key, string fallback) => Label(ready, key, fallback);
            string time = T(UiTextKeys.BattleObservedStep, "Observed T/P") + " " +
                frame.TurnNumber + "/" + frame.ActionPhase;
            // Coincident rounds still have independent identities. Summarize them
            // only in the label. Coordinates remain readable between the two panes.
            var groups = frame.Traces.GroupBy(t => (t.Mode, t.Status, t.End));
            return time + "   " + string.Join("   ", groups.Select(group =>
            {
                var key = group.Key;
                string mode = key.Mode == WeaponDeliveryMode.InstantBeam ?
                    T(UiTextKeys.BattleBeam, "Beam") : T(UiTextKeys.BattleProjectile, "Projectile");
                string status = ready ? BastionTexts.EnumLabel(key.Status) : key.Status.ToString();
                string end = key.End is BattlePosition p ? $"  X {p.X:0.#}  Y {p.Y:0.#}" : "";
                int contacts = group.Sum(t => t.Contacts.Count);
                return mode + " ×" + group.Count() + " " + status + end +
                    (contacts == 0 ? "" : " " + T(UiTextKeys.BattlePathContacts, "Contacts") + " " + contacts);
            }));
        }
    }
}
