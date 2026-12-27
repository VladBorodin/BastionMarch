using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Localization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>Read-only display values and view navigation, never battle orders.</summary>
    public interface ITechnicalBattleHudSource
    {
        int TurnNumber { get; }
        bool SupportsTargetPane { get; }
        bool IsTargetPaneVisible { get; }
        IReadOnlyList<TechnicalBattleIntelOutline> AvailableObservations { get; }
        TechnicalBattleIntelOutline? FocusedObservation { get; }
        bool TryCycleObservation(int direction);
        bool TrySetTargetPaneVisible(bool visible);
        bool TrySetHudTopFraction(float fraction);
    }

    /// <summary>
    /// Temporary compact UGUI toolbar for the technical battle scene.
    /// No OnGUI, true enemy object, order authority, or serialized scene edit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TechnicalBattleHud : MonoBehaviour
    {
        public const float HeaderFraction = 0.085f;
        private ITechnicalBattleHudSource _source;
        private GameObject _canvasRoot;
        public Canvas OverlayCanvas { get; private set; }
        private RectTransform _bar;
        private Button _previous;
        private Button _next;
        private Button _toggle;
        private Text _turn;
        private Text _observation;
        private Text _toggleText;
        private Font _font;

        private int _lastTurn = -1;
        private int _lastCount = -1;
        private int _lastIndex = -1;
        private bool _lastArea;
        private bool _lastStale;
        private bool _lastVisible;
        private string _lastLocale;

        public static TechnicalBattleHud Attach(Transform parent, ITechnicalBattleHudSource source)
        {
            if (parent == null || source == null)
                throw new ArgumentException("HUD requires a parent and a presentation source.");
            if (!source.SupportsTargetPane)
                throw new InvalidOperationException("The technical HUD requires the side-view camera mode.");

            var existing = parent.GetComponent<TechnicalBattleHud>();
            if (existing != null)
            {
                if (!ReferenceEquals(existing._source, source))
                    throw new InvalidOperationException("The existing technical HUD is bound to another source.");
                return existing;
            }

            var hud = parent.gameObject.AddComponent<TechnicalBattleHud>();
            hud.Build(source);
            return hud;
        }

        private void Build(ITechnicalBattleHudSource source)
        {
            _source = source;
            // Keep the Screen Space Overlay Canvas at scene root, with an
            // explicit lifetime owner on the technical battle root.
            _canvasRoot = new GameObject("Technical battle HUD", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (_canvasRoot.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(_canvasRoot, gameObject.scene);
            OverlayCanvas = _canvasRoot.GetComponent<Canvas>();
            OverlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            OverlayCanvas.sortingOrder = 20;
            var scaler = _canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null)
                throw new InvalidOperationException("The built-in technical HUD font is unavailable.");

            // Only the visible toolbar has raycastable graphics. The canvas
            // itself must not intercept clicks on either battlefield pane.
            _bar = MakeRect("Battle controls", _canvasRoot.transform, 0f, 1f - HeaderFraction, 1f, 1f);
            var background = _bar.gameObject.AddComponent<Image>();
            background.color = new Color(0.075f, 0.095f, 0.12f, 1f);
            _turn = MakeText("Turn", _bar, 0.015f, 0.1f, 0.48f, 0.9f, TextAnchor.MiddleLeft);
            _previous = MakeButton("Previous observation", 0.505f, 0.55f, "<",
                () => { _source.TryCycleObservation(-1); Refresh(); }, out _);
            _observation = MakeText("Observation", _bar, 0.55f, 0.08f, 0.795f, 0.92f, TextAnchor.MiddleCenter);
            _next = MakeButton("Next observation", 0.795f, 0.84f, ">",
                () => { _source.TryCycleObservation(1); Refresh(); }, out _);
            _toggle = MakeButton("Toggle target pane", 0.85f, 0.99f, string.Empty,
                () => { _source.TrySetTargetPaneVisible(!_source.IsTargetPaneVisible); Refresh(); }, out _toggleText);

            // Reuse a scene EventSystem. The generated TechnicalBattle scene
            // has none, so create one owned by this runtime HUD if necessary.
            if (EventSystem.current == null)
            {
                var events = new GameObject("Technical battle EventSystem", typeof(EventSystem));
                events.transform.SetParent(_canvasRoot.transform, false);
                var input = events.AddComponent<InputSystemUIInputModule>();
                if (input.actionsAsset == null)
                    input.AssignDefaultActions();
            }

            _source.TrySetHudTopFraction(HeaderFraction);
            Refresh();
        }

        private static RectTransform MakeRect(string name, Transform parent,
            float left, float bottom, float right, float top)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            var rect = child.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private Text MakeText(string name, Transform parent,
            float left, float bottom, float right, float top, TextAnchor alignment)
        {
            var rect = MakeRect(name, parent, left, bottom, right, top);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = 21;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = 21;
            text.alignment = alignment;
            text.color = new Color(0.87f, 0.9f, 0.92f, 1f);
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private Button MakeButton(string name, float left, float right, string caption,
            UnityEngine.Events.UnityAction click, out Text label)
        {
            var rect = MakeRect(name, _bar, left, 0.13f, right, 0.87f);
            var image = rect.gameObject.AddComponent<Image>();
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color(0.16f, 0.21f, 0.26f, 1f);
            colors.highlightedColor = new Color(0.24f, 0.32f, 0.38f, 1f);
            colors.pressedColor = new Color(0.11f, 0.16f, 0.21f, 1f);
            colors.disabledColor = new Color(0.095f, 0.12f, 0.15f, 1f);
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(click);
            label = MakeText("Label", rect, 0.04f, 0.06f, 0.96f, 0.94f, TextAnchor.MiddleCenter);
            label.text = caption;
            return button;
        }

        private void Update() => Refresh();

        public void Refresh()
        {
            if (_source == null || _bar == null)
                return;
            if (!_source.SupportsTargetPane)
            {
                _bar.gameObject.SetActive(false);
                return;
            }
            if (!_bar.gameObject.activeSelf)
            {
                _bar.gameObject.SetActive(true);
                _source.TrySetHudTopFraction(HeaderFraction);
            }

            var observations = _source.AvailableObservations;
            var focus = _source.FocusedObservation;
            int index = -1;
            for (int i = 0; i < observations.Count && focus.HasValue; i++)
                if (TechnicalBattleCameraFrame.SameObservation(observations[i], focus.Value))
                {
                    index = i;
                    break;
                }
            bool area = focus.HasValue && focus.Value.IsArea;
            bool stale = focus.HasValue && focus.Value.Freshness == BattleContactFreshness.LastKnown;
            bool visible = _source.IsTargetPaneVisible;
            bool ready = BastionTexts.IsReady;
            string locale = ready ? BastionTexts.CurrentLanguageCode : null;
            int turn = _source.TurnNumber;

            if (_lastTurn == turn && _lastCount == observations.Count && _lastIndex == index &&
                _lastArea == area && _lastStale == stale && _lastVisible == visible && _lastLocale == locale)
                return;
            _lastTurn = turn;
            _lastCount = observations.Count;
            _lastIndex = index;
            _lastArea = area;
            _lastStale = stale;
            _lastVisible = visible;
            _lastLocale = locale;

            _turn.text = ready ? BastionTexts.Ui(UiTextKeys.TurnHeader, turn) : "Turn " + turn;
            _previous.gameObject.SetActive(visible);
            _next.gameObject.SetActive(visible);
            _observation.gameObject.SetActive(visible);
            _previous.interactable = _next.interactable = visible && observations.Count > 1 && index >= 0;
            _toggleText.text = visible
                ? Label(ready, UiTextKeys.BattleHideTargets, "Hide targets")
                : Label(ready, UiTextKeys.BattleShowTargets, "Show targets");
            if (index < 0)
                _observation.text = Label(ready, UiTextKeys.BattleNoObservations, "No observations");
            else
            {
                string kind = area ? Label(ready, UiTextKeys.BattleArea, "Search area")
                    : Label(ready, UiTextKeys.BattleContact, "Contact");
                _observation.text = kind + " " + (index + 1) + "/" + observations.Count +
                    (stale ? "\n" + Label(ready, UiTextKeys.BattleLastKnown, "Last known") : "");
            }
        }

        private static string Label(bool ready, string key, string fallback) =>
            ready ? BastionTexts.Ui(key) : fallback;

        private void OnDisable()
        {
            if (_canvasRoot != null)
                _canvasRoot.SetActive(false);
            if (_source != null && !(_source is UnityEngine.Object owner && owner == null))
                _source.TrySetHudTopFraction(0f);
        }

        private void OnEnable()
        {
            if (_canvasRoot != null)
                _canvasRoot.SetActive(true);
            if (_source != null && !(_source is UnityEngine.Object owner && owner == null))
                _source.TrySetHudTopFraction(HeaderFraction);
        }

        private void OnDestroy()
        {
            if (_canvasRoot == null)
                return;
            _canvasRoot.SetActive(false);
            if (Application.isPlaying)
                Destroy(_canvasRoot);
            else
                DestroyImmediate(_canvasRoot);
        }
    }
}
