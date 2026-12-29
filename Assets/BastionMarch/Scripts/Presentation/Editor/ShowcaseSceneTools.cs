using System;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>Builds only the saved camera, light and root. Play Mode owns all generated geometry.</summary>
    public static class ShowcaseSceneTools
    {
        public const string Folder = "Assets/BastionMarch/Scenes";
        public const string SceneFile = "BastionShowcase.unity";
        public const string ScenePath = Folder + "/" + SceneFile;
        private const string Art = "Assets/BastionMarch/Art/Presentation/";
        private const string SpriteName = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        private static readonly Vector3 Home = new Vector3(19.05f, 2.1f, -50f);
        private static readonly Vector3 ToLight = new Vector3(-.46f, .60f, -.65f).normalized;

        [MenuItem("BastionMarch/Design/Open Bastion Showcase")]
        private static void Open()
        {
            ValidateSceneInFolder(Folder);
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        // Explicit command-line entry point. Never replace an interactive editor's active scene.
        public static void GenerateForBatch()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Showcase generation requires batch mode.");

            try
            {
                RequireEditMode();
                for (int i = 0; i < SceneManager.sceneCount; i++)
                    if (SceneManager.GetSceneAt(i).isDirty)
                        throw new InvalidOperationException("Refusing to replace unsaved work.");
                var setup = EditorSceneManager.GetSceneManagerSetup();
                if (setup.Length == 0 || setup.Any(entry => string.IsNullOrEmpty(entry.path)))
                    EditorSceneManager.OpenScene(TechnicalBattleSceneTools.Folder + "/" +
                        TechnicalBattleSceneTools.SceneFile, OpenSceneMode.Single);
                bool created = EnsureSceneInFolder(Folder);
                Debug.Log((created ? "Created and validated " : "Validated existing ") + ScenePath);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
                return;
            }
            EditorApplication.Exit(0);
        }

        public static bool EnsureSceneInFolder(string folder)
        {
            string path = OutputPath(folder);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null)
            {
                ValidateSceneInFolder(folder);
                return false;
            }
            if (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta") ||
                AssetDatabase.LoadMainAssetAtPath(path) != null || AssetImporter.GetAtPath(path) != null)
                throw new InvalidOperationException("The output path is occupied. No files were replaced.");

            var setup = EditorSceneManager.GetSceneManagerSetup();
            if (setup.Length == 0 || setup.Any(entry => string.IsNullOrEmpty(entry.path)))
                throw new InvalidOperationException("Open a saved scene before generating the showcase.");

            int forwardIndex = HybridRenderProbeTools.RequireForwardRendererIndex();
            var shaders = LoadShaders();
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (!scene.IsValid() || !scene.isLoaded)
                    throw new InvalidOperationException("Could not create an isolated showcase scene.");

                var camera = Create<Camera>(scene, "Main Camera");
                camera.tag = "MainCamera";
                camera.transform.position = Home;
                camera.orthographic = true;
                camera.orthographicSize = 12.57f;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 125f;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.15f, .19f, .21f);
                var data = camera.GetUniversalAdditionalCameraData();
                data.SetRenderer(forwardIndex);
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                data.renderPostProcessing = false;
                data.renderShadows = false;

                var light = Create<Light>(scene, "Main");
                light.type = LightType.Directional;
                light.transform.rotation = Quaternion.LookRotation(-ToLight);
                light.shadows = LightShadows.None;
                light.intensity = 1f;

                var showcase = Create<BastionShowcase>(scene, "BastionShowcase");
                var settings = new SerializedObject(showcase);
                settings.FindProperty("_camera").objectReferenceValue = camera;
                settings.FindProperty("_steelShader").objectReferenceValue = shaders.steel;
                settings.FindProperty("_skyShader").objectReferenceValue = shaders.sky;
                settings.FindProperty("_spriteShader").objectReferenceValue = shaders.sprite;
                settings.ApplyModifiedPropertiesWithoutUndo();
                if (!EditorSceneManager.SaveScene(scene, path))
                    throw new IOException("Unable to save " + path);
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded && SceneManager.GetActiveScene() != previous)
                    SceneManager.SetActiveScene(previous);
            }

            ValidateSceneInFolder(folder);
            return true;
        }

        public static void ValidateSceneInFolder(string folder)
        {
            string path = OutputPath(folder);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                throw new InvalidOperationException("Missing showcase scene " + path);
            int forwardIndex = HybridRenderProbeTools.RequireForwardRendererIndex();
            var shaders = LoadShaders();
            Scene preview = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var roots = preview.GetRootGameObjects();
                if (roots.Length != 3 || roots.Any(root => !root.activeSelf || root.transform.childCount != 0))
                    throw new InvalidOperationException("Expected an empty showcase root, camera and main light.");
                T Single<T>() where T : Component => roots.SelectMany(root => root.GetComponents<T>()).Single();
                var camera = Single<Camera>();
                if (!camera.enabled || !camera.CompareTag("MainCamera") || !camera.orthographic ||
                    camera.transform.position != Home || camera.transform.rotation != Quaternion.identity ||
                    !Mathf.Approximately(camera.orthographicSize, 12.57f) ||
                    !Mathf.Approximately(camera.nearClipPlane, .1f) ||
                    !Mathf.Approximately(camera.farClipPlane, 125f) || camera.allowHDR || camera.allowMSAA)
                    throw new InvalidOperationException("Unexpected showcase camera settings.");
                var data = camera.GetComponent<UniversalAdditionalCameraData>();
                var index = data != null ? new SerializedObject(data).FindProperty("m_RendererIndex") : null;
                if (index == null || index.intValue != forwardIndex || data.renderPostProcessing ||
                    data.renderShadows || data.antialiasing != AntialiasingMode.FastApproximateAntialiasing)
                    throw new InvalidOperationException("Invalid Forward camera override.");

                var light = Single<Light>();
                if (!light.enabled || light.type != LightType.Directional || light.shadows != LightShadows.None ||
                    light.intensity <= 0f || Vector3.Dot(-light.transform.forward, ToLight) < .9999f)
                    throw new InvalidOperationException("Invalid main light.");

                var root = Single<BastionShowcase>();
                var settings = new SerializedObject(root);
                if (!root.enabled || root.transform.position != Vector3.zero ||
                    root.transform.rotation != Quaternion.identity || root.transform.localScale != Vector3.one ||
                    settings.FindProperty("_camera")?.objectReferenceValue != camera ||
                    settings.FindProperty("_steelShader")?.objectReferenceValue != shaders.steel ||
                    settings.FindProperty("_skyShader")?.objectReferenceValue != shaders.sky ||
                    settings.FindProperty("_spriteShader")?.objectReferenceValue != shaders.sprite)
                    throw new InvalidOperationException("Invalid showcase root or rendering references.");
            }
            finally
            {
                if (preview.IsValid())
                    EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static T Create<T>(Scene scene, string name) where T : Component
        {
            var obj = ObjectFactory.CreateGameObject(scene, HideFlags.None, name, typeof(T));
            if (obj.scene != scene)
            {
                Object.DestroyImmediate(obj);
                throw new InvalidOperationException("Unexpected object scene for " + name);
            }
            obj.transform.SetParent(null, false);
            obj.transform.localPosition = Vector3.zero;
            obj.transform.localRotation = Quaternion.identity;
            obj.transform.localScale = Vector3.one;
            return obj.GetComponent<T>();
        }

        private static (Shader steel, Shader sky, Shader sprite) LoadShaders()
        {
            Shader Require(Shader shader, string name)
            {
                // isSupported is not meaningful during the headless EditMode run.
                if (shader == null || shader.name != name)
                    throw new InvalidOperationException("Missing or invalid shader " + name);
                if (ShaderUtil.ShaderHasError(shader))
                {
                    string errors = string.Join("\n", ShaderUtil.GetShaderMessages(shader)
                        .Select(m => $"{m.file}({m.line}) {m.platform} {m.message}"));
                    throw new InvalidOperationException("Failed to compile " + name + "\n" + errors);
                }
                return shader;
            }
            return (
                Require(AssetDatabase.LoadAssetAtPath<Shader>(Art + "ShowcaseSteel.shader"), "BastionMarch/Showcase/Plate"),
                Require(AssetDatabase.LoadAssetAtPath<Shader>(Art + "ShowcaseSky.shader"), "BastionMarch/Showcase/Quarry"),
                Require(Shader.Find(SpriteName), SpriteName));
        }

        private static string OutputPath(string folder)
        {
            RequireEditMode();
            if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal) ||
                folder.Contains("..") || folder.Contains("\\") || !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException("Expected an existing project asset folder.", nameof(folder));
            return folder + "/" + SceneFile;
        }

        private static void RequireEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Showcase scene tools are available only in Edit Mode.");
        }
    }
}
