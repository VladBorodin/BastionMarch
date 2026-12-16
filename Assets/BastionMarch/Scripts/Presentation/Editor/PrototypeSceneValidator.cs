using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.CameraControl;
using BastionMarch.Presentation.Prototype;
using BastionMarch.Presentation.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>
    /// Checks the loaded prototype contract in an isolated preview scene.
    /// Never saves a scene, repairs a binding or changes project settings.
    /// </summary>
    public static class PrototypeSceneValidator
    {
        public const string ScenePath = "Assets/BastionMarch/Scenes/BastionPrototype.unity";
        private const string PrefabDirectory = "Assets/BastionMarch/Prefabs/Presentation/Bastion/";

        [MenuItem("BastionMarch/Validation/Prototype Scene")]
        private static void ValidateFromMenu()
        {
            var issues = ValidateBaseline();
            if (issues.Count == 0)
            {
                Debug.Log("BastionMarch prototype scene validation passed.");
                return;
            }

            foreach (string issue in issues)
                Debug.LogError(issue);
        }

        public static IReadOnlyList<string> ValidateBaseline()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Validate the prototype scene in Edit Mode.");

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                return Array.AsReadOnly(new[] { "Prototype scene asset is missing." });

            Scene preview = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                return ValidateScene(preview);
            }
            finally
            {
                if (preview.IsValid())
                    EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        public static IReadOnlyList<string> ValidateScene(Scene scene)
        {
            var issues = new List<string>();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                issues.Add("Scene must be valid and loaded.");
                return issues.AsReadOnly();
            }

            GameObject[] roots = scene.GetRootGameObjects();
            var view = FindSingle<BastionView>(roots, issues);
            var layout = FindSingle<BastionGridLayout>(roots, issues);
            var grid = FindSingle<BastionGridView>(roots, issues);
            var presenter = FindSingle<BastionPresenter>(roots, issues);
            var bootstrap = FindSingle<BastionPrototypeBootstrap>(roots, issues);
            var selection = FindSingle<ModuleSelectionController>(roots, issues);
            var route = FindSingle<RouteView>(roots, issues);
            var routeController = FindSingle<PrototypeRouteController>(roots, issues);
            var camera = FindSingle<Camera>(roots, issues);
            var cameraController = FindSingle<PrototypeCameraController>(roots, issues);
            var debugPanel = FindSingle<ModuleDebugPanel>(roots, issues);
            FindSingle<TurnPlanView>(roots, issues);

            CheckReference(view, "_layout", layout, issues);
            CheckReference(view, "_gridView", grid, issues);
            CheckReference(grid, "_layout", layout, issues);
            CheckReference(presenter, "_view", view, issues);
            CheckReference(bootstrap, "_bastionPresenter", presenter, issues);
            CheckReference(selection, "_bastionView", view, issues);
            CheckReference(route, "_layout", layout, issues);
            CheckReference(route, "_lineRenderer", route != null ? route.GetComponent<LineRenderer>() : null, issues);
            CheckReference(routeController, "_bootstrap", bootstrap, issues);
            CheckReference(routeController, "_presenter", presenter, issues);
            CheckReference(routeController, "_routeView", route, issues);
            CheckReference(cameraController, "_camera", camera, issues);
            CheckReference(cameraController, "_layout", layout, issues);
            CheckReference(cameraController, "_bastionView", view, issues);
            CheckReference(debugPanel, "_selectionController", selection, issues);
            if (debugPanel != null)
            {
                var text = ReadReference(debugPanel, "_moduleInfoText") as Component;
                if (text == null || text.gameObject.scene != scene)
                    issues.Add("ModuleDebugPanel._moduleInfoText must reference a component in the scene.");
            }

            if (camera != null && !camera.orthographic)
                issues.Add("Prototype camera must be orthographic.");

            if (layout != null && (view == null || layout.transform != view.transform ||
                !Mathf.Approximately(layout.CellWidth, 3f) ||
                !Mathf.Approximately(layout.DeckHeight, 2f) || layout.LocalOrigin != Vector2.zero))
                issues.Add("Prototype grid layout must be on BastionView with 3 x 2 cells and zero origin.");

            if (view != null)
                CheckContainers(view, issues);

            CheckPrefab<ModuleView>(view, "_moduleViewPrefab", "ModuleView.prefab", 0, issues);
            CheckPrefab<ModuleView>(view, "_layeredModuleViewPrefab", "ModuleViewLayered.prefab", 0, issues);
            CheckReference(view, "_moduleVisualCatalog",
                AssetDatabase.LoadAssetAtPath<BastionMarch.Presentation.Visuals.ModuleVisualCatalog>(
                    TechnicalVisualProfileTools.SampleFolder + "/" + TechnicalVisualProfileTools.CatalogFileName), issues);
            CheckPrefab<PassageView>(view, "_passageViewPrefab", "PassageView.prefab", 20, issues);
            CheckPrefab<BrigadeView>(view, "_brigadeViewPrefab", "BrigadeView.prefab", 30, issues);
            CheckSorting(grid, -100, issues);
            CheckSorting(route, 25, issues);
            if (route != null)
                CheckDefaultLayer(route.GetComponent<LineRenderer>(), "RouteView", issues);

            return issues.AsReadOnly();
        }

        private static T FindSingle<T>(GameObject[] roots, List<string> issues) where T : Component
        {
            var found = new List<T>();
            foreach (GameObject root in roots)
                found.AddRange(root.GetComponentsInChildren<T>(true));

            if (found.Count == 1)
                return found[0];

            issues.Add(typeof(T).Name + ": expected exactly one scene component; found " + found.Count + ".");
            return null;
        }

        private static Object ReadReference(Component owner, string field)
        {
            var property = new SerializedObject(owner).FindProperty(field);
            return property != null && property.propertyType == SerializedPropertyType.ObjectReference
                ? property.objectReferenceValue : null;
        }

        private static void CheckReference(Component owner, string field, Object expected, List<string> issues)
        {
            if (owner == null)
                return;
            if (expected == null || ReadReference(owner, field) != expected)
                issues.Add(owner.GetType().Name + "." + field + " must reference the expected object.");
        }

        private static void CheckContainers(BastionView view, List<string> issues)
        {
            var used = new HashSet<Transform>();
            foreach (string field in new[] { "_moduleContainer", "_passageContainer", "_brigadeContainer" })
            {
                var container = ReadReference(view, field) as Transform;
                if (container == null || container.parent != view.transform)
                    issues.Add("BastionView." + field + " must reference a direct child container.");
                else if (!used.Add(container))
                    issues.Add("BastionView containers must be distinct.");
            }
        }

        private static void CheckPrefab<T>(BastionView view, string field, string file, int sortingOrder,
            List<string> issues) where T : Component
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDirectory + file);
            var component = root != null ? root.GetComponent<T>() : null;
            CheckReference(view, field, component, issues);
            if (component == null)
            {
                issues.Add(file + ": required prefab component is missing.");
                return;
            }
            CheckSorting(component, sortingOrder, issues);
            CheckDefaultLayer(root.GetComponent<SpriteRenderer>(), typeof(T).Name, issues);
        }

        private static void CheckSorting(Component component, int expected, List<string> issues)
        {
            if (component == null)
                return;
            var property = new SerializedObject(component).FindProperty("_sortingOrder");
            if (property == null || property.propertyType != SerializedPropertyType.Integer ||
                property.intValue != expected)
                issues.Add(component.GetType().Name + "._sortingOrder must be " + expected + ".");
        }

        private static void CheckDefaultLayer(Renderer renderer, string name, List<string> issues)
        {
            if (renderer == null || renderer.sortingLayerID != SortingLayer.NameToID("Default"))
                issues.Add(name + " renderer must use the Default sorting layer.");
        }
    }
}
