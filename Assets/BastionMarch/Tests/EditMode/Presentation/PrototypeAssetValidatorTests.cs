using System.Reflection;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class PrototypeAssetValidatorTests
    {
        private GameObject _root;
        private Texture2D _texture;
        private Sprite _sprite;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            if (_sprite != null) Object.DestroyImmediate(_sprite);
            if (_texture != null) Object.DestroyImmediate(_texture);
        }

        [Test]
        public void ExistingPrototypeAssetsPassValidation()
        {
            Assert.That(PrototypeAssetValidator.ValidateBaseline(), Is.Empty);
        }

        [Test]
        public void MissingPrefabIsReported()
        {
            var issues = PrototypeAssetValidator.ValidatePrefab(null, typeof(ModuleView));
            Assert.That(issues, Does.Contain("Prefab root is missing."));
        }

        [Test]
        public void MissingViewComponentIsReported()
        {
            _root = new GameObject("Invalid prototype root");
            var issues = PrototypeAssetValidator.ValidatePrefab(_root, typeof(ModuleView));
            Assert.That(issues, Does.Contain("Required view component is missing from the root."));
        }

        [Test]
        public void CorrectlyConfiguredModulePassesValidation()
        {
            CreateModuleView();
            Assert.That(PrototypeAssetValidator.ValidatePrefab(_root, typeof(ModuleView)), Is.Empty);
        }

        [Test]
        public void MissingRendererBindingIsReportedWithoutRepairingIt()
        {
            ModuleView view = CreateModuleView();
            SetReference(view, "_bodyRenderer", null);
            var issues = PrototypeAssetValidator.ValidatePrefab(_root, typeof(ModuleView));
            Assert.That(issues, Does.Contain("_bodyRenderer must reference the root SpriteRenderer."));
            Assert.That(new SerializedObject(view).FindProperty("_bodyRenderer").objectReferenceValue, Is.Null);
        }

        [Test]
        public void MissingSpriteIsReported()
        {
            CreateModuleView();
            _root.GetComponent<SpriteRenderer>().sprite = null;
            var issues = PrototypeAssetValidator.ValidatePrefab(_root, typeof(ModuleView));
            Assert.That(issues, Does.Contain("SpriteRenderer sprite is missing."));
        }

        [Test]
        public void MissingColliderBindingIsReported()
        {
            ModuleView view = CreateModuleView();
            SetReference(view, "_hitCollider", null);
            var issues = PrototypeAssetValidator.ValidatePrefab(_root, typeof(ModuleView));
            Assert.That(issues, Does.Contain("_hitCollider must reference the root BoxCollider2D."));
            Assert.That(new SerializedObject(view).FindProperty("_hitCollider").objectReferenceValue, Is.Null);
        }

        private ModuleView CreateModuleView()
        {
            _root = new GameObject("Prototype validator test");
            ModuleView view = _root.AddComponent<ModuleView>();
            SpriteRenderer renderer = _root.GetComponent<SpriteRenderer>();
            _texture = new Texture2D(2, 2);
            _sprite = Sprite.Create(_texture, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
            renderer.sprite = _sprite;
            SetReference(view, "_bodyRenderer", renderer);
            SetReference(view, "_hitCollider", _root.GetComponent<BoxCollider2D>());
            return view;
        }

        private static void SetReference(Component view, string propertyName, Object value)
        {
            // Deliberately bypass OnValidate, which repairs missing references
            // when SerializedObject.ApplyModifiedPropertiesWithoutUndo is used.
            // This simulates malformed serialized data for the read-only validator.
            FieldInfo field = view.GetType().GetField(
                propertyName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(view, value);

            var serialized = new SerializedObject(view);
            SerializedProperty property = serialized.FindProperty(propertyName);
            Assert.That(property, Is.Not.Null);
            Assert.That(property.objectReferenceValue, Is.EqualTo(value),
                propertyName + " must hold the intended test value before validation.");
        }
    }
}
