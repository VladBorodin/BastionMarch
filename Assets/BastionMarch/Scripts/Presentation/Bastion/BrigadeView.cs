using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>Visual state only, not a phase order or combat result.</summary>
    public enum BrigadeVisualActivity
    {
        Waiting,
        Moving,
        Working,
        WorkSuspended,
        Unavailable
    }

    /// <summary>
    /// Техническое визуальное представление бригады.
    ///
    /// Не хранит Brigade и не выполняет
    /// игровые расчёты персонала или работы.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class BrigadeView : MonoBehaviour
    {
        [Header("References")]

        [SerializeField]
        private SpriteRenderer _bodyRenderer;

        [Tooltip("Optional centered representative sprite. A shared technical silhouette is used when unset.")]
        [SerializeField]
        private Sprite _representativeSprite;

        [Header("Layout")]

        [Tooltip("Representative height as a fraction of one deck, independent of module or slot size.")]
        [UnityEngine.Serialization.FormerlySerializedAs("_markerScaleFraction")]
        [SerializeField]
        [Range(0.1f, 1f)]
        private float _heightFractionOfDeck = 0.385f;

        [SerializeField]
        private int _sortingOrder = 30;

        [Header("Resolved movement")]

        [SerializeField]
        [Min(0.01f)]
        private float _movementAnimationDuration = 1.5f;

        [Header("Prototype colors")]

        [SerializeField]
        private Color _idleColor =
            new Color(
                0.72f,
                0.75f,
                0.80f,
                1f);

        [SerializeField]
        private Color _workingColor =
            new Color(
                0.25f,
                0.85f,
                0.35f,
                1f);

        [SerializeField]
        private Color _movingColor = new Color(0.35f, 0.75f, 1f, 1f);

        [SerializeField]
        private Color _workSuspendedColor = new Color(1f, 0.65f, 0.22f, 1f);

        [SerializeField]
        private Color _noPersonnelColor =
            new Color(
                0.85f,
                0.22f,
                0.18f,
                1f);

        [SerializeField]
        private Color _disbandedColor =
            new Color(
                0.18f,
                0.18f,
                0.20f,
                0.65f);

        private BrigadePresentationState _state;

        private ModulePresentationState
            _moduleState;

        private BastionGridLayout _layout;
        private Sprite _runtimeRepresentative;

        private Vector3[] _movementFeet = Array.Empty<Vector3>();
        private float _movementLength;
        private float _movementElapsed;
        private float _footToPivot;
        private PassageView _elevatorPlayback;
        private bool _showCargoShaftCutaway = true;
        private bool _crossingCargoCorridor;
        private float _corridorMinX;
        private float _corridorMaxX;

        internal void SetCargoShaftCutaway(bool showCutaway)
        {
            _showCargoShaftCutaway = showCutaway;
            if (IsBound)
                ApplyMovementColor();
        }

        // Presentation chooses a deck only from the footprint / last proven
        // access cell. This is not a new domain-level brigade coordinate.
        public int VisualDeck { get; private set; }
        public Vector3 FloorSlotLocal { get; private set; }
        public Vector3 CurrentFeetLocal => transform.localPosition - Vector3.up * _footToPivot;
        public IReadOnlyList<Vector3> MovementFootPath => Array.AsReadOnly(_movementFeet);

        // Simulation's committed destination, not the interpolated visual.
        public Vector3 SlotCenterLocal { get; private set; }
        public bool IsAnimatingMovement { get; private set; }
        public float MovementAnimationDuration =>
            Mathf.Max(0.01f, _movementAnimationDuration);

        public Guid BrigadeId =>
            _state != null
                ? _state.BrigadeId
                : Guid.Empty;

        public BrigadePresentationState State =>
            _state;

        public BrigadeVisualActivity VisualActivity
        {
            get
            {
                if (_state == null || _state.IsDisbanded || _state.CurrentPersonnel <= 0)
                    return BrigadeVisualActivity.Unavailable;
                if (IsAnimatingMovement)
                    return BrigadeVisualActivity.Moving;
                if (!_state.IsWorking)
                    return BrigadeVisualActivity.Waiting;
                return _state.CanPerformAssignedWork
                    ? BrigadeVisualActivity.Working : BrigadeVisualActivity.WorkSuspended;
            }
        }

        public ModulePresentationState ModuleState =>
            _moduleState;

        public int SlotIndex
        {
            get;
            private set;
        }

        public int SlotCount
        {
            get;
            private set;
        }

        public bool IsBound =>
            _state != null &&
            (_moduleState != null || _state.EmptyCompartment.HasValue) &&
            _layout != null;

        /// <summary>
        /// Временное разработческое описание.
        /// Позднее его будет отображать TMP-компонент.
        /// </summary>
        public string TechnicalLabel
        {
            get;
            private set;
        }

        private void Reset()
        {
            ResolveReferences();

            _heightFractionOfDeck = 0.385f;
            _sortingOrder = 30;
            _movementAnimationDuration = 1.5f;
        }

        private void Awake()
        {
            ResolveReferences();
        }

        public void Bind(
            BrigadePresentationState state,
            ModulePresentationState moduleState,
            BastionGridLayout layout,
            int slotIndex,
            int slotCount)
        {
            _layout = layout ??
                throw new ArgumentNullException(
                    nameof(layout));

            FinishVisualMovement();
            VisualDeck = moduleState != null ? moduleState.Position.Deck : 0;
            ApplyState(
                state,
                moduleState,
                slotIndex,
                slotCount);
        }

        /// <summary>
        /// Обновляет снимок, модуль и слот бригады.
        ///
        /// Одна BrigadeView может перемещаться
        /// между модулями, но не может представлять
        /// другую бригаду.
        /// </summary>
        public void ApplyState(BrigadePresentationState state, ModulePresentationState moduleState,
            int slotIndex, int slotCount) =>
            ApplyState(state, moduleState, slotIndex, slotCount, null);

        internal void ApplyState(BrigadePresentationState state, ModulePresentationState moduleState,
            int slotIndex, int slotCount, PassagePresentationState arrival)
        {
            if (state == null)
            {
                throw new ArgumentNullException(
                    nameof(state));
            }

            bool emptyMatches = state.EmptyCompartment.HasValue && moduleState == null;
            if (moduleState == null && !emptyMatches)
            {
                throw new ArgumentNullException(
                    nameof(moduleState));
            }

            bool landingMatches = moduleState != null && state.LadderLanding.HasValue &&
                state.LadderLanding.Value.ShaftModuleId == moduleState.ModuleId &&
                moduleState.Type == ModuleType.CargoShaft &&
                state.LadderLanding.Value.Deck >= moduleState.Position.Deck &&
                state.LadderLanding.Value.Deck < moduleState.Position.Deck + moduleState.Size.Height;
            if (!emptyMatches && state.CurrentModuleId != moduleState.ModuleId && !landingMatches)
            {
                throw new ArgumentException(
                    "Brigade snapshot does not belong " +
                    "to the supplied module.",
                    nameof(moduleState));
            }

            if (slotCount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(slotCount));
            }

            if (slotIndex < 0 ||
                slotIndex >= slotCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(slotIndex));
            }

            if (_state != null &&
                _state.BrigadeId != state.BrigadeId)
            {
                throw new InvalidOperationException(
                    "BrigadeView cannot be rebound " +
                    "to another brigade.");
            }

            // The final committed state can invalidate an in-flight visual even
            // when the brigade's module and floor slot have not changed.
            if (state.IsDisbanded || state.CurrentPersonnel <= 0)
                FinishVisualMovement();

            if (emptyMatches)
            {
                if (_state == null || !Nullable.Equals(_state.EmptyCompartment, state.EmptyCompartment) ||
                    state.IsDisbanded || state.CurrentPersonnel <= 0)
                    FinishVisualMovement();
                VisualDeck = state.EmptyCompartment.Value.Deck;
            }
            else if (landingMatches)
            {
                // A new address (including a different deck of the same
                // shaft) invalidates playback; an identical snapshot does not.
                if (_state == null || !Nullable.Equals(_state.LadderLanding, state.LadderLanding) ||
                    _moduleState == null || _moduleState.ModuleId != moduleState.ModuleId ||
                    VisualDeck != state.LadderLanding.Value.Deck ||
                    state.IsDisbanded || state.CurrentPersonnel <= 0)
                    FinishVisualMovement();
                VisualDeck = state.LadderLanding.Value.Deck;
            }
            else if (_moduleState == null || _moduleState.ModuleId != moduleState.ModuleId)
            {
                FinishVisualMovement();
                VisualDeck = BrigadeFloorPath.TryGetPassageCell(moduleState, arrival, out var accessCell)
                    ? accessCell.Deck
                    : moduleState.Position.Deck;
            }
            else if (VisualDeck < moduleState.Position.Deck ||
                VisualDeck >= moduleState.Position.Deck + moduleState.Size.Height)
            {
                FinishVisualMovement();
                VisualDeck = moduleState.Position.Deck;
            }

            _state = state;
            _moduleState = moduleState;
            SlotIndex = slotIndex;
            SlotCount = slotCount;

            TechnicalLabel =
                $"#{state.Number} " +
                $"{state.Type} " +
                $"{state.CurrentPersonnel}/" +
                $"{state.MaximumUsefulPersonnel}";

            gameObject.name =
                $"BrigadeView_{state.Number}_" +
                $"{state.Type}_" +
                $"{state.BrigadeId:N}";

            Refresh();
        }

        public void Refresh()
        {
            if (!IsBound)
            {
                throw new InvalidOperationException(
                    "BrigadeView must be bound " +
                    "before refresh.");
            }

            ResolveReferences();

            transform.localRotation = Quaternion.identity;

            // Normalize to a single deck; sprite pivot is offset from the floor
            // by the sprite's real lower bound, even for an imported pivot.
            ApplyRepresentative();
            Bounds bounds = _bodyRenderer.sprite.bounds;
            if (bounds.size.y <= 0f)
                throw new InvalidOperationException("Brigade representative requires nonempty sprite bounds.");

            float height = _layout.DeckHeight * Mathf.Clamp(_heightFractionOfDeck, 0.1f, 1f);
            float scale = height / bounds.size.y;
            transform.localScale = new Vector3(scale, scale, 1f);
            _footToPivot = -bounds.min.y * scale;
            if (_state.EmptyCompartment.HasValue)
            {
                var cell = _state.EmptyCompartment.Value;
                FloorSlotLocal = _layout.GetBrigadeFloorSlotLocal(cell, new GridSize(1, 1),
                    cell.Deck, SlotIndex, SlotCount);
            }
            else if (_state.LadderLanding.HasValue)
            {
                var landing = _state.LadderLanding.Value;
                var cell = new GridPosition(_moduleState.Position.X, landing.Deck);
                float offset = ((SlotIndex + 0.5f) / SlotCount - 0.5f) * 0.12f;
                var floor = _layout.GetCellBottomLeftLocal(cell);
                floor.x = BrigadeFloorPath.GetCargoLadderX(_layout, cell, landing.Side) + _layout.CellWidth * offset;
                FloorSlotLocal = floor;
            }
            else
            {
                // Both active and suspended assignments keep their station.
                // Neither a pending order nor an empty cell/ladder invents a job.
                bool assigned = _state.IsWorking && !_state.IsDisbanded && _state.CurrentPersonnel > 0;
                FloorSlotLocal = assigned
                    ? _layout.GetBrigadeWorkFloorSlotLocal(_moduleState.Position,
                        _moduleState.Size, VisualDeck, SlotIndex, SlotCount)
                    : _layout.GetBrigadeFloorSlotLocal(_moduleState.Position,
                        _moduleState.Size, VisualDeck, SlotIndex, SlotCount);
            }
            Vector3 destination = FloorSlotLocal + Vector3.up * _footToPivot;

            // A repeated snapshot keeps the current animation. A changed
            // floor slot or footprint cancels it rather than retargeting it.
            if (!IsAnimatingMovement || destination != SlotCenterLocal)
            {
                FinishVisualMovement();
                transform.localPosition = destination;
            }
            SlotCenterLocal = destination;

            ApplyMovementColor();

            _bodyRenderer.sortingOrder =
                _sortingOrder;
        }

        internal void PlayResolvedMovement(Vector3 fromFeet, ModulePresentationState sourceModule,
            PassagePresentationState passage, PassageView passageView)
        {
            if (!isActiveAndEnabled ||
                !BrigadeFloorPath.TryBuild(_layout, sourceModule, _moduleState, passage,
                    fromFeet, FloorSlotLocal, out var path))
                return;

            if (passage.Type == BastionMarch.Simulation.Bastions.ModulePassageType.Elevator)
            {
                // Legacy one-boundary lift: one visual car per passage. A
                // simultaneous or conflicting playback cannot invent another car.
                if (passageView == null || !passageView.TryBeginElevatorPlayback(BrigadeId))
                    return;
                _elevatorPlayback = passageView;
            }

            _crossingCargoCorridor = passage.CorridorSection != null || passage.LadderSection != null;
            if (passage.LadderSection != null)
            {
                _corridorMinX = _layout.GetCellBottomLeftLocal(passage.LadderSection.Lower.ShaftCell).x;
                _corridorMaxX = _corridorMinX + _layout.CellWidth;
            }
            else if (passage.CorridorSection != null)
            {
                _corridorMinX = _layout.GetBoundaryCenterLocal(passage.CorridorSection.LeftBoundary.Value).x;
                _corridorMaxX = _layout.GetBoundaryCenterLocal(passage.CorridorSection.RightBoundary.Value).x;
            }

            BeginVisualMovement(path);
        }

        internal void PlayResolvedLadderMovement(Vector3 fromFeet, CargoShaftLadderPhaseStep step)
        {
            if (!isActiveAndEnabled ||
                !BrigadeFloorPath.TryBuildAddressedLadder(_layout, step, fromFeet, FloorSlotLocal, out var path))
                return;

            // The cabin is independent of the ladders. Only the crew sprite
            // traverses the background shaft, never an elevator platform.
            _crossingCargoCorridor = true;
            _corridorMinX = _layout.GetCellBottomLeftLocal(step.Entry.ShaftCell).x;
            _corridorMaxX = _corridorMinX + _layout.CellWidth;
            BeginVisualMovement(path);
        }

        internal void PlayResolvedCompartmentMovement(Vector3 fromFeet, CompartmentPhaseStep step)
        {
            if (!isActiveAndEnabled ||
                !BrigadeFloorPath.TryBuildCompartment(_layout, step, fromFeet, FloorSlotLocal, out var path))
                return;

            _crossingCargoCorridor = step.ShaftModuleId.HasValue;
            if (_crossingCargoCorridor)
            {
                _corridorMinX = _layout.GetCellBottomLeftLocal(step.PathCells[1]).x;
                _corridorMaxX = _corridorMinX + _layout.CellWidth;
            }
            BeginVisualMovement(path);
        }

        private void BeginVisualMovement(Vector3[] path)
        {
            _movementFeet = path;
            _movementLength = 0f;
            for (int i = 1; i < path.Length; i++)
                _movementLength += Vector3.Distance(path[i - 1], path[i]);
            _movementElapsed = 0f;
            IsAnimatingMovement = true;
            SetVisualFeet(path[0]);
        }

        private void Update() => AdvanceVisualMovement(Time.unscaledDeltaTime);

        // Independent of the simulation phase clock; also supports deterministic playback tests.
        public void AdvanceVisualMovement(float deltaSeconds)
        {
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));

            if (!IsAnimatingMovement)
                return;

            _movementElapsed += deltaSeconds;
            if (_movementElapsed >= MovementAnimationDuration)
            {
                FinishVisualMovement();
                return;
            }

            float distance = _movementLength * (_movementElapsed / MovementAnimationDuration);
            for (int i = 1; i < _movementFeet.Length; i++)
            {
                float length = Vector3.Distance(_movementFeet[i - 1], _movementFeet[i]);
                if (distance <= length || i == _movementFeet.Length - 1)
                {
                    SetVisualFeet(Vector3.Lerp(_movementFeet[i - 1], _movementFeet[i], distance / length));
                    return;
                }
                distance -= length;
            }
        }

        private void SetVisualFeet(Vector3 feet)
        {
            transform.localPosition = feet + Vector3.up * _footToPivot;
            ApplyMovementColor();
            if (_elevatorPlayback != null)
                _elevatorPlayback.UpdateElevatorPlayback(BrigadeId, feet.y);
        }

        private void FinishVisualMovement()
        {
            if (_elevatorPlayback != null)
                _elevatorPlayback.EndElevatorPlayback(BrigadeId);
            _elevatorPlayback = null;
            _crossingCargoCorridor = false;
            transform.localPosition = SlotCenterLocal;
            IsAnimatingMovement = false;
            if (IsBound)
                ApplyMovementColor();
            _movementFeet = Array.Empty<Vector3>();
        }

        private void OnDisable()
        {
            if (IsAnimatingMovement)
                FinishVisualMovement();
        }

        private void ApplyRepresentative()
        {
            if (_representativeSprite != null)
            {
                _bodyRenderer.sprite = _representativeSprite;
                ReleaseRuntimeRepresentative();
                return;
            }

            if (_runtimeRepresentative == null)
                _runtimeRepresentative = BrigadeTechnicalSprite.Acquire();
            _bodyRenderer.sprite = _runtimeRepresentative;
        }

        private void ReleaseRuntimeRepresentative()
        {
            if (ReferenceEquals(_runtimeRepresentative, null))
                return;
            BrigadeTechnicalSprite.Release(_runtimeRepresentative);
            _runtimeRepresentative = null;
        }

        private void OnDestroy() => ReleaseRuntimeRepresentative();

        private void ApplyMovementColor()
        {
            if (_bodyRenderer == null || _state == null)
                return;
            Color color = GetCurrentColor();
            float x = transform.localPosition.x;
            // The committed destination may be a landing while the moving
            // representative is still in a room (or vice versa).
            bool insideShaft = _crossingCargoCorridor
                ? x > _corridorMinX && x < _corridorMaxX
                : _state.LadderLanding.HasValue;
            if (_showCargoShaftCutaway && insideShaft)
                color.a *= 0.4f;
            _bodyRenderer.color = color;
        }

        private Color GetCurrentColor()
        {
            if (_state.IsDisbanded)
            {
                return _disbandedColor;
            }

            if (_state.CurrentPersonnel <= 0)
            {
                return _noPersonnelColor;
            }

            switch (VisualActivity)
            {
                case BrigadeVisualActivity.Moving:
                    return _movingColor;
                case BrigadeVisualActivity.Working:
                    return _workingColor;
                case BrigadeVisualActivity.WorkSuspended:
                    return _workSuspendedColor;
                default:
                    return _idleColor;
            }
        }

        private void ResolveReferences()
        {
            if (_bodyRenderer == null)
            {
                _bodyRenderer =
                    GetComponent<SpriteRenderer>();
            }

            if (_bodyRenderer == null)
            {
                throw new InvalidOperationException(
                    "BrigadeView requires SpriteRenderer.");
            }
        }

        private void OnValidate()
        {
            _heightFractionOfDeck =
                Mathf.Clamp(
                    _heightFractionOfDeck,
                    0.1f,
                    1f);

            _movementAnimationDuration = Mathf.Max(0.01f, _movementAnimationDuration);
            ResolveReferences();
        }
    }
}