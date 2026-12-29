using System;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.EditorTools;
using BastionMarch.Presentation.Prototype;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class TechnicalBattleSceneToolsTests
    {
        private string _folder;
        private SceneSetup[] _previous;
        private bool _hostOpened;
        private Scene _preview;

        [SetUp]
        public void SetUp()
        {
            string name = "BMTechnicalBattleTest_" + Guid.NewGuid().ToString("N");
            _folder = "Assets/" + name;
            Assert.That(AssetDatabase.CreateFolder("Assets", name), Is.Not.Empty);
        }

        [TearDown]
        public void TearDown()
        {
            if (_preview.IsValid())
                EditorSceneManager.ClosePreviewScene(_preview);
            if (_hostOpened)
            {
                if (_previous != null && _previous.Length > 0 && _previous.All(item => !string.IsNullOrEmpty(item.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(_previous);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                _hostOpened = false;
            }
            if (AssetDatabase.IsValidFolder(_folder))
                AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void GeneratorPersistsSeparateWiredSceneAndDoesNotOverwriteItOrChangeBuildSettings()
        {
            Scene host = OpenHost(save: true);
            int count = SceneManager.sceneCount;
            bool dirty = host.isDirty;
            var buildScenes = EditorBuildSettings.scenes.Select(scene => scene.path + ":" + scene.enabled).ToArray();
            string path = _folder + "/" + TechnicalBattleSceneTools.SceneFile;

            Assert.That(TechnicalBattleSceneTools.EnsureSceneInFolder(_folder), Is.True);
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(path), Is.Not.Null);
            var contents = File.ReadAllBytes(path);
            Assert.That(TechnicalBattleSceneTools.EnsureSceneInFolder(_folder), Is.False);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(contents));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(host));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
            Assert.That(host.isDirty, Is.EqualTo(dirty));
            Assert.That(EditorBuildSettings.scenes.Select(scene => scene.path + ":" + scene.enabled), Is.EqualTo(buildScenes));

            AssertSceneWiring(path);
        }

        [Test]
        public void SavedTechnicalBattleOpensWithBothPanesAndDeliveryRangeEnabled()
        {
            string path = TechnicalBattleSceneTools.Folder + "/" + TechnicalBattleSceneTools.SceneFile;
            var bootstrap = AssertSceneWiring(path);
            var settings = new SerializedObject(bootstrap);
            Assert.That(settings.FindProperty("_demoWeapons").boolValue, Is.True);
            Assert.That(settings.FindProperty("_demoDelivery").boolValue, Is.True);
            var view = new SerializedObject(Reference(bootstrap, "_sceneView"));
            Assert.That(view.FindProperty("_splitView").boolValue, Is.True);
        }

        private TechnicalBattleBootstrap AssertSceneWiring(string path)
        {
            _preview = EditorSceneManager.OpenPreviewScene(path);
            var roots = _preview.GetRootGameObjects();
            T Single<T>() where T : Component => roots.SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();
            var bootstrap = Single<TechnicalBattleBootstrap>();
            var sceneView = Single<TechnicalBattleSceneView>();
            var own = Single<BastionView>();
            var layout = Single<BastionGridLayout>();
            var grid = Single<BastionGridView>();
            var roster = Single<OwnedExternalParticipantRosterView>();
            var camera = Single<Camera>();

            Assert.That(Reference(bootstrap, "_sceneView"), Is.EqualTo(sceneView));
            Assert.That(Reference(sceneView, "_ownView"), Is.EqualTo(own));
            Assert.That(Reference(sceneView, "_ownLayout"), Is.EqualTo(layout));
            Assert.That(Reference(sceneView, "_externalView"), Is.EqualTo(roster));
            Assert.That(Reference(sceneView, "_externalLightSprite"), Is.TypeOf<Sprite>());
            Assert.That(Reference(sceneView, "_battleCamera"), Is.EqualTo(camera));
            var intel = (Transform)Reference(sceneView, "_intelRoot");
            Assert.That(intel.parent, Is.EqualTo(sceneView.transform));
            Assert.That(intel.childCount, Is.Zero);
            Assert.That(own.transform.parent, Is.EqualTo(sceneView.transform));
            Assert.That(roster.transform.parent, Is.EqualTo(sceneView.transform));
            Assert.That(Reference(own, "_gridView"), Is.EqualTo(grid));
            Assert.That(Reference(own, "_layout"), Is.EqualTo(layout));
            Assert.That(Reference(grid, "_layout"), Is.EqualTo(layout));
            Assert.That(new SerializedObject(grid).FindProperty("_renderPrototypeGridOnStart").boolValue, Is.False);
            Assert.That(Reference(own, "_moduleViewPrefab"), Is.TypeOf<ModuleView>());
            Assert.That(Reference(own, "_layeredModuleViewPrefab"), Is.TypeOf<ModuleView>());
            Assert.That(Reference(own, "_moduleVisualCatalog"), Is.Not.Null);
            Assert.That(Reference(own, "_passageViewPrefab"), Is.TypeOf<PassageView>());
            Assert.That(Reference(own, "_brigadeViewPrefab"), Is.TypeOf<BrigadeView>());
            foreach (string field in new[] { "_moduleContainer", "_passageContainer", "_brigadeContainer" })
            {
                var container = (Transform)Reference(own, field);
                Assert.That(container.parent, Is.EqualTo(own.transform));
                Assert.That(container.childCount, Is.Zero);
            }
            Assert.That(camera.orthographic, Is.True);
            Assert.That(sceneView.State, Is.Null);
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<BastionPrototypeBootstrap>(true)), Is.Empty);
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<BastionPresenter>(true)), Is.Empty);
            return bootstrap;
        }

        [Test]
        public void UntitledHostIsRejectedWithoutCreatingSceneOrChangingContext()
        {
            Scene host = OpenHost(save: false);
            int count = SceneManager.sceneCount;
            bool dirty = host.isDirty;
            Assert.Throws<InvalidOperationException>(() => TechnicalBattleSceneTools.EnsureSceneInFolder(_folder));
            Assert.That(File.Exists(_folder + "/" + TechnicalBattleSceneTools.SceneFile), Is.False);
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(host));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
            Assert.That(host.isDirty, Is.EqualTo(dirty));
        }

        private Scene OpenHost(bool save)
        {
            _previous = EditorSceneManager.GetSceneManagerSetup();
            Scene host = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _hostOpened = true;
            if (save)
                Assert.That(EditorSceneManager.SaveScene(host, _folder + "/FixtureHost.unity"), Is.True);
            return host;
        }

        private static Object Reference(Component owner, string field) =>
            new SerializedObject(owner).FindProperty(field).objectReferenceValue;
    }
}
