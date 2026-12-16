using System;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class HybridRenderProbeToolsTests
    {
        private string _folder;
        private SceneSetup[] _previousSetup;
        private bool _hostOpened;
        private static readonly string[] Files = { HybridRenderProbeTools.SceneFile, HybridRenderProbeTools.LitFile,
            HybridRenderProbeTools.UnlitFile, HybridRenderProbeTools.SpriteFile };

        [SetUp]
        public void SetUp()
        {
            string name = "BMHybridProbeTest_" + Guid.NewGuid().ToString("N");
            _folder = "Assets/" + name;
            Assert.That(AssetDatabase.CreateFolder("Assets", name), Is.Not.Empty);
        }

        [TearDown]
        public void TearDown()
        {
            // Close the fixture scene before deleting its asset. The Test Runner
            // normally supplies an unnamed, disposable scene, not the user's scene.
            if (_hostOpened)
            {
                if (_previousSetup != null && _previousSetup.Length > 0 &&
                    _previousSetup.All(entry => !string.IsNullOrEmpty(entry.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(_previousSetup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                _hostOpened = false;
            }
            if (AssetDatabase.IsValidFolder(_folder)) AssetDatabase.DeleteAsset(_folder);
        }

        private void OpenFixtureHost(bool save)
        {
            _previousSetup = EditorSceneManager.GetSceneManagerSetup();
            // EditMode scene-based tests own their temporary scene context.
            // Never save the pre-existing scene or rely on what was open in the UI.
            Scene host = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _hostOpened = true;
            Assert.That(host.IsValid() && host.isLoaded, Is.True);
            if (save)
            {
                string path = _folder + "/FixtureHost.unity";
                Assert.That(EditorSceneManager.SaveScene(host, path), Is.True);
                Assert.That(host.path, Is.EqualTo(path));
            }
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(host));
        }

        [Test]
        public void UntitledSceneSetupIsRejectedWithoutChangingEditorContext()
        {
            OpenFixtureHost(save: false);
            Scene active = SceneManager.GetActiveScene();
            int count = SceneManager.sceneCount;
            bool dirty = active.isDirty;
            var saved = new SceneSetup { path = PrototypeSceneValidator.ScenePath, isLoaded = true, isActive = true };
            var untitled = new SceneSetup { path = string.Empty, isLoaded = true, isActive = false };
            Assert.DoesNotThrow(() => HybridRenderProbeTools.RequireSavedSceneSetup(new[] { saved }));
            var error = Assert.Throws<InvalidOperationException>(() =>
                HybridRenderProbeTools.RequireSavedSceneSetup(new[] { saved, untitled }));
            Assert.That(error.Message, Does.Contain("untitled scene"));
            Assert.Throws<InvalidOperationException>(() =>
                HybridRenderProbeTools.RequireSavedSceneSetup(Array.Empty<SceneSetup>()));
            // Exercise the real generator, not only its pure precondition.
            Assert.That(active.path, Is.Empty);
            var actualError = Assert.Throws<InvalidOperationException>(() =>
                HybridRenderProbeTools.EnsureProbeInFolder(_folder));
            Assert.That(actualError.Message, Does.Contain("Open a saved scene"));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(active));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
            Assert.That(active.isDirty, Is.EqualTo(dirty));
            foreach (string file in Files) Assert.That(File.Exists(_folder + "/" + file), Is.False);
        }

        [Test]
        public void CreatesPersistedProbeWithoutChangingActiveSceneOrBuildSettings()
        {
            OpenFixtureHost(save: true);
            Scene active = SceneManager.GetActiveScene();
            int sceneCount = SceneManager.sceneCount;
            bool dirty = active.isDirty;
            GameObject[] originalRoots = active.GetRootGameObjects();
            string[] build = EditorBuildSettings.scenes.Select(s => s.path + ":" + s.enabled).ToArray();
            Assert.That(HybridRenderProbeTools.EnsureProbeInFolder(_folder), Is.True);
            foreach (string file in Files)
                Assert.That(AssetDatabase.AssetPathToGUID(_folder + "/" + file), Is.Not.Empty, file);
            HybridRenderProbeTools.ValidateProbeInFolder(_folder);
            string[] dependencies = AssetDatabase.GetDependencies(_folder + "/" + HybridRenderProbeTools.SceneFile);
            foreach (string file in Files.Skip(1)) Assert.That(dependencies, Does.Contain(_folder + "/" + file));
            Assert.That(dependencies, Does.Contain(TechnicalSpriteTools.SamplePath));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(active));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCount));
            Assert.That(active.isDirty, Is.EqualTo(dirty));
            Assert.That(active.GetRootGameObjects(), Is.EqualTo(originalRoots));
            Assert.That(EditorBuildSettings.scenes.Select(s => s.path + ":" + s.enabled), Is.EqualTo(build));
        }

        [Test]
        public void CommittedProbeUsesForwardAndSoftShadowsWithoutChangingFiles()
        {
            string path = HybridRenderProbeTools.Folder + "/" + HybridRenderProbeTools.SceneFile;
            byte[] sceneBytes = File.ReadAllBytes(path);
            byte[] pipelineBytes = File.ReadAllBytes("Assets/Settings/UniversalRP.asset");
            HybridRenderProbeTools.ValidateProbeInFolder(HybridRenderProbeTools.Folder);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(sceneBytes));
            Assert.That(File.ReadAllBytes("Assets/Settings/UniversalRP.asset"), Is.EqualTo(pipelineBytes));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ValidatorRejectsWrongRendererOrShadowsWithoutRepair(bool wrongRenderer)
        {
            OpenFixtureHost(save: true);
            Assert.That(HybridRenderProbeTools.EnsureProbeInFolder(_folder), Is.True);
            string path = _folder + "/" + HybridRenderProbeTools.SceneFile;
            Scene probe = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (wrongRenderer)
                {
                    var camera = probe.GetRootGameObjects().Single(root => root.name == "ProbeCamera");
                    var data = camera.GetComponent("UniversalAdditionalCameraData");
                    Assert.That(data, Is.Not.Null);
                    var serialized = new SerializedObject(data);
                    var index = serialized.FindProperty("m_RendererIndex");
                    Assert.That(index, Is.Not.Null);
                    index.intValue = -1; // Explicitly use the default Renderer2D instead.
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                else
                {
                    var light = probe.GetRootGameObjects().Single(root => root.name == "DirectionalLight").GetComponent<Light>();
                    light.shadows = LightShadows.None;
                }
                EditorSceneManager.MarkSceneDirty(probe);
                Assert.That(EditorSceneManager.SaveScene(probe), Is.True);
            }
            finally
            {
                EditorSceneManager.CloseScene(probe, true);
            }
            byte[] bytes = File.ReadAllBytes(path);
            var error = Assert.Throws<InvalidOperationException>(() => HybridRenderProbeTools.ValidateProbeInFolder(_folder));
            Assert.That(error.Message, Does.Contain(wrongRenderer ? "RendererForward" : "Soft Shadows"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        }

        [Test]
        public void RepeatPreservesOutputBytesAndGuids()
        {
            OpenFixtureHost(save: true);
            Assert.That(HybridRenderProbeTools.EnsureProbeInFolder(_folder), Is.True);
            string[] paths = Files.Select(f => _folder + "/" + f).ToArray();
            byte[][] bytes = paths.Select(File.ReadAllBytes).ToArray();
            byte[][] metas = paths.Select(p => File.ReadAllBytes(p + ".meta")).ToArray();
            string[] guids = paths.Select(p => AssetDatabase.AssetPathToGUID(p)).ToArray();
            Assert.That(HybridRenderProbeTools.EnsureProbeInFolder(_folder), Is.False);
            for (int i = 0; i < paths.Length; i++)
            {
                Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(bytes[i]));
                Assert.That(File.ReadAllBytes(paths[i] + ".meta"), Is.EqualTo(metas[i]));
                Assert.That(AssetDatabase.AssetPathToGUID(paths[i]), Is.EqualTo(guids[i]));
            }
        }

        [Test]
        public void IncompleteOutputIsNotRepairedOrOverwritten()
        {
            OpenFixtureHost(save: true);
            Assert.That(HybridRenderProbeTools.EnsureProbeInFolder(_folder), Is.True);
            string missing = _folder + "/" + HybridRenderProbeTools.SceneFile;
            string retained = _folder + "/" + HybridRenderProbeTools.LitFile;
            Assert.That(AssetDatabase.DeleteAsset(missing), Is.True);
            byte[] bytes = File.ReadAllBytes(retained);
            Assert.Throws<InvalidOperationException>(() => HybridRenderProbeTools.EnsureProbeInFolder(_folder));
            Assert.That(File.Exists(missing), Is.False);
            Assert.That(File.ReadAllBytes(retained), Is.EqualTo(bytes));
        }

        [Test]
        public void ValidatorRejectsWrongMaterialWithoutRepair()
        {
            OpenFixtureHost(save: true);
            Assert.That(HybridRenderProbeTools.EnsureProbeInFolder(_folder), Is.True);
            var material = AssetDatabase.LoadAssetAtPath<Material>(_folder + "/" + HybridRenderProbeTools.LitFile);
            var other = AssetDatabase.LoadAssetAtPath<Material>(_folder + "/" + HybridRenderProbeTools.UnlitFile);
            material.shader = other.shader;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            Assert.Throws<InvalidOperationException>(() => HybridRenderProbeTools.ValidateProbeInFolder(_folder));
            Assert.That(material.shader, Is.EqualTo(other.shader));
        }
    }
}
