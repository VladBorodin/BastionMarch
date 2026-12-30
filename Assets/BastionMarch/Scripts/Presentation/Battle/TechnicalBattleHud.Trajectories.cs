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
        private RectTransform _reports;
        private Text _reportText;
        private readonly TechnicalBattleContactEffects _effects = new();
        [SerializeField] private bool _contactEffectsEnabled = true;
        public bool ContactEffectsEnabled
        {
            get => _contactEffectsEnabled;
            set
            {
                _contactEffectsEnabled = value;
                if (!value) ClearContactEffects();
            }
        }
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
            _reports = MakeRect("Observed contacts", _canvasRoot.transform, 0.505f, 0.01f, 0.995f, 0.055f);
            var backing = _reports.gameObject.AddComponent<Image>();
            backing.color = new Color(0.055f, 0.085f, 0.12f, 0.91f);
            backing.raycastTarget = false;
            _reportText = MakeText("Contact reports", _reports, 0.015f, 0f, 0.985f, 1f, TextAnchor.MiddleLeft);
            _reportText.resizeTextMaxSize = 15;
            _reportText.color = new Color(1f, 0.83f, 0.52f);
            _reports.gameObject.SetActive(false);
        }

        public void ClearContactEffects()
        {
            _effects.Clear();
            ShowContactEffects();
        }

        private void ShowContactEffects()
        {
            if (_ownTrace != null) _ownTrace.ShowContactEffects(_effects);
            if (_targetTrace != null) _targetTrace.ShowContactEffects(_effects);
            if (_overviewTrace != null) _overviewTrace.ShowContactEffects(_effects);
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
            _effects.Sample(view != null ? view.State?.LastDelivery : null, Time.unscaledTime,
                visible && ContactEffectsEnabled);
            ShowContactEffects();
            bool ready = BastionTexts.IsReady;
            string locale = ready ? BastionTexts.CurrentLanguageCode : null;
            bool refreshText = changed || _traceLocale != locale;
            _traceLocale = locale;
            if (refreshText)
                ShowReports(snapshot, ready, frame != null ? 0.165f : show ? 0.085f : 0.01f);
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
            if (!refreshText)
                return;

            string forecast = _prediction == null ? "" :
                Label(ready, UiTextKeys.BattleForecast, "Forecast only") + "   " +
                string.Join("   ", _prediction.Spans.Select(span => span.Kind).Distinct()
                    .Select(kind => ready ? BastionTexts.EnumLabel(kind) : kind.ToString()));
            _traceLegend.text = forecast + (frame == null ? "" :
                (forecast.Length > 0 ? "\n" : "") + FormatDelivery(frame, ready));
        }

        private void ShowReports(TechnicalBattleScenarioSnapshot snapshot, bool ready, float bottom)
        {
            var history = snapshot?.ContactHistory;
            bool show = history != null && history.Count > 0;
            _reports.gameObject.SetActive(show);
            if (!show)
                return;
            _reports.anchorMin = new Vector2(0.505f, bottom);
            _reports.anchorMax = new Vector2(0.995f, bottom + 0.045f);
            string text = Label(ready, UiTextKeys.BattlePathContacts, "Contacts") + " " + history.Count;
            for (int i = Mathf.Max(0, history.Count - 3); i < history.Count; i++)
            {
                var item = history[i];
                text += $"    {item.Id.TurnNumber}/{item.Id.ActionPhase}  #{item.Id.Delivery.IndividualIndex + 1}" +
                    $"  X {item.Point.X:0.#}  Y {item.Point.Y:0.#}";
            }
            _reportText.text = text;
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
