using System;
using System.IO;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.Visuals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>
    /// Creates only a separate technical scene using the existing art assets.
    /// No scene YAML templates, build settings changes, or prototype edits.
    /// Existing scene assets and unsaved editor work are never overwritten.
    /// </summary>
    public static class TechnicalBattleSceneTools
    {
        public const string Folder = "Assets/BastionMarch/Scenes";
        public const string SceneFile = "TechnicalBattle.unity";
        private const string Prefabs = "Assets/BastionMarch/Prefabs/Presentation/Bastion/";
        private const string CatalogPath = "Assets/BastionMarch/Data/Presentation/MVC_Technical.asset";

        [MenuItem("BastionMarch/Assets/Create Technical Battle Scene")]
        private static void CreateFromMenu()
        {
            try
            {
                bool created = EnsureSceneInFolder(Folder);
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(Folder + "/" + SceneFile);
                Debug.Log(created ? "Created TechnicalBattle.unity. Open the selected scene separately and press Play." :
                    "Technical battle scene already exists; no changes made.");
            }
            catch (Exception exception)
            {
                Debug.LogError("Cannot create technical battle scene: " + exception.Message);
            }
        }

        public static bool EnsureSceneInFolder(string folder)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Create the technical battle scene in Edit Mode.");
            if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal) ||
                !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException("An existing Assets subfolder is required.", nameof(folder));

            string path = folder + "/" + SceneFile;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null)
                return false;
            if (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta") ||
                AssetDatabase.LoadMainAssetAtPath(path) != null || AssetImporter.GetAtPath(path) != null)
                throw new InvalidOperationException("Technical scene output path is occupied; existing data is preserved.");

            // An additive scene cannot be created while an untitled scene is
            // open. Never prompt to save or discard unrelated work here.
            var setup = EditorSceneManager.GetSceneManagerSetup();
            if (setup.Length == 0)
                throw new InvalidOperationException("Open a saved scene before creating the technical battle scene.");
            foreach (var entry in setup)
                if (string.IsNullOrEmpty(entry.path))
                    throw new InvalidOperationException("Open a saved scene before creating the technical battle scene.");

            var modulePrefab = LoadPrefab<ModuleView>("ModuleView.prefab");
            var layeredPrefab = LoadPrefab<ModuleView>("ModuleViewLayered.prefab");
            var passagePrefab = LoadPrefab<PassageView>("PassageView.prefab");
            var brigadePrefab = LoadPrefab<BrigadeView>("BrigadeView.prefab");
            var catalog = AssetDatabase.LoadAssetAtPath<ModuleVisualCatalog>(CatalogPath);
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TechnicalSpriteTools.SamplePath);
            if (catalog == null || sprite == null)
                throw new InvalidOperationException("Existing technical visual catalog and sprite are required.");

            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (!scene.IsValid() || !scene.isLoaded)
                    throw new InvalidOperationException("Cannot create isolated technical battle scene.");

                var root = Create(scene, "TechnicalBattle", typeof(TechnicalBattleSceneView), typeof(TechnicalBattleBootstrap));
                var own = Create(scene, "OwnStructure", typeof(BastionGridLayout));
                own.transform.SetParent(root.transform, false);
                var layout = own.GetComponent<BastionGridLayout>();
                var grid = Child(scene, own.transform, "GridView", typeof(BastionGridView)).GetComponent<BastionGridView>();
                SetReference(grid, "_layout", layout);
                var gridSettings = new SerializedObject(grid);
                gridSettings.FindProperty("_renderPrototypeGridOnStart").boolValue = false;
                gridSettings.ApplyModifiedPropertiesWithoutUndo();

                Transform modules = Child(scene, own.transform, "ModuleContainer").transform;
                Transform passages = Child(scene, own.transform, "PassageContainer").transform;
                Transform brigades = Child(scene, own.transform, "BrigadeContainer").transform;
                var view = own.AddComponent<BastionView>();
                SetReference(view, "_layout", layout);
                SetReference(view, "_gridView", grid);
                SetReference(view, "_moduleContainer", modules);
                SetReference(view, "_moduleViewPrefab", modulePrefab);
                SetReference(view, "_layeredModuleViewPrefab", layeredPrefab);
                SetReference(view, "_moduleVisualCatalog", catalog);
                SetReference(view, "_passageContainer", passages);
                SetReference(view, "_passageViewPrefab", passagePrefab);
                SetReference(view, "_brigadeContainer", brigades);
                SetReference(view, "_brigadeViewPrefab", brigadePrefab);

                var external = Child(scene, root.transform, "OwnExternalParticipants", typeof(OwnedExternalParticipantRosterView))
                    .GetComponent<OwnedExternalParticipantRosterView>();
                var intel = Child(scene, root.transform, "DisclosedIntel").transform;

                var camera = Create(scene, "BattleCamera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 42f;
                camera.transform.position = new Vector3(0f, 6f, -100f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.078f, 0.090f, 0.118f, 1f);
                // Default 2D renderer; a neutral global light also covers
                // technical SpriteRenderers with lit default materials.
                var light = Create(scene, "TechnicalGlobalLight", typeof(Light2D)).GetComponent<Light2D>();
                light.lightType = Light2D.LightType.Global;
                light.intensity = 1f;

                var sceneView = root.GetComponent<TechnicalBattleSceneView>();
                SetReference(sceneView, "_ownView", view);
                SetReference(sceneView, "_ownLayout", layout);
                SetReference(sceneView, "_externalView", external);
                SetReference(sceneView, "_externalLightSprite", sprite);
                SetReference(sceneView, "_intelRoot", intel);
                SetReference(sceneView, "_battleCamera", camera);
                SetReference(root.GetComponent<TechnicalBattleBootstrap>(), "_sceneView", sceneView);

                if (!EditorSceneManager.SaveScene(scene, path))
                    throw new IOException("Cannot save technical battle scene.");
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded && SceneManager.GetActiveScene() != previous)
                    SceneManager.SetActiveScene(previous);
            }

            return true;
        }

        private static T LoadPrefab<T>(string file) where T : Component
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + file);
            var component = prefab != null ? prefab.GetComponent<T>() : null;
            if (component == null)
                throw new InvalidOperationException("Required presentation prefab is missing: " + file);
            return component;
        }

        private static GameObject Create(Scene scene, string name, params Type[] components)
        {
            GameObject result = ObjectFactory.CreateGameObject(scene, HideFlags.None, name, components);
            if (result.scene != scene)
            {
                Object.DestroyImmediate(result);
                throw new InvalidOperationException("Object was created outside the technical battle scene: " + name);
            }
            result.transform.SetParent(null, false);
            result.transform.localPosition = Vector3.zero;
            result.transform.localRotation = Quaternion.identity;
            result.transform.localScale = Vector3.one;
            return result;
        }

        private static GameObject Child(Scene scene, Transform parent, string name, params Type[] components)
        {
            var child = Create(scene, name, components);
            child.transform.SetParent(parent, false);
            return child;
        }

        private static void SetReference(Component owner, string field, Object value)
        {
            var serialized = new SerializedObject(owner);
            var property = serialized.FindProperty(field);
            if (property == null || property.propertyType != SerializedPropertyType.ObjectReference || value == null)
                throw new InvalidOperationException("Cannot assign technical scene reference: " + field);
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
