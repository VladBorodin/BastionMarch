using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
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

    /// <summary>Own task snapshots and local display controls, not orders.</summary>
    public interface ITechnicalBattleBrigadeHudSource
    {
        OwnedBattleBastionState OwnBastion { get; }
        Guid? SelectedBrigadeId { get; }
        bool IsBrigadeRouteVisible { get; }
        bool TrySelectBrigade(Guid brigadeId);
        bool TrySetBrigadeRouteVisible(bool visible);
        bool TrySetRosterVisible(bool visible);
    }

    /// <summary>Own diagnostic display selection, never an order or enemy query.</summary>
    public interface ITechnicalBattleDiagnosticHudSource
    {
        TechnicalBattleDiagnosticMode DiagnosticMode { get; }
        bool HasDiagnosticData { get; }
        bool TrySetDiagnosticMode(TechnicalBattleDiagnosticMode mode);
    }

    /// <summary>Own installed weapon facts and selection, never an action request.</summary>
    public interface ITechnicalBattleWeaponHudSource
    {
        OwnedBattleBastionState OwnBastion { get; }
        OwnedWeaponPresentationState SelectedWeapon { get; }
        bool TrySelectWeapon(Guid moduleId, string mountKey);
        bool TrySetWeaponRosterVisible(bool visible);
    }

    /// <summary>Optional local gesture for an already bound world intention.</summary>
    public interface ITechnicalBattleAimRecall
    {
        bool CanRecallWorldAim { get; }
        bool TryRecallWorldAim();
    }

    /// <summary>Unconfirmed aim selection and local preflight; no combat execution contract.</summary>
    public interface ITechnicalBattleAimHudSource
    {
        BattleAimKind AimMode { get; }
        TechnicalBattleAimDraft AimDraft { get; }
        TechnicalBattleWeaponReadinessState WeaponReadiness { get; }
        TechnicalBattleWeaponSpatialAssessment WeaponSpatialAssessment { get; }
        bool CanAimAtPoint { get; }
        bool CanAimAtContact { get; }
        bool CanAimAtArea { get; }
        bool TrySetAimMode(BattleAimKind mode);
        void ClearAim();
    }

    /// <summary>
    /// Temporary compact UGUI toolbar for the technical battle scene.
    /// No OnGUI, true enemy object, direct order authority, or serialized scene edit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class TechnicalBattleHud : MonoBehaviour
    {
        public const float HeaderFraction = 0.085f;
        public const float RosterFraction = 0.34f;
        private const int RowsPerPage = 4;
        private static readonly TechnicalBattleDiagnosticMode[] DiagnosticModes =
        {
            TechnicalBattleDiagnosticMode.Normal,
            TechnicalBattleDiagnosticMode.ModuleCondition,
            TechnicalBattleDiagnosticMode.Power,
            TechnicalBattleDiagnosticMode.HullProtection,
            TechnicalBattleDiagnosticMode.PartitionProtection,
            TechnicalBattleDiagnosticMode.Control
        };
        private ITechnicalBattleWeaponHudSource _weapons;
        private ITechnicalBattleAimHudSource _aim;
        private Button _aimWorld, _aimContact, _aimArea, _aimRecall, _aimClear;
        private Text _aimWorldText, _aimContactText, _aimAreaText, _aimRecallText, _aimClearText;
        private TechnicalBattleAimDraft _lastAimDraft;
        private BattleAimKind? _lastAimMode;
        private bool _lastCanAimAtPoint, _lastCanAimAtContact, _lastCanAimAtArea;
        private RectTransform _weaponPanel;
        private Text _weaponToggleText, _weaponPageLabel, _weaponDetail;
        private Button _weaponPreviousPage, _weaponNextPage;
        private readonly Button[] _weaponRows = new Button[RowsPerPage];
        private readonly Text[] _weaponRowLabels = new Text[RowsPerPage];
        private readonly OwnedWeaponPresentationState[] _shownWeapons = new OwnedWeaponPresentationState[RowsPerPage];
        private bool _weaponsOpen;
        private int _weaponPage;
        private int _lastWeaponPage = -1;
        private OwnedWeaponRosterPresentationState _lastWeapons;
        private OwnedWeaponPresentationState _lastSelectedWeapon;
        private bool _lastWeaponsWide;
        private bool _lastCrewSelected;
        private string _lastWeaponLocale;
        private int _lastWeaponBindings, _lastWeaponPreferences;
        private ITechnicalBattleDiagnosticHudSource _diagnostics;
        private Text _diagnosticText;
        private Button _resetDiagnostic;
        private TechnicalBattleDiagnosticMode? _lastDiagnosticMode;
        private bool _lastHasDiagnosticData;
        private string _lastDiagnosticLocale;
        private ITechnicalBattleBrigadeHudSource _brigades;
        private RectTransform _roster;
        private Text _rosterToggleText;
        private Text _pageLabel;
        private Text _taskDetail;
        private Text _routeToggleText;
        private Button _routeToggle;
        private Button _previousPage;
        private Button _nextPage;
        private readonly Button[] _brigadeRows = new Button[RowsPerPage];
        private readonly Text[] _brigadeRowLabels = new Text[RowsPerPage];
        private readonly Guid?[] _brigadeRowIds = new Guid?[RowsPerPage];
        private bool _rosterOpen;
        private int _page;
        private OwnedBattleBastionState _lastOwnBastion;
        private Guid? _lastSelectedBrigade;
        private int _lastPage = -1;
        private bool _lastRouteVisible;
        private bool _lastRosterWide;
        private string _lastRosterLocale;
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

        public static TechnicalBattleHud Attach(Transform parent, ITechnicalBattleHudSource source,
            TechnicalBattleCommandController commands = null)
        {
            if (parent == null || source == null)
                throw new ArgumentException("HUD requires a parent and a presentation source.");
            if (commands != null && !commands.IsBoundTo(source))
                throw new ArgumentException("Command controller must belong to this view.", nameof(commands));
            if (!source.SupportsTargetPane)
                throw new InvalidOperationException("The technical HUD requires the side-view camera mode.");

            var existing = parent.GetComponent<TechnicalBattleHud>();
            if (existing != null)
            {
                if (!ReferenceEquals(existing._source, source) || !ReferenceEquals(existing._commands, commands))
                    throw new InvalidOperationException("The existing technical HUD is bound to another source.");
                return existing;
            }

            var hud = parent.gameObject.AddComponent<TechnicalBattleHud>();
            hud._commands = commands;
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

            if (source is TechnicalBattleSceneView view)
                BuildTrajectories(view);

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

            _brigades = source as ITechnicalBattleBrigadeHudSource;
            _diagnostics = source as ITechnicalBattleDiagnosticHudSource;
            _weapons = source as ITechnicalBattleWeaponHudSource;
            _aim = source as ITechnicalBattleAimHudSource;
            if (_brigades != null)
                BuildRoster();
            if (_diagnostics != null)
                BuildDiagnostics();
            if (_weapons != null)
                BuildWeapons();
            if (_commands != null)
                BuildCommands();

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

            _source.TrySetHudTopFraction(CurrentHeaderFraction);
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
            return MakeButton(name, _bar, left, 0.13f, right, 0.87f, caption, click, out label);
        }

        private Button MakeButton(string name, RectTransform parent, float left, float bottom,
            float right, float top, string caption, UnityEngine.Events.UnityAction click, out Text label)
        {
            var rect = MakeRect(name, parent, left, bottom, right, top);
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

        private void BuildRoster()
        {
            _turn.rectTransform.anchorMax = new Vector2(_weapons != null ? 0.085f :
                (_diagnostics == null ? 0.26f : 0.12f), 0.9f);
            MakeButton("Toggle brigade roster", _weapons != null ? 0.09f : (_diagnostics == null ? 0.27f : 0.13f),
                _weapons != null ? 0.185f : (_diagnostics == null ? 0.49f : 0.255f), "Brigades",
                () => SetRosterOpen(!_rosterOpen), out _rosterToggleText);
            _roster = MakeRect("Own brigade roster", _canvasRoot.transform, 0f, 0f, 0.5f, RosterFraction);
            _roster.gameObject.AddComponent<Image>().color = new Color(0.075f, 0.095f, 0.12f, 1f);
            _previousPage = MakeButton("Previous brigade page", _roster, 0.02f, 0.79f, 0.12f, 0.97f,
                "<", () => { _page--; RefreshRoster(); }, out _);
            _nextPage = MakeButton("Next brigade page", _roster, 0.25f, 0.79f, 0.35f, 0.97f,
                ">", () => { _page++; RefreshRoster(); }, out _);
            _pageLabel = MakeText("Brigade page", _roster, 0.12f, 0.79f, 0.25f, 0.97f, TextAnchor.MiddleCenter);
            _routeToggle = MakeButton("Toggle selected route", _roster, 0.53f, 0.79f, 0.98f, 0.97f,
                "Show route", () =>
                {
                    _brigades.TrySetBrigadeRouteVisible(!_brigades.IsBrigadeRouteVisible);
                    RefreshRoster();
                }, out _routeToggleText);
            for (int i = 0; i < RowsPerPage; i++)
            {
                int row = i;
                float top = 0.77f - i * 0.135f;
                _brigadeRows[i] = MakeButton("Brigade row " + (i + 1), _roster,
                    0.02f, top - 0.12f, 0.98f, top, string.Empty, () => SelectRosterRow(row),
                    out _brigadeRowLabels[i]);
                _brigadeRowLabels[i].alignment = TextAnchor.MiddleLeft;
            }
            _taskDetail = MakeText("Selected brigade task", _roster, 0.02f, 0.01f, 0.98f, 0.22f,
                TextAnchor.MiddleLeft);
            _roster.gameObject.SetActive(false);
        }

        private void BuildDiagnostics()
        {
            if (_brigades == null)
                _turn.rectTransform.anchorMax = new Vector2(0.25f, 0.9f);
            MakeButton("Cycle diagnostic mode", _weapons != null ? 0.30f : 0.26f, 0.45f, string.Empty, () =>
            {
                int index = Array.IndexOf(DiagnosticModes, _diagnostics.DiagnosticMode);
                _diagnostics.TrySetDiagnosticMode(DiagnosticModes[(index + 1) % DiagnosticModes.Length]);
                RefreshDiagnostics();
            }, out _diagnosticText);
            _resetDiagnostic = MakeButton("Reset diagnostics", 0.455f, 0.49f, "×", () =>
            {
                _diagnostics.TrySetDiagnosticMode(TechnicalBattleDiagnosticMode.Normal);
                RefreshDiagnostics();
            }, out _);
        }

        private void BuildWeapons()
        {
            if (_brigades == null)
                _turn.rectTransform.anchorMax = new Vector2(0.185f, 0.9f);
            MakeButton("Toggle weapon roster", 0.19f, _diagnostics == null ? 0.49f : 0.295f,
                "Weapons", () => SetWeaponsOpen(!_weaponsOpen), out _weaponToggleText);
            _weaponPanel = MakeRect("Own weapon roster", _canvasRoot.transform, 0f, 0f, 0.5f, RosterFraction);
            _weaponPanel.gameObject.AddComponent<Image>().color = new Color(0.075f, 0.095f, 0.12f, 1f);
            _weaponPreviousPage = MakeButton("Previous weapon page", _weaponPanel, 0.02f, 0.79f, 0.08f, 0.97f,
                "<", () => { _weaponPage--; RefreshWeapons(); }, out _);
            _weaponNextPage = MakeButton("Next weapon page", _weaponPanel, 0.17f, 0.79f, 0.23f, 0.97f,
                ">", () => { _weaponPage++; RefreshWeapons(); }, out _);
            _weaponPageLabel = MakeText("Weapon page", _weaponPanel, 0.08f, 0.79f, 0.17f, 0.97f, TextAnchor.MiddleCenter);
            if (_aim != null)
            {
                _aimWorld = MakeButton("Aim at world point", _weaponPanel, 0.24f, 0.79f, 0.35f, 0.97f,
                    "World", () => { _aim.TrySetAimMode(BattleAimKind.WorldPoint); RefreshWeapons(); RefreshCommands(); }, out _aimWorldText);
                _aimContact = MakeButton("Aim at contact point", _weaponPanel, 0.36f, 0.79f, 0.50f, 0.97f,
                    "Contact", () => { _aim.TrySetAimMode(BattleAimKind.ParticipantLocalPoint); RefreshWeapons(); RefreshCommands(); }, out _aimContactText);
                _aimArea = MakeButton("Aim at world area", _weaponPanel, 0.51f, 0.79f, 0.65f, 0.97f,
                    "Area", () => { _aim.TrySetAimMode(BattleAimKind.WorldArea); RefreshWeapons(); RefreshCommands(); }, out _aimAreaText);
                if (_aim is ITechnicalBattleAimRecall recall)
                    _aimRecall = MakeButton("Recall weapon aim", _weaponPanel, 0.66f, 0.79f, 0.85f, 0.97f,
                        "Recall aim", () => { recall.TryRecallWorldAim(); RefreshWeapons(); RefreshCommands(); }, out _aimRecallText);
                _aimClear = MakeButton("Clear aim point", _weaponPanel, 0.86f, 0.79f, 0.98f, 0.97f,
                    "Clear", () => { _aim.ClearAim(); RefreshWeapons(); RefreshCommands(); }, out _aimClearText);
            }
            for (int i = 0; i < RowsPerPage; i++)
            {
                int row = i;
                float top = 0.77f - i * 0.08f;
                _weaponRows[i] = MakeButton("Weapon row " + (i + 1), _weaponPanel,
                    0.02f, top - 0.075f, 0.98f, top, string.Empty, () =>
                    {
                        var displayed = _shownWeapons[row];
                        if (displayed != null)
                            _weapons.TrySelectWeapon(displayed.ModuleId, displayed.MountKey);
                        RefreshCommands();
                        RefreshWeapons();
                    }, out _weaponRowLabels[i]);
                _weaponRowLabels[i].alignment = TextAnchor.MiddleLeft;
            }
            _weaponDetail = MakeText("Selected weapon detail", _weaponPanel, 0.02f, 0.01f, 0.98f, 0.45f,
                TextAnchor.MiddleLeft);
            _weaponPanel.gameObject.SetActive(false);
        }

        private void SetWeaponsOpen(bool open)
        {
            if (open)
                CloseRoster();
            if (_weapons == null || !_weapons.TrySetWeaponRosterVisible(open))
                return;
            _weaponsOpen = open;
            _lastWeaponPage = -1;
            _weaponPanel.gameObject.SetActive(open);
            RefreshCommands();
            RefreshWeapons();
        }

        private void CloseWeapons()
        {
            if (!_weaponsOpen)
                return;
            if (_weapons != null && !(_weapons is UnityEngine.Object owner && owner == null))
                _weapons.TrySetWeaponRosterVisible(false);
            _weaponsOpen = false;
            _lastWeaponPage = -1;
            if (_weaponPanel != null)
                _weaponPanel.gameObject.SetActive(false);
        }

        private void RefreshWeapons()
        {
            if (_weapons == null)
                return;
            bool ready = BastionTexts.IsReady;
            string locale = ready ? BastionTexts.CurrentLanguageCode : null;
            _weaponToggleText.text = _weaponsOpen
                ? Label(ready, UiTextKeys.BattleHideWeapons, "Hide weapons")
                : Label(ready, UiTextKeys.BattleShowWeapons, "Weapons");
            if (!_weaponsOpen)
                return;

            var roster = _weapons.OwnBastion?.WeaponRoster;
            var selected = _weapons.SelectedWeapon;
            if (_lastWeapons?.BastionId != roster?.BastionId)
                _weaponPage = 0;
            int count = roster?.Weapons.Count ?? 0;
            int pages = Mathf.Max(1, (count + RowsPerPage - 1) / RowsPerPage);
            _weaponPage = Mathf.Clamp(_weaponPage, 0, pages - 1);
            bool wide = !_source.IsTargetPaneVisible;
            var draft = _aim?.AimDraft;
            var mode = _aim?.AimMode;
            bool canPoint = _aim?.CanAimAtPoint == true;
            bool canContact = _aim?.CanAimAtContact == true;
            bool canArea = _aim?.CanAimAtArea == true;
            bool crewSelected = _crewId.HasValue && ReferenceEquals(_commandWeapon, selected);
            if (ReferenceEquals(_lastWeapons, roster) && ReferenceEquals(_lastSelectedWeapon, selected) &&
                _lastCrewSelected == crewSelected &&
                _lastWeaponPage == _weaponPage && _lastWeaponsWide == wide && _lastWeaponLocale == locale &&
                _lastWeaponBindings == GameInput.Revision && _lastWeaponPreferences == GamePreferences.Revision &&
                ReferenceEquals(_lastAimDraft, draft) && _lastAimMode == mode &&
                _lastCanAimAtPoint == canPoint && _lastCanAimAtContact == canContact && _lastCanAimAtArea == canArea)
                return;
            _lastAimDraft = draft;
            _lastAimMode = mode;
            _lastCanAimAtPoint = canPoint;
            _lastCanAimAtContact = canContact;
            _lastCanAimAtArea = canArea;
            if (_aim != null)
            {
                _aimWorld.interactable = canPoint;
                _aimContact.interactable = canContact;
                _aimArea.interactable = canArea;
                if (_aimRecall != null && _aim is ITechnicalBattleAimRecall recall)
                {
                    _aimRecall.interactable = recall.CanRecallWorldAim;
                    _aimRecallText.text = Label(ready, UiTextKeys.BattleAimRecall, "Recall aim");
                }
                _aimClear.interactable = draft != null;
                _aimWorldText.text = (mode == BattleAimKind.WorldPoint ? "› " : "") +
                    Label(ready, UiTextKeys.BattleAimWorld, "World");
                _aimContactText.text = (mode == BattleAimKind.ParticipantLocalPoint ? "› " : "") +
                    Label(ready, UiTextKeys.BattleAimContact, "Contact");
                _aimAreaText.text = (mode == BattleAimKind.WorldArea ? "› " : "") +
                    Label(ready, UiTextKeys.BattleAimArea, "Area");
                _aimClearText.text = Label(ready, UiTextKeys.BattleAimClear, "Clear");
            }
            _lastWeapons = roster;
            _lastSelectedWeapon = selected;
            _lastCrewSelected = crewSelected;
            _lastWeaponPage = _weaponPage;
            _lastWeaponsWide = wide;
            _lastWeaponLocale = locale;
            _lastWeaponBindings = GameInput.Revision;
            _lastWeaponPreferences = GamePreferences.Revision;
            _weaponPanel.anchorMax = new Vector2(wide ? 1f : 0.5f, RosterFraction);
            _weaponPageLabel.text = (_weaponPage + 1) + "/" + pages;
            _weaponPreviousPage.interactable = _weaponPage > 0;
            _weaponNextPage.interactable = _weaponPage + 1 < pages;
            string Ammo(OwnedWeaponPresentationState weapon)
            {
                if (!weapon.HasMagazine)
                    return weapon.EnergyPerShot > 0
                        ? Label(ready, UiTextKeys.BattleWeaponEnergy, "Energy") + ": " + weapon.EnergyPerShot
                        : Label(ready, UiTextKeys.BattleWeaponNoResource, "Resource not configured");
                if (weapon.LoadedAmmunitionId == null)
                    return Label(ready, UiTextKeys.BattleWeaponEmptyMagazine, "No loaded ammunition");
                return weapon.LoadedAmmunitionId + "  " + weapon.RemainingRounds + "/" + weapon.CapacityRounds +
                    (weapon.HasAmmunitionForDefaultAction ? "" :
                        " | " + Label(ready, UiTextKeys.BattleWeaponAmmoUnavailable, "Ammunition unavailable"));
            }

            for (int i = 0; i < RowsPerPage; i++)
            {
                int index = _weaponPage * RowsPerPage + i;
                var weapon = index < count ? roster.Weapons[index] : null;
                _shownWeapons[i] = weapon;
                _weaponRows[i].gameObject.SetActive(weapon != null);
                if (weapon == null)
                    continue;
                string supply = weapon.HasAmmunitionForDefaultAction
                    ? weapon.RemainingRounds + "/" + weapon.CapacityRounds : Ammo(weapon);
                _weaponRowLabels[i].text = (ReferenceEquals(weapon, selected) ? "› " : "  ") +
                    weapon.WeaponTypeId + " [" + weapon.Position.X + "," + weapon.Position.Deck + "] " +
                    " | " + FormatCycle(weapon, ready) + " | " + supply;
            }
            if (selected == null)
            {
                _weaponDetail.text = count == 0 ? Label(ready, UiTextKeys.BattleNoWeapons, "No installed weapons")
                    : Label(ready, UiTextKeys.BattleSelectWeapon, "Select a weapon");
                return;
            }
            string condition = ready ? BastionTexts.EnumLabel(selected.ModuleCondition) : selected.ModuleCondition.ToString();
            string control = ready ? BastionTexts.EnumLabel(selected.ModuleControl) : selected.ModuleControl.ToString();
            _weaponDetail.text = selected.MountKey + " | " + condition + " | " + control + "\n" +
                Ammo(selected) + (selected.HasMagazine
                    ? " | " + Label(ready, UiTextKeys.BattleWeaponRoundsPerAction, "Rounds/action") + ": " +
                        selected.DefaultRoundsPerAction : "");
            if (_aim != null)
            {
                string aimText;
                if (draft != null && draft.Estimate.BattlePoint.HasValue)
                {
                    var point = draft.Estimate.BattlePoint.Value;
                    aimText = Label(ready, UiTextKeys.BattleAimDraft, "Unconfirmed point") + " [" +
                        point.X.ToString("0.#") + ", " + point.Y.ToString("0.#") + "]";
                    if (draft.Target.Kind == BattleAimKind.ParticipantLocalPoint)
                        aimText += " | " + Label(ready, UiTextKeys.BattleAimContact, "Contact");
                }
                else if (draft != null && draft.Estimate.BattleArea.HasValue)
                {
                    var bounds = draft.Estimate.BattleArea.Value;
                    aimText = Label(ready, UiTextKeys.BattleAimAreaDraft, "Unconfirmed area") + " [" +
                        bounds.Min.X.ToString("0.#") + ", " + bounds.Min.Y.ToString("0.#") + "] – [" +
                        bounds.Max.X.ToString("0.#") + ", " + bounds.Max.Y.ToString("0.#") + "]";
                }
                else if (wide)
                    aimText = Label(ready, UiTextKeys.BattleAimShowTarget, "Show targets to aim");
                else if (!GamePreferences.Hints && canPoint)
                    aimText = string.Empty;
                else if (mode == BattleAimKind.WorldArea && canArea)
                    aimText = Label(ready, UiTextKeys.BattleAimDragArea, "Drag in the right pane");
                else if (!canPoint)
                    aimText = Label(ready, UiTextKeys.BattleAimPointUnavailable, "Point aim unavailable");
                else if (mode == BattleAimKind.ParticipantLocalPoint)
                    aimText = Label(ready, UiTextKeys.BattleAimClickContact, "Click inside current contact");
                else
                    aimText = Label(ready, UiTextKeys.BattleAimClickWorld, "Click a point in the right pane");
                if (aimText.Length > 0) _weaponDetail.text += "\n" + aimText;
                var readiness = _aim.WeaponReadiness;
                if (readiness != null)
                    _weaponDetail.text += "\n" + FormatReadiness(readiness, ready, crewSelected);
                var spatial = _aim.WeaponSpatialAssessment;
                if (spatial != null && draft != null)
                    _weaponDetail.text += "\n" + FormatSpatial(spatial, ready);
            }
        }

        private static string FormatSpatial(TechnicalBattleWeaponSpatialAssessment spatial, bool localized)
        {
            string T(string key, string fallback) => Label(localized, key, fallback);
            if (spatial.Status != TechnicalBattleSpatialStatus.Estimated)
                return spatial.Status == TechnicalBattleSpatialStatus.AimUnavailable
                    ? T(UiTextKeys.BattleSpatialAimUnavailable, "Nominal aim unavailable")
                    : T(UiTextKeys.BattleSpatialLaunchUnavailable, "Nominal launch unavailable");

            var nominal = spatial.Nominal;
            string Result(bool? value) => value.HasValue
                ? (value.Value ? T(UiTextKeys.BattleSpatialWithin, "within") : T(UiTextKeys.BattleSpatialOutside, "outside"))
                : T(UiTextKeys.BattleSpatialUnknown, "unknown");
            string range = T(UiTextKeys.BattleSpatialRange, "Nominal range") + ": " +
                nominal.Distance.ToString("0.#") +
                (nominal.MaximumRange.HasValue ? "/" + nominal.MaximumRange.Value.ToString("0.#") : "") +
                " (" + Result(nominal.IsWithinRange) + ")";
            string sector = T(UiTextKeys.BattleSpatialSector, "Sector") + ": " + Result(nominal.IsWithinSector);
            return range + " · " + sector + (spatial.LegacyLocalLaunchPoint.HasValue
                ? " · " + T(UiTextKeys.BattleSpatialModuleCenter, "module center") : "");
        }

        private static string FormatCycle(OwnedWeaponPresentationState weapon, bool localized)
        {
            string T(string key, string fallback) => Label(localized, key, fallback);
            // Never round partial work up to completion, or a remaining amount down to zero.
            string Progress(decimal work, int total) =>
                (decimal.Floor(work * 100m) / 100m).ToString("0.##") + "/" + total;

            switch (weapon.Stage)
            {
                case WeaponMountStage.Preparing:
                    return T(UiTextKeys.BattleReadinessPreparing, "Preparation") + " " +
                        Progress(weapon.PreparationWork, weapon.PreparationPhases);
                case WeaponMountStage.Aiming:
                    return T(UiTextKeys.BattleReadinessAiming, "Aiming") + " " +
                        Progress(weapon.AimingWork, weapon.AimingPhases);
                case WeaponMountStage.ReadyToFire:
                    return T(UiTextKeys.BattleReadinessCycleComplete, "Cycle complete");
                case WeaponMountStage.Recovering:
                    string reload = weapon.RemainingReloadPhases > 0
                        ? T(UiTextKeys.BattleReadinessReload, "Reload") + ": " +
                            (decimal.Ceiling(weapon.RemainingReloadWork * 100m) / 100m).ToString("0.##") : "";
                    if (weapon.RemainingCooldownPhases > 0)
                        return (reload.Length == 0 ? "" : reload + " · ") +
                            T(UiTextKeys.BattleReadinessCooldown, "Cooldown") + ": " + weapon.RemainingCooldownPhases;
                    return reload.Length == 0 ? T(UiTextKeys.BattleReadinessRecovering, "Recovering") : reload;
                default:
                    return T(UiTextKeys.BattleReadinessIdle, "Preparation required");
            }
        }

        private static string FormatReadiness(TechnicalBattleWeaponReadinessState readiness, bool localized, bool crewSelected)
        {
            string T(string key, string fallback) => Label(localized, key, fallback);

            var weapon = readiness.Weapon;
            var blockers = new List<string>();
            var pending = new List<string>();
            if (weapon.ModuleFailure != WeaponResourceReadinessFailureReason.None)
                blockers.Add(weapon.ModuleFailure == WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage
                    ? T(UiTextKeys.BattleReadinessCritical, "Critical damage")
                    : T(UiTextKeys.BattleReadinessModule, "Module unavailable"));

            if (weapon.Stage != WeaponMountStage.ReadyToFire)
                blockers.Add(FormatCycle(weapon, localized));
            if (weapon.RecordedShotCount == int.MaxValue)
                blockers.Add(T(UiTextKeys.BattleReadinessShotLimit, "Shot count limit"));

            switch (weapon.AmmunitionFailure)
            {
                case WeaponResourceReadinessFailureReason.None:
                    break;
                case WeaponResourceReadinessFailureReason.MagazineNotLoaded:
                    blockers.Add(T(UiTextKeys.BattleWeaponEmptyMagazine, "No loaded ammunition"));
                    break;
                case WeaponResourceReadinessFailureReason.InsufficientRounds:
                    blockers.Add(T(UiTextKeys.BattleReadinessRounds, "Insufficient rounds"));
                    break;
                case WeaponResourceReadinessFailureReason.AmmunitionDeliveryModeMismatch:
                    blockers.Add(T(UiTextKeys.BattleReadinessAmmoMismatch, "Incompatible ammunition"));
                    break;
                default:
                    blockers.Add(T(UiTextKeys.BattleWeaponNoResource, "Resource not configured"));
                    break;
            }

            switch (weapon.LocalEnergyFailure)
            {
                case WeaponEnergyReadinessFailureReason.None:
                    break;
                case WeaponEnergyReadinessFailureReason.InsufficientGridPulseGrant:
                    pending.Add(T(UiTextKeys.BattleReadinessGridBudget, "Grid budget pending"));
                    break;
                case WeaponEnergyReadinessFailureReason.SharedAccumulatorConnectionRequired:
                    pending.Add(T(UiTextKeys.BattleReadinessCapacitorLink, "Capacitor link pending"));
                    break;
                case WeaponEnergyReadinessFailureReason.GridNotActive:
                    blockers.Add(T(UiTextKeys.BattleReadinessGridInactive, "Grid inactive now"));
                    break;
                case WeaponEnergyReadinessFailureReason.InsufficientAccumulatorCharge:
                    blockers.Add(T(UiTextKeys.BattleReadinessCharge, "Insufficient charge"));
                    break;
                case WeaponEnergyReadinessFailureReason.AccumulatorDischargeLimitExceeded:
                    blockers.Add(T(UiTextKeys.BattleReadinessDischarge, "Discharge limit"));
                    break;
                default:
                    blockers.Add(T(UiTextKeys.BattleReadinessEnergySource, "Energy source missing"));
                    break;
            }
            switch (readiness.Aim)
            {
                case TechnicalBattleAimCheck.Compatible:
                    break;
                case TechnicalBattleAimCheck.Missing:
                    blockers.Add(T(UiTextKeys.BattleReadinessNoAim, "No aim selected"));
                    break;
                case TechnicalBattleAimCheck.UnavailableIntel:
                    blockers.Add(T(UiTextKeys.BattleReadinessIntel, "Current contact unavailable"));
                    break;
                case TechnicalBattleAimCheck.NeedsPreparation:
                    blockers.Add(T(UiTextKeys.BattleReadinessReaim, "Aim work required for target"));
                    break;
                default:
                    blockers.Add(T(UiTextKeys.BattleReadinessInvalidAim, "Invalid aim intention"));
                    break;
            }
            if (readiness.Crew == TechnicalBattleCrewCheck.NoCapableBrigadeInModule)
                blockers.Add(T(UiTextKeys.BattleReadinessNoCrew, "No capable crew in module"));
            else if (readiness.Crew == TechnicalBattleCrewCheck.AssignmentRequired && !crewSelected)
                pending.Add(T(UiTextKeys.BattleReadinessAssignCrew, "Crew assignment pending"));
            if (!readiness.IsActionPhase)
                pending.Add(T(UiTextKeys.BattleReadinessPhase, "Outside action phase"));

            // Do not display "ready to fire", even if every local check passes.
            pending.Add(T(UiTextKeys.BattleReadinessPending, "Execution preflight pending"));
            string summary = readiness.HasKnownBlockers
                ? T(UiTextKeys.BattleReadinessBlocked, "Snapshot blockers") + ": " + string.Join(" · ", blockers)
                : T(UiTextKeys.BattleReadinessClear, "No local blockers");
            return summary + "\n" + string.Join(" · ", pending);
        }

        private void RefreshDiagnostics()
        {
            if (_diagnostics == null)
                return;
            var mode = _diagnostics.DiagnosticMode;
            bool available = _diagnostics.HasDiagnosticData;
            bool ready = BastionTexts.IsReady;
            string locale = ready ? BastionTexts.CurrentLanguageCode : null;
            if (_lastDiagnosticMode == mode && _lastHasDiagnosticData == available && _lastDiagnosticLocale == locale)
                return;
            _lastDiagnosticMode = mode;
            _lastHasDiagnosticData = available;
            _lastDiagnosticLocale = locale;
            _resetDiagnostic.interactable = mode != TechnicalBattleDiagnosticMode.Normal;

            string key;
            string fallback;
            switch (mode)
            {
                case TechnicalBattleDiagnosticMode.ModuleCondition:
                    key = UiTextKeys.BattleDiagnosticModules;
                    fallback = "Modules ›\nGreen OK · amber damaged · orange critical · red destroyed";
                    break;
                case TechnicalBattleDiagnosticMode.Power:
                    key = UiTextKeys.BattleDiagnosticPower;
                    fallback = "Power ›\nGreen active · amber standby · gray offline";
                    break;
                case TechnicalBattleDiagnosticMode.HullProtection:
                    key = UiTextKeys.BattleDiagnosticHull;
                    fallback = "Armor ›\nAmber damaged · red breach · green seal";
                    break;
                case TechnicalBattleDiagnosticMode.PartitionProtection:
                    key = UiTextKeys.BattleDiagnosticPartitions;
                    fallback = "Partitions ›\nAmber damaged · red breach · green isolated";
                    break;
                case TechnicalBattleDiagnosticMode.Control:
                    key = UiTextKeys.BattleDiagnosticControl;
                    fallback = "Control ›\nGreen friendly · amber contested · red occupied";
                    break;
                default:
                    key = UiTextKeys.BattleDiagnosticNormal;
                    fallback = "Normal view ›";
                    break;
            }
            string description = Label(ready, key, fallback);
            if (!available && mode != TechnicalBattleDiagnosticMode.Normal)
            {
                int lineBreak = description.IndexOf('\n');
                if (lineBreak >= 0)
                    description = description.Substring(0, lineBreak);
                description += "\n" + Label(ready, UiTextKeys.BattleDiagnosticNoData, "No data");
            }
            _diagnosticText.text = description;
        }

        private void ResetDiagnostics()
        {
            if (_diagnostics != null && !(_diagnostics is UnityEngine.Object owner && owner == null))
                _diagnostics.TrySetDiagnosticMode(TechnicalBattleDiagnosticMode.Normal);
        }

        private void SetRosterOpen(bool open)
        {
            if (open)
                CloseWeapons();
            if (_brigades == null || !_brigades.TrySetRosterVisible(open))
                return;
            _rosterOpen = open;
            _lastPage = -1;
            _roster.gameObject.SetActive(open);
            RefreshRoster();
            RefreshCommands();
        }

        private void SelectRosterRow(int row)
        {
            // Select the identity that was actually displayed, not the
            // latest occupant of a row after a new boundary snapshot.
            if (_brigadeRowIds[row].HasValue)
                _brigades.TrySelectBrigade(_brigadeRowIds[row].Value);
            RefreshRoster();
        }

        private void RefreshRoster()
        {
            if (_brigades == null)
                return;
            bool ready = BastionTexts.IsReady;
            string locale = ready ? BastionTexts.CurrentLanguageCode : null;
            _rosterToggleText.text = _rosterOpen
                ? Label(ready, UiTextKeys.BattleHideBrigades, "Hide brigades")
                : Label(ready, UiTextKeys.BattleShowBrigades, "Brigades");
            if (!_rosterOpen)
                return;

            var own = _brigades.OwnBastion;
            var tasks = own?.BrigadeTasks.Tasks;
            int count = tasks?.Count ?? 0;
            int pages = Mathf.Max(1, (count + RowsPerPage - 1) / RowsPerPage);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            Guid? selectedId = _brigades.SelectedBrigadeId;
            bool routeVisible = _brigades.IsBrigadeRouteVisible;
            bool wide = !_source.IsTargetPaneVisible;
            if (ReferenceEquals(_lastOwnBastion, own) && _lastSelectedBrigade == selectedId &&
                _lastPage == _page && _lastRouteVisible == routeVisible && _lastRosterWide == wide &&
                _lastRosterLocale == locale)
                return;
            _lastOwnBastion = own;
            _lastSelectedBrigade = selectedId;
            _lastPage = _page;
            _lastRouteVisible = routeVisible;
            _lastRosterWide = wide;
            _lastRosterLocale = locale;
            _roster.anchorMax = new Vector2(wide ? 1f : 0.5f, RosterFraction);
            _pageLabel.text = (_page + 1) + "/" + pages;
            _previousPage.interactable = _page > 0;
            _nextPage.interactable = _page + 1 < pages;
            for (int i = 0; i < RowsPerPage; i++)
            {
                int index = _page * RowsPerPage + i;
                _brigadeRowIds[i] = index < count ? tasks[index].BrigadeId : (Guid?)null;
                _brigadeRows[i].gameObject.SetActive(index < count);
                if (index >= count)
                    continue;
                var task = tasks[index];
                var brigade = task.Brigade;
                string name = string.IsNullOrWhiteSpace(brigade.Nickname)
                    ? (ready ? BastionTexts.EnumLabel(brigade.Type) : brigade.Type.ToString()) : brigade.Nickname;
                string title = ready ? BastionTexts.Ui(UiTextKeys.BrigadeButton, brigade.Number, name)
                    : "#" + brigade.Number + " " + name;
                string activity = ready ? BastionTexts.EnumLabel(brigade.GetVisualActivity())
                    : brigade.GetVisualActivity().ToString();
                _brigadeRowLabels[i].text = (selectedId == task.BrigadeId ? "› " : "  ") +
                    title + "  |  " + brigade.CurrentPersonnel + "/" + brigade.MaximumUsefulPersonnel +
                    "  |  " + activity;
            }
            BrigadeTaskPresentationState selected = null;
            if (selectedId.HasValue && own != null)
                own.BrigadeTasks.TryGetTask(selectedId.Value, out selected);
            _routeToggle.interactable = selected?.RouteForDisplay != null;
            _routeToggleText.text = routeVisible
                ? Label(ready, UiTextKeys.BattleHideRoute, "Hide route")
                : Label(ready, UiTextKeys.BattleShowRoute, "Show route");
            if (selected == null)
            {
                _taskDetail.text = count == 0 ? Label(ready, UiTextKeys.BattleNoBrigades, "No brigades")
                    : Label(ready, UiTextKeys.SelectBrigade, "Select a brigade");
                return;
            }
            string route = selected.RouteForDisplay != null
                ? Label(ready, UiTextKeys.BattleRemainingSteps, "Remaining steps") + ": " +
                    selected.RouteForDisplay.UnexecutedStepCount
                : Label(ready, UiTextKeys.BattleNoRoute, "No registered route");
            string work = string.Empty;
            if (selected.AssignedWorkModuleId.HasValue &&
                own.Bastion.TryGetModule(selected.AssignedWorkModuleId.Value, out var module))
                work = " | " + (ready ? BastionTexts.ModuleName(module.NameLocalizationKey) : module.NameLocalizationKey);
            string targetLabel = string.Empty;
            if (selected.RouteForDisplay != null)
            {
                var target = selected.RouteForDisplay.Target;
                if (target.ModuleId.HasValue && own.Bastion.TryGetModule(target.ModuleId.Value, out var destination))
                    targetLabel = ready ? BastionTexts.Ui(UiTextKeys.TargetModule,
                        BastionTexts.ModuleName(destination.NameLocalizationKey),
                        destination.Position.X, destination.Position.Deck) : destination.NameLocalizationKey;
                else if (target.EmptyCompartment.HasValue)
                {
                    var cell = target.EmptyCompartment.Value;
                    targetLabel = ready ? BastionTexts.Ui(UiTextKeys.TargetModule,
                        BastionTexts.Ui(UiTextKeys.EmptyCompartment), cell.X, cell.Deck) : cell.ToString();
                }
                else if (target.LadderLanding.HasValue &&
                    own.Bastion.TryGetModule(target.LadderLanding.Value.ShaftModuleId, out var shaft))
                    targetLabel = ready ? BastionTexts.Ui(UiTextKeys.TargetModule,
                        BastionTexts.ModuleName(shaft.NameLocalizationKey), shaft.Position.X,
                        target.LadderLanding.Value.Deck) : shaft.NameLocalizationKey;
            }
            _taskDetail.text = "#" + selected.Brigade.Number + "  " + route + "  |  " +
                Label(ready, UiTextKeys.BattleScheduledActions, "Scheduled actions") + ": " +
                selected.ScheduledActions.Count + work +
                (string.IsNullOrEmpty(targetLabel) ? string.Empty : "\n" + targetLabel);
        }

        private void CloseRoster()
        {
            if (_rosterOpen)
            {
                if (_brigades != null && !(_brigades is UnityEngine.Object owner && owner == null))
                    _brigades.TrySetRosterVisible(false);
                _rosterOpen = false;
                _lastPage = -1;
                if (_roster != null)
                    _roster.gameObject.SetActive(false);
            }
        }

        private void Update() => Refresh();

        public void Refresh()
        {
            if (_source == null || _bar == null)
                return;
            RefreshTrajectories();
            if (!_source.SupportsTargetPane)
            {
                CloseRoster();
                CloseWeapons();
                ResetDiagnostics();
                _bar.gameObject.SetActive(false);
                if (_commandStrip != null) _commandStrip.gameObject.SetActive(false);
                return;
            }
            if (!_bar.gameObject.activeSelf)
            {
                _bar.gameObject.SetActive(true);
                _source.TrySetHudTopFraction(CurrentHeaderFraction);
            }

            RefreshRoster();
            // Reconcile the selected crew against the new snapshot before formatting readiness.
            RefreshCommands();
            RefreshWeapons();
            RefreshDiagnostics();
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
            Canvas.preWillRenderCanvases -= RefreshTrajectories;
            ClearContactEffects();
            CloseRoster();
            CloseWeapons();
            ResetDiagnostics();
            if (_canvasRoot != null)
                _canvasRoot.SetActive(false);
            if (_source != null && !(_source is UnityEngine.Object owner && owner == null))
                _source.TrySetHudTopFraction(0f);
        }

        private void OnEnable()
        {
            // Pan, drag and zoom can change in SceneView.LateUpdate after HUD.Update.
            Canvas.preWillRenderCanvases += RefreshTrajectories;
            if (_canvasRoot != null)
                _canvasRoot.SetActive(true);
            if (_source != null && !(_source is UnityEngine.Object owner && owner == null))
                _source.TrySetHudTopFraction(CurrentHeaderFraction);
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
