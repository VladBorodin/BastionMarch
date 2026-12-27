using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Presentation.Visuals;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Корневое представление снимка состояния бастиона.
    ///
    /// Не хранит прямую ссылку на Simulation Bastion.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionView : MonoBehaviour
    {
        [Header("Common references")]

        [SerializeField]
        private BastionGridLayout _layout;

        [SerializeField]
        private BastionGridView _gridView;

        [Header("Module presentation")]

        [SerializeField]
        private Transform _moduleContainer;

        [SerializeField]
        private ModuleView _moduleViewPrefab;

        [SerializeField]
        private ModuleView _layeredModuleViewPrefab;

        [SerializeField]
        private ModuleVisualCatalog _moduleVisualCatalog;

        [Header("Passage presentation")]

        [SerializeField]
        private Transform _passageContainer;

        [SerializeField]
        private PassageView _passageViewPrefab;

        [Header("Brigade presentation")]

        [SerializeField]
        private Transform _brigadeContainer;

        [SerializeField]
        private BrigadeView _brigadeViewPrefab;

        private BastionHullOutlineView _hullOutline;
        private BastionHullProtectionView _hullProtection;
        private BastionPartitionOutlineView _partitionOutline;
        private BastionCompartmentDoorView _compartmentDoorView;
        private BastionPartitionProtectionView _partitionProtection;
        private BastionShieldView _shields;
        private BastionExteriorAttachmentOutlineView _exteriorAttachmentOutline;
        private BastionExteriorSocketMarkerView _exteriorSocketMarkers;

        private readonly Dictionary<Guid, ModuleView>
            _moduleViewsById = new();

        private readonly Dictionary<Guid, PassageView>
            _passageViewsById = new();

        private readonly Dictionary<Guid, BrigadeView>
            _brigadeViewsById = new();

        public BastionPresentationState State
        {
            get;
            private set;
        }

        public bool IsBound =>
            State != null;

        /// <summary>Presentation only; the shaft footprint and hit targets remain bound.</summary>
        public bool ShowCargoShaftCutaway { get; private set; } = true;

        public void SetCargoShaftCutaway(bool showCutaway)
        {
            if (ShowCargoShaftCutaway == showCutaway)
                return;

            ShowCargoShaftCutaway = showCutaway;
            foreach (var view in _moduleViewsById.Values)
                view.SetCargoShaftCutaway(showCutaway);
            foreach (var view in _brigadeViewsById.Values)
                view.SetCargoShaftCutaway(showCutaway);
        }

        // The prototype retains its original diagnostic visibility. The
        // technical battle view explicitly opts in to a single protection mode.
        public bool ShowHullProtectionDiagnostics { get; private set; } = true;
        public bool ShowPartitionProtectionDiagnostics { get; private set; } = true;

        public void SetProtectionDiagnosticsVisibility(bool showHull, bool showPartitions)
        {
            if (ShowHullProtectionDiagnostics != showHull)
            {
                ShowHullProtectionDiagnostics = showHull;
                if (State != null)
                    RenderHullProtection(State);
            }
            if (ShowPartitionProtectionDiagnostics != showPartitions)
            {
                ShowPartitionProtectionDiagnostics = showPartitions;
                if (State != null)
                    RenderPartitionProtection(State);
            }
        }

        public IReadOnlyCollection<ModuleView> ModuleViews =>
            _moduleViewsById
                .Values
                .OrderBy(view =>
                    view.State.Position.Deck)
                .ThenBy(view =>
                    view.State.Position.X)
                .ThenBy(view =>
                    view.ModuleId)
                .ToArray();

        public IReadOnlyCollection<PassageView> PassageViews =>
            _passageViewsById
                .Values
                .OrderBy(view =>
                    view.State.Boundary.CellA.Deck)
                .ThenBy(view =>
                    view.State.Boundary.CellA.X)
                .ThenBy(view =>
                    view.State.Boundary.CellB.Deck)
                .ThenBy(view =>
                    view.State.Boundary.CellB.X)
                .ThenBy(view =>
                    view.PassageId)
                .ToArray();

        public IReadOnlyCollection<BrigadeView> BrigadeViews =>
            _brigadeViewsById
                .Values
                .OrderBy(view =>
                    view.State.CurrentModuleId)
                .ThenBy(view =>
                    view.State.Number)
                .ThenBy(view =>
                    view.BrigadeId)
                .ToArray();

        public event Action<ModuleView> ModuleClicked;

        public event Action<BastionPresentationState>
            StateRendered;

        private void Reset()
        {
            // Editor construction can precede serialized prefab assignment.
            // Awake and Render still require the complete binding.
            ResolveReferences(requireComplete: false);
        }

        private void Awake()
        {
            ResolveReferences();
        }

        public void Render(BastionPresentationState state) => Render(state, null);

        internal void Render(
            BastionPresentationState state,
            IReadOnlyDictionary<Guid, PassagePresentationState> movements,
            IReadOnlyDictionary<Guid, CargoShaftLadderPhaseStep> ladderMovements = null,
            IReadOnlyDictionary<Guid, CompartmentPhaseStep> compartmentMovements = null)
        {
            if (state == null)
            {
                throw new ArgumentNullException(
                    nameof(state));
            }

            ResolveReferences();

            bool gridMustBeRendered =
                State == null ||
                State.Width != state.Width ||
                State.DeckCount != state.DeckCount ||
                _gridView.RenderedWidth != state.Width ||
                _gridView.RenderedDeckCount !=
                    state.DeckCount;

            State = state;

            if (gridMustBeRendered)
            {
                _gridView.RenderGrid(
                    state.Width,
                    state.DeckCount);
            }

            RenderHullOutline(state);
            RenderHullProtection(state);
            RenderPartitionOutline(state);
            RenderCompartmentDoors(state);
            RenderPartitionProtection(state);
            RenderShields(state);
            RenderExteriorAttachmentOutline(state);
            RenderExteriorSocketMarkers(state);

            RenderModules(
                state.Modules);

            RenderPassages(
                state.Passages);

            RenderBrigades(
                state, movements, ladderMovements, compartmentMovements);

            StateRendered?.Invoke(State);
        }

        public bool TryGetModuleView(
            Guid moduleId,
            out ModuleView moduleView)
        {
            return _moduleViewsById.TryGetValue(
                moduleId,
                out moduleView);
        }

        public bool TryGetPassageView(
            Guid passageId,
            out PassageView passageView)
        {
            return _passageViewsById.TryGetValue(
                passageId,
                out passageView);
        }

        public bool TryGetBrigadeView(
            Guid brigadeId,
            out BrigadeView brigadeView)
        {
            return _brigadeViewsById.TryGetValue(
                brigadeId,
                out brigadeView);
        }

        public void Clear()
        {
            ClearBrigadeViews();
            ClearPassageViews();
            ClearModuleViews();
            _gridView.ClearGrid();
            if (_hullOutline != null)
                _hullOutline.Clear();
            if (_hullProtection != null)
                _hullProtection.Clear();
            if (_partitionOutline != null)
                _partitionOutline.Clear();
            if (_compartmentDoorView != null)
                _compartmentDoorView.Clear();
            if (_partitionProtection != null)
                _partitionProtection.Clear();
            if (_shields != null)
                _shields.Clear();
            if (_exteriorAttachmentOutline != null)
                _exteriorAttachmentOutline.Clear();
            if (_exteriorSocketMarkers != null)
                _exteriorSocketMarkers.Clear();

            State = null;

            StateRendered?.Invoke(null);
        }

        private void RenderHullOutline(BastionPresentationState state)
        {
            if (_hullOutline == null)
            {
                if (state.HullFaces.Count == 0)
                    return;
                var root = new GameObject("GeneratedHullOutline");
                root.transform.SetParent(transform, false);
                _hullOutline = root.AddComponent<BastionHullOutlineView>();
            }
            _hullOutline.Render(state, _layout);
        }

        private void RenderHullProtection(BastionPresentationState state)
        {
            if (_hullProtection == null)
            {
                if (!state.HasHullProtectionSnapshot || !state.HullFaceProtection.Any(item =>
                    item.BaseLayer != null || item.AdditionalLayer != null ||
                    item.EmergencySeal != null || item.Openings.Count != 0))
                    return;

                var root = new GameObject("GeneratedHullProtection");
                root.transform.SetParent(transform, false);
                _hullProtection = root.AddComponent<BastionHullProtectionView>();
            }
            _hullProtection.Render(state, _layout, ShowHullProtectionDiagnostics);
        }

        private void RenderPartitionOutline(BastionPresentationState state)
        {
            if (_partitionOutline == null)
            {
                if (state.PartitionBoundaries.Count == 0)
                    return;
                var root = new GameObject("GeneratedPartitionOutline");
                root.transform.SetParent(transform, false);
                _partitionOutline = root.AddComponent<BastionPartitionOutlineView>();
            }
            _partitionOutline.Render(state, _layout);
        }

        private void RenderCompartmentDoors(BastionPresentationState state)
        {
            if (_compartmentDoorView == null)
            {
                if (state.CompartmentDoors.Count == 0)
                    return;
                var root = new GameObject("GeneratedCompartmentDoors");
                root.transform.SetParent(transform, false);
                _compartmentDoorView = root.AddComponent<BastionCompartmentDoorView>();
            }
            _compartmentDoorView.Render(state, _layout);
        }

        private void RenderPartitionProtection(BastionPresentationState state)
        {
            if (_partitionProtection == null)
            {
                if (!BastionPartitionProtectionView.HasRenderableData(state))
                    return;
                var root = new GameObject("GeneratedPartitionProtection");
                root.transform.SetParent(transform, false);
                _partitionProtection = root.AddComponent<BastionPartitionProtectionView>();
            }
            _partitionProtection.Render(state, _layout, ShowPartitionProtectionDiagnostics);
        }

        private void RenderShields(BastionPresentationState state)
        {
            if (_shields == null)
            {
                if (!state.HasShieldSnapshot || state.ShieldCount == 0)
                    return;
                var root = new GameObject("GeneratedShields");
                root.transform.SetParent(transform, false);
                _shields = root.AddComponent<BastionShieldView>();
            }
            _shields.Render(state, _layout);
        }

        private void RenderExteriorAttachmentOutline(BastionPresentationState state)
        {
            if (_exteriorAttachmentOutline == null)
            {
                if (state.ExteriorAttachmentCount == 0)
                    return;
                var root = new GameObject("GeneratedExteriorAttachmentOutline");
                root.transform.SetParent(transform, false);
                _exteriorAttachmentOutline = root.AddComponent<BastionExteriorAttachmentOutlineView>();
            }
            _exteriorAttachmentOutline.Render(state, _layout);
        }

        private void RenderExteriorSocketMarkers(BastionPresentationState state)
        {
            if (_exteriorSocketMarkers == null)
            {
                if (state.ExteriorSocketCount == 0)
                    return;
                var root = new GameObject("GeneratedExteriorSocketMarkers");
                root.transform.SetParent(transform, false);
                _exteriorSocketMarkers = root.AddComponent<BastionExteriorSocketMarkerView>();
            }
            _exteriorSocketMarkers.Render(state, _layout);
        }

        private void RenderModules(
            IReadOnlyList<ModulePresentationState>
                moduleStates)
        {
            var incomingModuleIds =
                new HashSet<Guid>(
                    moduleStates.Select(
                        module =>
                            module.ModuleId));

            RemoveMissingModuleViews(
                incomingModuleIds);

            foreach (
                ModulePresentationState moduleState
                in moduleStates)
            {
                if (_moduleViewsById.TryGetValue(
                        moduleState.ModuleId,
                        out ModuleView existingView))
                {
                    existingView.ApplyState(
                        moduleState);
                    existingView.ApplyVisualProfile(FindVisualProfile(moduleState));

                    continue;
                }

                CreateModuleView(
                    moduleState);
            }
        }

        private void RenderPassages(
            IReadOnlyList<PassagePresentationState>
                passageStates)
        {
            var incomingPassageIds =
                new HashSet<Guid>(
                    passageStates.Select(
                        passage =>
                            passage.PassageId));

            RemoveMissingPassageViews(
                incomingPassageIds);

            foreach (
                PassagePresentationState passageState
                in passageStates)
            {
                if (_passageViewsById.TryGetValue(
                        passageState.PassageId,
                        out PassageView existingView))
                {
                    existingView.ApplyState(
                        passageState);

                    continue;
                }

                CreatePassageView(
                    passageState);
            }
        }

        private void RenderBrigades(
            BastionPresentationState state,
            IReadOnlyDictionary<Guid, PassagePresentationState> movements,
            IReadOnlyDictionary<Guid, CargoShaftLadderPhaseStep> ladderMovements,
            IReadOnlyDictionary<Guid, CompartmentPhaseStep> compartmentMovements)
        {
            BrigadePresentationState[] deployedBrigades =
                state.Brigades
                    .Where(brigade => brigade.HasVisibleRepresentative)
                    .ToArray();

            var incomingBrigadeIds =
                new HashSet<Guid>(
                    deployedBrigades.Select(
                        brigade =>
                            brigade.BrigadeId));

            RemoveMissingBrigadeViews(
                incomingBrigadeIds);

            var brigadesByModule =
                deployedBrigades
                    .GroupBy(brigade => (ModuleId: brigade.CurrentModuleId ??
                        brigade.LadderLanding?.ShaftModuleId, Landing: brigade.LadderLanding,
                        Empty: brigade.EmptyCompartment))
                    .OrderBy(group => group.Key.ModuleId)
                    .ThenBy(group => group.Key.Empty?.Deck ?? group.Key.Landing?.Deck ?? -1)
                    .ThenBy(group => group.Key.Empty?.X ?? -1)
                    .ThenBy(group => group.Key.Landing.HasValue ? (int)group.Key.Landing.Value.Side : -1);

            foreach (var moduleGroup in brigadesByModule)
            {
                ModulePresentationState moduleState = null;
                if (!moduleGroup.Key.Empty.HasValue &&
                    (!moduleGroup.Key.ModuleId.HasValue ||
                     !state.TryGetModule(moduleGroup.Key.ModuleId.Value, out moduleState)))
                {
                    throw new InvalidOperationException(
                        "Deployed brigade references " +
                        "a module missing from presentation state.");
                }

                BrigadePresentationState[] moduleBrigades =
                    moduleGroup
                        .OrderBy(brigade =>
                            brigade.Number)
                        .ThenBy(brigade =>
                            brigade.BrigadeId)
                        .ToArray();

                int slotCount =
                    moduleBrigades.Length;

                for (int slotIndex = 0;
                    slotIndex < slotCount;
                    slotIndex++)
                {
                    BrigadePresentationState brigadeState =
                        moduleBrigades[slotIndex];

                    if (_brigadeViewsById.TryGetValue(
                            brigadeState.BrigadeId,
                            out BrigadeView existingView))
                    {
                        // Start at the prior committed slot even if an earlier animation
                        // has not finished yet. Never queue stale visual movement.
                        Vector3 fromFeet = existingView.FloorSlotLocal;
                        var previousModule = existingView.ModuleState;
                        PassagePresentationState arrival = null;
                        if (movements != null && !existingView.State.LadderLanding.HasValue &&
                            !brigadeState.LadderLanding.HasValue &&
                            previousModule != null && moduleState != null &&
                            previousModule.ModuleId != moduleState.ModuleId &&
                            movements.TryGetValue(brigadeState.BrigadeId, out var passage) &&
                            passage.ConnectsModule(previousModule.ModuleId) &&
                            passage.ConnectsModule(moduleState.ModuleId))
                            arrival = passage;

                        existingView.ApplyState(brigadeState, moduleState, slotIndex, slotCount, arrival);

                        if (ladderMovements != null &&
                            ladderMovements.TryGetValue(brigadeState.BrigadeId, out var ladderStep))
                        {
                            existingView.PlayResolvedLadderMovement(fromFeet, ladderStep);
                        }
                        else if (compartmentMovements != null &&
                            compartmentMovements.TryGetValue(brigadeState.BrigadeId, out var compartmentStep))
                        {
                            existingView.PlayResolvedCompartmentMovement(fromFeet, compartmentStep);
                        }
                        else if (arrival != null)
                        {
                            _passageViewsById.TryGetValue(arrival.PassageId, out var passageView);
                            existingView.PlayResolvedMovement(fromFeet, previousModule, arrival, passageView);
                        }

                        continue;
                    }

                    CreateBrigadeView(
                        brigadeState,
                        moduleState,
                        slotIndex,
                        slotCount);
                }
            }
        }

        private ModuleVisualProfile FindVisualProfile(ModulePresentationState state)
        {
            return _moduleVisualCatalog != null &&
                   _moduleVisualCatalog.TryGet(state.DefinitionId, out var profile)
                ? profile : null;
        }

        private void CreateModuleView(
            ModulePresentationState state)
        {
            ModuleVisualProfile profile = FindVisualProfile(state);
            ModuleView prefab = _moduleViewPrefab;
            if (profile != null && _layeredModuleViewPrefab != null)
            {
                var layers = _layeredModuleViewPrefab.GetComponent<ModuleVisualLayers>();
                if (layers != null && layers.HasValidBindings)
                    prefab = _layeredModuleViewPrefab;
            }

            ModuleView moduleView =
                Instantiate(
                    prefab,
                    _moduleContainer);

            moduleView.SetCargoShaftCutaway(ShowCargoShaftCutaway);
            moduleView.Bind(
                state,
                _layout);
            moduleView.ApplyVisualProfile(profile);

            moduleView.Clicked +=
                HandleModuleViewClicked;

            _moduleViewsById.Add(
                state.ModuleId,
                moduleView);
        }

        private void CreatePassageView(
            PassagePresentationState state)
        {
            PassageView passageView =
                Instantiate(
                    _passageViewPrefab,
                    _passageContainer);

            passageView.Bind(
                state,
                _layout);

            _passageViewsById.Add(
                state.PassageId,
                passageView);
        }

        private void CreateBrigadeView(
            BrigadePresentationState brigadeState,
            ModulePresentationState moduleState,
            int slotIndex,
            int slotCount)
        {
            BrigadeView brigadeView =
                Instantiate(
                    _brigadeViewPrefab,
                    _brigadeContainer);

            brigadeView.SetCargoShaftCutaway(ShowCargoShaftCutaway);
            brigadeView.Bind(
                brigadeState,
                moduleState,
                _layout,
                slotIndex,
                slotCount);

            _brigadeViewsById.Add(
                brigadeState.BrigadeId,
                brigadeView);
        }

        private void RemoveMissingModuleViews(
            ISet<Guid> incomingModuleIds)
        {
            Guid[] removedModuleIds =
                _moduleViewsById
                    .Keys
                    .Where(moduleId =>
                        !incomingModuleIds.Contains(
                            moduleId))
                    .ToArray();

            foreach (
                Guid moduleId
                in removedModuleIds)
            {
                ModuleView moduleView =
                    _moduleViewsById[moduleId];

                moduleView.Clicked -=
                    HandleModuleViewClicked;

                _moduleViewsById.Remove(
                    moduleId);

                if (moduleView != null)
                {
                    // Prevent stale hit targets before deferred Unity destruction.
                    moduleView.gameObject.SetActive(false);
                    Destroy(
                        moduleView.gameObject);
                }
            }
        }

        private void RemoveMissingPassageViews(
            ISet<Guid> incomingPassageIds)
        {
            Guid[] removedPassageIds =
                _passageViewsById
                    .Keys
                    .Where(passageId =>
                        !incomingPassageIds.Contains(
                            passageId))
                    .ToArray();

            foreach (
                Guid passageId
                in removedPassageIds)
            {
                PassageView passageView =
                    _passageViewsById[passageId];

                _passageViewsById.Remove(
                    passageId);

                if (passageView != null)
                {
                    // Prevent stale hit targets before deferred Unity destruction.
                    passageView.gameObject.SetActive(false);
                    Destroy(
                        passageView.gameObject);
                }
            }
        }

        private void RemoveMissingBrigadeViews(
            ISet<Guid> incomingBrigadeIds)
        {
            Guid[] removedBrigadeIds =
                _brigadeViewsById
                    .Keys
                    .Where(brigadeId =>
                        !incomingBrigadeIds.Contains(
                            brigadeId))
                    .ToArray();

            foreach (
                Guid brigadeId
                in removedBrigadeIds)
            {
                BrigadeView brigadeView =
                    _brigadeViewsById[brigadeId];

                _brigadeViewsById.Remove(
                    brigadeId);

                if (brigadeView != null)
                {
                    // Hide immediately (Unity destruction is deferred), also
                    // releasing an in-flight visual lift playback on disable.
                    brigadeView.gameObject.SetActive(false);
                    Destroy(
                        brigadeView.gameObject);
                }
            }
        }

        private void ClearModuleViews()
        {
            foreach (
                ModuleView moduleView
                in _moduleViewsById.Values)
            {
                if (moduleView == null)
                {
                    continue;
                }

                moduleView.Clicked -=
                    HandleModuleViewClicked;

                moduleView.gameObject.SetActive(false);
                Destroy(
                    moduleView.gameObject);
            }

            _moduleViewsById.Clear();
        }

        private void ClearBrigadeViews()
        {
            foreach (
                BrigadeView brigadeView
                in _brigadeViewsById.Values)
            {
                if (brigadeView == null)
                {
                    continue;
                }

                brigadeView.gameObject.SetActive(false);
                Destroy(
                    brigadeView.gameObject);
            }

            _brigadeViewsById.Clear();
        }

        private void ClearPassageViews()
        {
            foreach (
                PassageView passageView
                in _passageViewsById.Values)
            {
                if (passageView == null)
                {
                    continue;
                }

                passageView.gameObject.SetActive(false);
                Destroy(
                    passageView.gameObject);
            }

            _passageViewsById.Clear();
        }

        private void HandleModuleViewClicked(
            ModuleView moduleView)
        {
            if (moduleView == null)
            {
                return;
            }

            ModuleClicked?.Invoke(
                moduleView);
        }

        private void ResolveReferences(bool requireComplete = true)
        {
            if (_layout == null)
            {
                _layout =
                    GetComponent<BastionGridLayout>();
            }

            if (_gridView == null)
            {
                _gridView =
                    GetComponentInChildren<
                        BastionGridView>(
                            includeInactive: true);
            }

            if (_moduleContainer == null)
            {
                _moduleContainer =
                    FindDirectChild(
                        "ModuleContainer");
            }

            if (_passageContainer == null)
            {
                _passageContainer =
                    FindDirectChild(
                        "PassageContainer");
            }

            if (_brigadeContainer == null)
            {
                _brigadeContainer =
                    FindDirectChild(
                        "BrigadeContainer");
            }

            if (!requireComplete)
                return;

            if (_layout == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "BastionGridLayout.");
            }

            if (_gridView == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "BastionGridView.");
            }

            if (_moduleContainer == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "ModuleContainer.");
            }

            if (_moduleViewPrefab == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "ModuleView prefab.");
            }

            if (_passageContainer == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "PassageContainer.");
            }

            if (_passageViewPrefab == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "PassageView prefab.");
            }

            if (_brigadeContainer == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "BrigadeContainer.");
            }

            if (_brigadeViewPrefab == null)
            {
                throw new InvalidOperationException(
                    "BastionView requires " +
                    "BrigadeView prefab.");
            }
        }

        private Transform FindDirectChild(
            string childName)
        {
            Transform child =
                transform.Find(
                    childName);

            return child;
        }
    }
}