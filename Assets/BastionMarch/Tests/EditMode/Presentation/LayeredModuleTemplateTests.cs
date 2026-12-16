using System;
using System.IO;
using BastionMarch.Presentation.EditorTools;
using BastionMarch.Presentation.Visuals;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class LayeredModuleTemplateTests
    {
        private string _folder;
        private string TemplatePath => _folder + "/" + LayeredModuleTemplateTools.TemplateFileName;

        [SetUp]
        public void SetUp()
        {
            string name = "BM_LayeredTemplateTest_" + Guid.NewGuid().ToString("N");
            _folder = "Assets/" + name;
            Assert.That(AssetDatabase.CreateFolder("Assets", name), Is.Not.Empty);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_folder) && AssetDatabase.IsValidFolder(_folder))
                AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void CreatesSeparatePersistentTemplateWithoutChangingOriginal()
        {
            string source = LayeredModuleTemplateTools.SourcePath;
            byte[] original = File.ReadAllBytes(source);
            byte[] originalMeta = File.ReadAllBytes(source + ".meta");
            Assert.That(LayeredModuleTemplateTools.EnsureTemplateInFolder(_folder), Is.True);
            AssetDatabase.ImportAsset(TemplatePath, ImportAssetOptions.ForceSynchronousImport);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(PrefabUtility.GetPrefabAssetType(prefab), Is.EqualTo(PrefabAssetType.Regular));
            LayeredModuleTemplateTools.ValidateTemplate(prefab);
            Assert.That(prefab.GetComponent<ModuleVisualLayers>().HasValidBindings, Is.True);
            Assert.That(File.ReadAllBytes(source), Is.EqualTo(original));
            Assert.That(File.ReadAllBytes(source + ".meta"), Is.EqualTo(originalMeta));
            Assert.That(AssetDatabase.AssetPathToGUID(TemplatePath), Is.Not.EqualTo(AssetDatabase.AssetPathToGUID(source)));
        }

        [Test]
        public void RepeatedCreationPreservesFileAndGuid()
        {
            Assert.That(LayeredModuleTemplateTools.EnsureTemplateInFolder(_folder), Is.True);
            byte[] content = File.ReadAllBytes(TemplatePath);
            byte[] meta = File.ReadAllBytes(TemplatePath + ".meta");
            string guid = AssetDatabase.AssetPathToGUID(TemplatePath);
            Assert.That(LayeredModuleTemplateTools.EnsureTemplateInFolder(_folder), Is.False);
            Assert.That(File.ReadAllBytes(TemplatePath), Is.EqualTo(content));
            Assert.That(File.ReadAllBytes(TemplatePath + ".meta"), Is.EqualTo(meta));
            Assert.That(AssetDatabase.AssetPathToGUID(TemplatePath), Is.EqualTo(guid));
        }

        [Test]
        public void OccupiedInvalidPrefabIsNotOverwritten()
        {
            var wrong = new GameObject("WrongTemplate");
            try
            {
                PrefabUtility.SaveAsPrefabAsset(wrong, TemplatePath, out bool success);
                Assert.That(success, Is.True);
            }
            finally { Object.DestroyImmediate(wrong); }
            byte[] content = File.ReadAllBytes(TemplatePath);
            byte[] meta = File.ReadAllBytes(TemplatePath + ".meta");
            Assert.Throws<InvalidOperationException>(() => LayeredModuleTemplateTools.EnsureTemplateInFolder(_folder));
            Assert.That(File.ReadAllBytes(TemplatePath), Is.EqualTo(content));
            Assert.That(File.ReadAllBytes(TemplatePath + ".meta"), Is.EqualTo(meta));
        }

        [TestCase(2.84f, 1.84f)]
        [TestCase(5.84f, 3.84f)]
        public void CanvasFitsExistingRootScaleWithoutChangingHitArea(float width, float height)
        {
            GameObject root = OpenTemplate();
            try
            {
                var layers = root.GetComponent<ModuleVisualLayers>();
                var hit = root.GetComponent<BoxCollider2D>();
                root.transform.localScale = new Vector3(width, height, 1f);
                Assert.That(layers.TryShowProfile(LoadSampleProfile()), Is.True);
                Assert.That(layers.Fallback.enabled, Is.False);
                Assert.That(layers.Body.enabled, Is.True);
                Assert.That(layers.Equipment.enabled, Is.False);
                Assert.That(layers.Foreground.enabled, Is.False);
                var size = layers.Body.sprite.rect.size / layers.Body.sprite.pixelsPerUnit;
                var fitted = layers.Body.transform.TransformVector(new Vector3(size.x, size.y, 0f));
                Assert.That(fitted.x, Is.EqualTo(width).Within(0.0001f));
                Assert.That(fitted.y, Is.EqualTo(height).Within(0.0001f));
                Assert.That(root.transform.localScale, Is.EqualTo(new Vector3(width, height, 1f)));
                Assert.That(hit.size, Is.EqualTo(Vector2.one));
                Assert.That(hit.offset, Is.EqualTo(Vector2.zero));
                Assert.That(hit.enabled, Is.True);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [Test]
        public void MissingProfileRestoresFallbackAndClearsLayers()
        {
            GameObject root = OpenTemplate();
            try
            {
                var layers = root.GetComponent<ModuleVisualLayers>();
                Assert.That(layers.TryShowProfile(LoadSampleProfile()), Is.True);
                Assert.That(layers.TryShowProfile(null), Is.False);
                Assert.That(layers.Fallback.enabled, Is.True);
                foreach (var renderer in new[] { layers.Body, layers.Equipment, layers.Foreground })
                {
                    Assert.That(renderer.enabled, Is.False);
                    Assert.That(renderer.sprite, Is.Null);
                    Assert.That(renderer.transform.localScale, Is.EqualTo(Vector3.one));
                }
                LayeredModuleTemplateTools.ValidateTemplate(root);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [Test]
        public void OptionalLayersUseCanvasIncludingOffCenterPivotAndAreClearedOnReplacement()
        {
            GameObject root = OpenTemplate();
            var texture = new Texture2D(8, 4);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 8, 4), new Vector2(0f, 0f), 4f);
            var profile = ScriptableObject.CreateInstance<ModuleVisualProfile>();
            try
            {
                var sample = LoadSampleProfile();
                var data = new SerializedObject(profile);
                data.FindProperty("_definitionId").stringValue = sample.DefinitionId;
                data.FindProperty("_body").objectReferenceValue = sample.Body;
                data.FindProperty("_equipment").objectReferenceValue = sprite;
                data.FindProperty("_foreground").objectReferenceValue = sprite;
                data.ApplyModifiedPropertiesWithoutUndo();
                var layers = root.GetComponent<ModuleVisualLayers>();
                Assert.That(layers.TryShowProfile(profile), Is.True);
                foreach (var renderer in new[] { layers.Equipment, layers.Foreground })
                {
                    Assert.That(renderer.enabled, Is.True);
                    Assert.That(renderer.transform.localPosition, Is.EqualTo(new Vector3(-0.5f, -0.5f, 0f)));
                    Assert.That(renderer.transform.localScale, Is.EqualTo(new Vector3(0.5f, 1f, 1f)));
                }
                Assert.That(layers.TryShowProfile(sample), Is.True);
                Assert.That(layers.Equipment.sprite, Is.Null);
                Assert.That(layers.Foreground.sprite, Is.Null);
                Assert.That(layers.Equipment.enabled, Is.False);
                Assert.That(layers.Foreground.enabled, Is.False);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }

        private GameObject OpenTemplate()
        {
            Assert.That(LayeredModuleTemplateTools.EnsureTemplateInFolder(_folder), Is.True);
            return PrefabUtility.LoadPrefabContents(TemplatePath);
        }

        private static ModuleVisualProfile LoadSampleProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(
                TechnicalVisualProfileTools.SampleFolder + "/" + TechnicalVisualProfileTools.ProfileFileName);
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.IsValid, Is.True);
            return profile;
        }
    }
}
