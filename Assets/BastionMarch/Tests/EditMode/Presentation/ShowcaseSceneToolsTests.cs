using System;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class ShowcaseSceneToolsTests
    {
        private string _folder;
        private SceneSetup[] _previous;
        private bool _fixtureOpened;
        private string Output => _folder + "/" + ShowcaseSceneTools.SceneFile;

        [SetUp]
        public void SetUp()
        {
            string name = "BMShowcaseTest_" + Guid.NewGuid().ToString("N");
            _folder = "Assets/" + name;
            Assert.That(AssetDatabase.CreateFolder("Assets", name), Is.Not.Empty);
        }

        [TearDown]
        public void TearDown()
        {
            if (_fixtureOpened)
            {
                if (_previous.Length > 0 && _previous.All(item => !string.IsNullOrEmpty(item.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(_previous);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                _fixtureOpened = false;
            }
            if (AssetDatabase.IsValidFolder(_folder))
                AssetDatabase.DeleteAsset(_folder);
        }

        private Scene FixtureHost()
        {
            _previous = EditorSceneManager.GetSceneManagerSetup();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty && !Application.isBatchMode)
                    throw new InvalidOperationException("Save any open scenes before running this fixture.");
            var host = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _fixtureOpened = true;
            Assert.That(EditorSceneManager.SaveScene(host, _folder + "/Host.unity"), Is.True);
            return host;
        }

        [Test]
        public void SavedShowcaseUsesASeparateCameraAndWiredRenderingReferences()
        {
            var active = SceneManager.GetActiveScene();
            bool wasDirty = active.isDirty;
            int count = SceneManager.sceneCount;
            ShowcaseSceneTools.ValidateSceneInFolder(ShowcaseSceneTools.Folder);
            var scene = EditorSceneManager.OpenPreviewScene(ShowcaseSceneTools.ScenePath);
            try
            {
                var roots = scene.GetRootGameObjects();
                var camera = roots.SelectMany(r => r.GetComponents<Camera>()).Single();
                var view = roots.SelectMany(r => r.GetComponents<BastionShowcase>()).Single();
                Assert.That(view.ViewCamera, Is.EqualTo(camera));
                Assert.That(camera.transform.position, Is.EqualTo(new Vector3(19.05f, 2.1f, -50f)));
                Assert.That(camera.orthographicSize, Is.EqualTo(12.57f).Within(.0001f));
                Assert.That(roots.SelectMany(r => r.GetComponents<Light>()).Single().shadows,
                    Is.EqualTo(LightShadows.None));
                Assert.That(view.transform.childCount, Is.Zero);
            }
            finally
            {
                if (scene.IsValid())
                    EditorSceneManager.ClosePreviewScene(scene);
            }
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(active));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
            Assert.That(active.isDirty, Is.EqualTo(wasDirty));
        }

        [Test]
        public void GeneratorPreservesTheHostBuildSettingsAndExistingOutput()
        {
            var host = FixtureHost();
            bool wasDirty = host.isDirty;
            int count = SceneManager.sceneCount;
            var build = EditorBuildSettings.scenes.Select(s => (s.path, s.enabled)).ToArray();
            Assert.That(ShowcaseSceneTools.EnsureSceneInFolder(_folder), Is.True);
            var data = File.ReadAllBytes(Output);
            var meta = File.ReadAllBytes(Output + ".meta");
            Assert.That(ShowcaseSceneTools.EnsureSceneInFolder(_folder), Is.False);
            Assert.That(File.ReadAllBytes(Output), Is.EqualTo(data));
            Assert.That(File.ReadAllBytes(Output + ".meta"), Is.EqualTo(meta));
            Assert.That(EditorBuildSettings.scenes.Select(s => (s.path, s.enabled)), Is.EqualTo(build));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(host));
            Assert.That(host.isDirty, Is.EqualTo(wasDirty));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
        }

        [Test]
        public void OccupiedOutputPathIsPreserved()
        {
            var guid = AssetDatabase.CreateFolder(_folder, ShowcaseSceneTools.SceneFile);
            Assert.That(guid, Is.Not.Empty);
            Assert.Throws<InvalidOperationException>(() => ShowcaseSceneTools.EnsureSceneInFolder(_folder));
            Assert.That(AssetDatabase.IsValidFolder(Output), Is.True);
            Assert.That(AssetDatabase.AssetPathToGUID(Output), Is.EqualTo(guid));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WrongRendererOrMissingShaderFailsWithoutRepairingTheScene(bool renderer)
        {
            FixtureHost();
            Assert.That(ShowcaseSceneTools.EnsureSceneInFolder(_folder), Is.True);
            var scene = EditorSceneManager.OpenScene(Output, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                if (renderer)
                {
                    var camera = roots.SelectMany(r => r.GetComponents<Camera>()).Single();
                    var data = new SerializedObject(camera.GetComponent("UniversalAdditionalCameraData"));
                    data.FindProperty("m_RendererIndex").intValue = -1;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                else
                {
                    var view = roots.SelectMany(r => r.GetComponents<BastionShowcase>()).Single();
                    var data = new SerializedObject(view);
                    data.FindProperty("_steelShader").objectReferenceValue = null;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorSceneManager.MarkSceneDirty(scene);
                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }

            var bytes = File.ReadAllBytes(Output);
            var error = Assert.Throws<InvalidOperationException>(() =>
                ShowcaseSceneTools.EnsureSceneInFolder(_folder));
            Assert.That(error.Message, Does.Contain(renderer ? "Forward" : "rendering references"));
            Assert.That(File.ReadAllBytes(Output), Is.EqualTo(bytes));
        }
    }
}
