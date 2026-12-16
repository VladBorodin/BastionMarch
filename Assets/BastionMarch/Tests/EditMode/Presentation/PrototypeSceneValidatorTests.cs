using System.Linq;
using System.Reflection;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.EditorTools;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class PrototypeSceneValidatorTests
    {
        private Scene _preview;

        [TearDown]
        public void TearDown()
        {
            if (_preview.IsValid())
                EditorSceneManager.ClosePreviewScene(_preview);
        }

        [Test]
        public void ExistingPrototypeScenePassesWithoutChangingActiveScene()
        {
            Scene active = SceneManager.GetActiveScene();
            int count = SceneManager.sceneCount;
            Assert.That(PrototypeSceneValidator.ValidateBaseline(), Is.Empty);
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(active));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
        }

        [Test]
        public void InvalidSceneIsReported()
        {
            Assert.That(PrototypeSceneValidator.ValidateScene(default),
                Does.Contain("Scene must be valid and loaded."));
        }

        [Test]
        public void MissingPrefabBindingIsReportedWithoutRepair()
        {
            var view = OpenAndFind<BastionView>();
            SetField(view, "_moduleViewPrefab", null);
            Assert.That(PrototypeSceneValidator.ValidateScene(_preview),
                Does.Contain("BastionView._moduleViewPrefab must reference the expected object."));
            Assert.That(ReadField(view, "_moduleViewPrefab"), Is.Null);
        }

        [TestCase("_layeredModuleViewPrefab")]
        [TestCase("_moduleVisualCatalog")]
        public void MissingVisualIntegrationBindingIsReported(string field)
        {
            var view = OpenAndFind<BastionView>();
            SetField(view, field, null);
            Assert.That(PrototypeSceneValidator.ValidateScene(_preview),
                Does.Contain("BastionView." + field + " must reference the expected object."));
            Assert.That(ReadField(view, field), Is.Null);
        }

        [Test]
        public void SharedContainersAreReported()
        {
            var view = OpenAndFind<BastionView>();
            SetField(view, "_brigadeContainer", ReadField(view, "_moduleContainer"));
            Assert.That(PrototypeSceneValidator.ValidateScene(_preview),
                Does.Contain("BastionView containers must be distinct."));
        }

        [Test]
        public void MissingPresenterBindingIsReported()
        {
            var presenter = OpenAndFind<BastionPresenter>();
            SetField(presenter, "_view", null);
            Assert.That(PrototypeSceneValidator.ValidateScene(_preview),
                Does.Contain("BastionPresenter._view must reference the expected object."));
        }

        [Test]
        public void WrongRouteSortingOrderIsReported()
        {
            var route = OpenAndFind<RouteView>();
            SetField(route, "_sortingOrder", 0);
            Assert.That(PrototypeSceneValidator.ValidateScene(_preview),
                Does.Contain("RouteView._sortingOrder must be 25."));
        }

        [Test]
        public void WrongPrototypeCellSizeIsReported()
        {
            var layout = OpenAndFind<BastionGridLayout>();
            SetField(layout, "_cellWidth", 4f);
            Assert.That(PrototypeSceneValidator.ValidateScene(_preview),
                Does.Contain("Prototype grid layout must be on BastionView with 3 x 2 cells and zero origin."));
        }

        private T OpenAndFind<T>() where T : Component
        {
            _preview = EditorSceneManager.OpenPreviewScene(PrototypeSceneValidator.ScenePath);
            return _preview.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();
        }

        private static FieldInfo FindField(Component owner, string name)
        {
            var field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            return field;
        }

        private static object ReadField(Component owner, string name) => FindField(owner, name).GetValue(owner);

        private static void SetField(Component owner, string name, object value)
        {
            // Deliberately avoid OnValidate and automatic repair of test fixtures.
            FindField(owner, name).SetValue(owner, value);
            Assert.That(ReadField(owner, name), Is.EqualTo(value));
        }
    }
}
