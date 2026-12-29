using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>Isolated rendering experiment; not a game scene or a pipeline migration.</summary>
    public static class HybridRenderProbeTools
    {
        public const string Folder = "Assets/BastionMarch/Scenes/TechnicalHybrid";
        public const string SceneFile = "HybridRenderProbe.unity";
        public const string LitFile = "ProbeMeshLit.mat";
        public const string UnlitFile = "ProbeMeshUnlit.mat";
        public const string SpriteFile = "ProbeSpriteUnlit.mat";
        private const string PipelinePath = "Assets/Settings/UniversalRP.asset";
        private const string Renderer2DPath = "Assets/Settings/Renderer2D.asset";
        private const string ForwardRendererPath = "Assets/Settings/RendererForward.asset";
        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string UnlitShader = "Universal Render Pipeline/Unlit";
        private const string SpriteShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        private static readonly string[] OutputFiles = { SceneFile, LitFile, UnlitFile, SpriteFile };

        [MenuItem("BastionMarch/Assets/Create Hybrid Render Probe")]
        private static void CreateFromMenu()
        {
            try
            {
                RequireEditMode();
                LoadSource();
                RequireShader(LitShader);
                RequireShader(UnlitShader);
                RequireShader(SpriteShader);
                if (!AssetDatabase.IsValidFolder(Folder))
                {
                    RequireSavedSceneSetup(EditorSceneManager.GetSceneManagerSetup());
                    RequireForwardRendererIndex();
                    if (Occupied(Folder))
                        throw new InvalidOperationException("Probe folder path is occupied.");
                    if (string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets/BastionMarch/Scenes", "TechnicalHybrid")))
                        throw new IOException("Cannot create probe folder.");
                }
                bool created = EnsureProbeInFolder(Folder);
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(Folder + "/" + SceneFile);
                Debug.Log(created ? "Created hybrid render probe. Open its scene to inspect rendering." :
                    "Hybrid render probe already exists; no changes made.");
            }
            catch (Exception exception)
            {
                Debug.LogError("Cannot create hybrid render probe: " + exception.Message);
            }
        }

        [MenuItem("BastionMarch/Validation/Hybrid Render Probe")]
        private static void ValidateFromMenu()
        {
            try
            {
                ValidateProbeInFolder(Folder);
                Debug.Log("BastionMarch hybrid render probe structure validation passed. Rendering requires Game view inspection.");
            }
            catch (Exception exception)
            {
                Debug.LogError("Hybrid render probe validation failed: " + exception.Message);
            }
        }

        public static bool EnsureProbeInFolder(string folder)
        {
            RequireEditMode();
            RequireFolder(folder);
            Sprite source = LoadSource();
            Shader litShader = RequireShader(LitShader);
            Shader unlitShader = RequireShader(UnlitShader);
            Shader spriteShader = RequireShader(SpriteShader);
            int occupied = 0;
            foreach (string file in OutputFiles)
                if (Occupied(folder + "/" + file)) occupied++;
            if (occupied != 0)
            {
                if (occupied != OutputFiles.Length)
                    throw new InvalidOperationException("Probe output is incomplete; existing assets are preserved.");
                ValidateProbeInFolder(folder);
                return false;
            }

            // Unity cannot add an ordinary scene while an untitled scene is open.
            // Fail before creating any output and never save or discard the user's work.
            RequireSavedSceneSetup(EditorSceneManager.GetSceneManagerSetup());
            int forwardIndex = RequireForwardRendererIndex();
            Scene previous = SceneManager.GetActiveScene();
            Scene probe = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (!probe.IsValid() || !probe.isLoaded)
                    throw new InvalidOperationException("Cannot create isolated probe scene.");

                // Persist materials only after scene creation has succeeded.
                // Never save unrelated assets.
                var meshColor = new Color(0.55f, 0.62f, 0.68f, 1f);
                Material lit = CreateMaterial(folder + "/" + LitFile, litShader, meshColor);
                Material unlit = CreateMaterial(folder + "/" + UnlitFile, unlitShader, meshColor);
                Material sprite = CreateMaterial(folder + "/" + SpriteFile, spriteShader, Color.white);
                BuildProbe(probe, source, lit, unlit, sprite, forwardIndex);
                if (!EditorSceneManager.SaveScene(probe, folder + "/" + SceneFile))
                    throw new IOException("Cannot save probe scene.");
            }
            finally
            {
                if (probe.IsValid() && probe.isLoaded)
                    EditorSceneManager.CloseScene(probe, true);
                // The editor normally keeps the host active in additive mode.
                // Restore only if closing the probe actually changed it.
                if (previous.IsValid() && previous.isLoaded && SceneManager.GetActiveScene() != previous)
                    SceneManager.SetActiveScene(previous);
            }
            ValidateProbeInFolder(folder);
            return true;
        }

        private static void BuildProbe(Scene scene, Sprite source, Material lit, Material unlit, Material sprite, int forwardIndex)
        {
            // EditMode tests may prohibit SetActiveScene even for a loaded scene.
            // Create every object directly in the target scene instead.
            var camera = CreateRoot(scene, "ProbeCamera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.position = new Vector3(0f, 0f, -12f);
            camera.orthographic = true;
            camera.orthographicSize = 3.5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.08f, 0.10f, 0.13f);
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.SetRenderer(forwardIndex);
            cameraData.renderShadows = true;
            var light = CreateRoot(scene, "DirectionalLight", typeof(Light)).GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(35f, -25f, 0f);
            BuildSample(scene, "UnlitSample", -2.2f, unlit, source, sprite);
            BuildSample(scene, "LitSample", 2.2f, lit, source, sprite);
        }

        private static void BuildSample(Scene scene, string name, float x, Material mesh, Sprite source, Material sprite)
        {
            var root = CreateRoot(scene, name).transform;
            root.position = new Vector3(x, 0f, 0f);
            Cube(root, "BackPanel", new Vector3(0f, 0f, 0.8f), new Vector3(3.4f, 2.4f, 0.3f), mesh);
            Cube(root, "Roof", new Vector3(0f, 1.15f, 0.25f), new Vector3(3.4f, 0.25f, 1.4f), mesh);
            Cube(root, "Floor", new Vector3(0f, -1.15f, 0.25f), new Vector3(3.4f, 0.25f, 1.4f), mesh);
            Cube(root, "LeftWall", new Vector3(-1.6f, 0f, 0.25f), new Vector3(0.2f, 2.4f, 1.4f), mesh);
            Cube(root, "RightWall", new Vector3(1.6f, 0f, 0.25f), new Vector3(0.2f, 2.4f, 1.4f), mesh);
            // Deliberate overlap: this near mesh should occlude the bottom of the sprite
            // if the renderer honors depth across these material passes.
            Cube(root, "FrontLip", new Vector3(0f, -0.85f, -0.65f), new Vector3(2.6f, 0.22f, 0.25f), mesh);
            var terrain = Cube(root, "Terrain", new Vector3(0f, -1.85f, 0.6f), new Vector3(3.7f, 0.65f, 2f), mesh);
            terrain.localRotation = Quaternion.Euler(18f, 0f, 6f);
            var cutaway = CreateRoot(scene, "CutawaySprite", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            cutaway.transform.SetParent(root, false);
            cutaway.transform.localPosition = Vector3.zero;
            cutaway.sprite = source;
            cutaway.sharedMaterial = sprite;
            cutaway.sortingOrder = 1;
        }

        private static Transform Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            GameObject cube = CreateRoot(parent.gameObject.scene, name, typeof(MeshFilter), typeof(MeshRenderer));
            // The same persistent built-in mesh used by Unity's cube primitive.
            Mesh mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (mesh == null)
                throw new InvalidOperationException("Unity built-in cube mesh is unavailable.");
            cube.GetComponent<MeshFilter>().sharedMesh = mesh;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = size;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
            return cube.transform;
        }

        private static GameObject CreateRoot(Scene scene, string name, params Type[] components)
        {
            GameObject result = ObjectFactory.CreateGameObject(scene, HideFlags.None, name, components);
            if (result.scene != scene)
            {
                Object.DestroyImmediate(result);
                throw new InvalidOperationException("Object was created outside the probe scene: " + name);
            }
            // Ignore any editor default parent when constructing the probe hierarchy.
            result.transform.SetParent(null, false);
            return result;
        }

        public static void ValidateProbeInFolder(string folder)
        {
            RequireEditMode();
            RequireFolder(folder);
            int forwardIndex = RequireForwardRendererIndex();
            Sprite source = LoadSource();
            Material lit = LoadMaterial(folder + "/" + LitFile, LitShader);
            Material unlit = LoadMaterial(folder + "/" + UnlitFile, UnlitShader);
            Material sprite = LoadMaterial(folder + "/" + SpriteFile, SpriteShader);
            string path = folder + "/" + SceneFile;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                throw new InvalidOperationException("Probe scene asset is missing.");
            Scene preview = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var roots = preview.GetRootGameObjects();
                if (roots.Length != 4)
                    throw new InvalidOperationException("Expected four probe root objects.");
                var camera = FindRoot(roots, "ProbeCamera").GetComponent<Camera>();
                var light = FindRoot(roots, "DirectionalLight").GetComponent<Light>();
                if (camera == null || !camera.orthographic || camera.transform.position != new Vector3(0f, 0f, -12f) ||
                    camera.transform.rotation != Quaternion.identity || !Mathf.Approximately(camera.orthographicSize, 3.5f) ||
                    light == null || light.type != LightType.Directional)
                    throw new InvalidOperationException("Probe camera or directional light is invalid.");
                var cameraData = camera.GetComponent<UniversalAdditionalCameraData>();
                // URP exposes SetRenderer, but the serialized index is needed to
                // reject an invalid override that would silently fall back to default.
                var index = cameraData != null ? new SerializedObject(cameraData).FindProperty("m_RendererIndex") : null;
                if (index == null || index.intValue != forwardIndex || !cameraData.renderShadows)
                    throw new InvalidOperationException("Probe camera must explicitly use RendererForward with shadows enabled.");
                if (!light.enabled || light.shadows != LightShadows.Soft ||
                    Quaternion.Angle(light.transform.rotation, Quaternion.Euler(35f, -25f, 0f)) > 0.1f)
                    throw new InvalidOperationException("Probe directional light must use the reference rotation and Soft Shadows.");
                ValidateSample(FindRoot(roots, "UnlitSample"), -2.2f, unlit, source, sprite);
                ValidateSample(FindRoot(roots, "LitSample"), 2.2f, lit, source, sprite);
            }
            finally
            {
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        internal static int RequireForwardRendererIndex()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            var defaultRenderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(Renderer2DPath);
            var forward = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(ForwardRendererPath);
            if (pipeline == null || GraphicsSettings.currentRenderPipeline != pipeline || defaultRenderer == null ||
                forward == null || forward.renderingMode != RenderingMode.Forward)
                throw new InvalidOperationException("Expected UniversalRP with the existing Renderer2D and RendererForward assets (Forward path).");

            // Read only: registering or replacing renderers is an explicit editor action.
            var serialized = new SerializedObject(pipeline);
            var list = serialized.FindProperty("m_RendererDataList");
            var defaultIndex = serialized.FindProperty("m_DefaultRendererIndex");
            if (list == null || !list.isArray || defaultIndex == null || defaultIndex.intValue < 0 ||
                defaultIndex.intValue >= list.arraySize ||
                list.GetArrayElementAtIndex(defaultIndex.intValue).objectReferenceValue != defaultRenderer)
                throw new InvalidOperationException("Renderer2D must remain the default renderer of UniversalRP.");

            int index = -1;
            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue != forward) continue;
                if (index >= 0)
                    throw new InvalidOperationException("RendererForward is registered more than once in UniversalRP.");
                index = i;
            }
            if (index < 0)
                throw new InvalidOperationException("Register RendererForward in UniversalRP before creating the probe.");
            return index;
        }

        private static void ValidateSample(GameObject root, float x, Material mesh, Sprite source, Material sprite)
        {
            if (root.transform.position != new Vector3(x, 0f, 0f) || root.transform.childCount != 8 ||
                root.GetComponentsInChildren<Collider>(true).Length != 0 || root.GetComponentsInChildren<Collider2D>(true).Length != 0)
                throw new InvalidOperationException("Probe sample hierarchy is invalid: " + root.name);
            foreach (string name in new[] { "BackPanel", "Roof", "Floor", "LeftWall", "RightWall", "FrontLip", "Terrain" })
            {
                Transform child = root.transform.Find(name);
                var renderer = child != null ? child.GetComponent<MeshRenderer>() : null;
                var filter = child != null ? child.GetComponent<MeshFilter>() : null;
                if (renderer == null || !renderer.enabled || renderer.sharedMaterial != mesh || filter == null || filter.sharedMesh == null)
                    throw new InvalidOperationException("Probe mesh is invalid: " + root.name + "/" + name);
            }
            Transform cutaway = root.transform.Find("CutawaySprite");
            var sr = cutaway != null ? cutaway.GetComponent<SpriteRenderer>() : null;
            if (sr == null || !sr.enabled || sr.sprite != source || sr.sharedMaterial != sprite ||
                sr.sortingOrder != 1 || cutaway.localPosition != Vector3.zero || cutaway.localScale != Vector3.one)
                throw new InvalidOperationException("Probe sprite is invalid: " + root.name);
            if (root.transform.Find("FrontLip").localPosition.z >= cutaway.localPosition.z ||
                root.transform.Find("BackPanel").localPosition.z <= cutaway.localPosition.z)
                throw new InvalidOperationException("Probe depth ordering is invalid: " + root.name);
        }

        private static GameObject FindRoot(GameObject[] roots, string name)
        {
            GameObject match = Array.Find(roots, root => root.name == name);
            if (match == null) throw new InvalidOperationException("Missing probe root: " + name);
            return match;
        }

        private static Material CreateMaterial(string path, Shader shader, Color color)
        {
            var material = new Material(shader);
            try
            {
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
                AssetDatabase.CreateAsset(material, path);
                AssetDatabase.SaveAssetIfDirty(material);
                return material;
            }
            finally
            {
                if (!EditorUtility.IsPersistent(material)) Object.DestroyImmediate(material);
            }
        }

        private static Material LoadMaterial(string path, string shaderName)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null || material.shader == null || material.shader.name != shaderName)
                throw new InvalidOperationException("Probe material is missing or uses the wrong shader: " + path);
            return material;
        }

        private static Shader RequireShader(string name)
        {
            Shader shader = Shader.Find(name);
            if (shader == null) throw new InvalidOperationException("Probe shader not found: " + name);
            return shader;
        }

        private static Sprite LoadSource()
        {
            Sprite source = AssetDatabase.LoadAssetAtPath<Sprite>(TechnicalSpriteTools.SamplePath);
            if (source == null || !Mathf.Approximately(source.rect.width / source.pixelsPerUnit, 3f) ||
                !Mathf.Approximately(source.rect.height / source.pixelsPerUnit, 2f))
                throw new InvalidOperationException("Probe requires the existing 3 x 2 technical sprite.");
            return source;
        }

        /// <summary>Checks scene context without saving, opening or closing any scenes.</summary>
        public static void RequireSavedSceneSetup(SceneSetup[] setup)
        {
            if (setup == null || setup.Length == 0)
                throw new InvalidOperationException("Open a saved scene before creating the hybrid render probe.");
            foreach (SceneSetup entry in setup)
            {
                if (string.IsNullOrEmpty(entry.path))
                    throw new InvalidOperationException(
                        "Open a saved scene before creating the hybrid render probe. An untitled scene is open; no output was created.");
            }
        }

        private static void RequireEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use the hybrid render probe tools in Edit Mode.");
        }

        private static void RequireFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal) ||
                !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException("An existing Assets subfolder is required.", nameof(folder));
        }

        private static bool Occupied(string path) => File.Exists(path) || Directory.Exists(path) ||
            File.Exists(path + ".meta") || AssetDatabase.LoadMainAssetAtPath(path) != null || AssetImporter.GetAtPath(path) != null;
    }
}
