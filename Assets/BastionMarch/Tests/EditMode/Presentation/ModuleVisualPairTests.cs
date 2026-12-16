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
    public sealed class ModuleVisualPairTests
    {
        private const string Id = "ventilation.standard";
        private string _folder;
        private Sprite _sample;
        private string ProfilePath => _folder + "/" + ModuleVisualPairTools.ProfileName(Id);
        private string PrefabPath => _folder + "/" + ModuleVisualPairTools.PrefabName(Id);

        [SetUp]
        public void SetUp()
        {
            string name = "__BMVisualPairTest_" + Guid.NewGuid().ToString("N");
            _folder = "Assets/" + name;
            Assert.That(AssetDatabase.CreateFolder("Assets", name), Is.Not.Empty);
            _sample = AssetDatabase.LoadAssetAtPath<Sprite>(TechnicalSpriteTools.SamplePath);
            Assert.That(_sample, Is.Not.Null);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_folder) && AssetDatabase.IsValidFolder(_folder))
                AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void CreatesPersistedProfileAndPopulatedPrefabWithoutChangingSources()
        {
            string template = LayeredModuleTemplateTools.TemplatePath;
            string catalog = TechnicalVisualProfileTools.SampleFolder + "/" + TechnicalVisualProfileTools.CatalogFileName;
            byte[] templateBefore = File.ReadAllBytes(template);
            byte[] catalogBefore = File.ReadAllBytes(catalog);
            Assert.That(ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample), Is.True);
            AssetDatabase.ImportAsset(ProfilePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            ModuleVisualPairTools.ValidatePair(_folder, _folder, Id, _sample);
            var profile = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(ProfilePath);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(profile.DefinitionId, Is.EqualTo(Id));
            Assert.That(profile.Body, Is.EqualTo(_sample));
            Assert.That(root.GetComponent<ModuleVisualLayers>().Body.sprite, Is.EqualTo(_sample));
            Assert.That(root.GetComponent<ModuleVisualLayers>().Fallback.enabled, Is.False);
            Assert.That(PrefabUtility.GetPrefabAssetType(root), Is.EqualTo(PrefabAssetType.Regular));
            Assert.That(AssetDatabase.GetDependencies(PrefabPath), Does.Contain(TechnicalSpriteTools.SamplePath));
            Assert.That(File.ReadAllBytes(template), Is.EqualTo(templateBefore));
            Assert.That(File.ReadAllBytes(catalog), Is.EqualTo(catalogBefore));
        }

        [Test]
        public void RepeatedGenerationPreservesFilesMetadataAndGuids()
        {
            Assert.That(ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample), Is.True);
            string[] paths = { ProfilePath, PrefabPath, ProfilePath + ".meta", PrefabPath + ".meta" };
            var before = Array.ConvertAll(paths, File.ReadAllBytes);
            string profileGuid = AssetDatabase.AssetPathToGUID(ProfilePath);
            string prefabGuid = AssetDatabase.AssetPathToGUID(PrefabPath);
            Assert.That(ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample), Is.False);
            for (int i = 0; i < paths.Length; i++)
                Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(before[i]), paths[i]);
            Assert.That(AssetDatabase.AssetPathToGUID(ProfilePath), Is.EqualTo(profileGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(PrefabPath), Is.EqualTo(prefabGuid));
        }

        [Test]
        public void OptionalLayersArePersistedAndEnabled()
        {
            Assert.That(ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample, _sample, _sample), Is.True);
            ModuleVisualPairTools.ValidatePair(_folder, _folder, Id, _sample, _sample, _sample);
            var layers = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<ModuleVisualLayers>();
            Assert.That(layers.Equipment.enabled, Is.True);
            Assert.That(layers.Foreground.enabled, Is.True);
            Assert.That(layers.Equipment.sprite, Is.EqualTo(_sample));
            Assert.That(layers.Foreground.sprite, Is.EqualTo(_sample));
        }

        [Test]
        public void DifferentInputDoesNotReplaceExistingPair()
        {
            Assert.That(ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample), Is.True);
            byte[] profile = File.ReadAllBytes(ProfilePath);
            byte[] prefab = File.ReadAllBytes(PrefabPath);
            Assert.Throws<InvalidOperationException>(() =>
                ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample, _sample));
            Assert.That(File.ReadAllBytes(ProfilePath), Is.EqualTo(profile));
            Assert.That(File.ReadAllBytes(PrefabPath), Is.EqualTo(prefab));
        }

        [Test]
        public void PartialPairIsPreserved()
        {
            Assert.That(ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample), Is.True);
            Assert.That(AssetDatabase.DeleteAsset(PrefabPath), Is.True);
            byte[] profile = File.ReadAllBytes(ProfilePath);
            Assert.Throws<InvalidOperationException>(() =>
                ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample));
            Assert.That(File.ReadAllBytes(ProfilePath), Is.EqualTo(profile));
            Assert.That(File.Exists(PrefabPath), Is.False);
        }

        [Test]
        public void InvalidInputCreatesNoOutput()
        {
            Assert.Throws<ArgumentException>(() =>
                ModuleVisualPairTools.EnsurePair(_folder, _folder, "unknown.module", _sample));
            Assert.Throws<ArgumentException>(() =>
                ModuleVisualPairTools.EnsurePair(_folder, _folder, "../escape", _sample));
            Assert.Throws<ArgumentException>(() =>
                ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, null));
            var texture = new Texture2D(8, 8);
            var transient = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f);
            try
            {
                Assert.Throws<ArgumentException>(() =>
                    ModuleVisualPairTools.EnsurePair(_folder, _folder, Id, _sample, transient));
            }
            finally
            {
                Object.DestroyImmediate(transient);
                Object.DestroyImmediate(texture);
            }
            Assert.That(Directory.GetFiles(_folder), Is.Empty);
        }

        [Test]
        public void DuplicateProfileUnderDifferentFilenameIsNotOverwritten()
        {
            const string otherId = "machine-room.small";
            string existing = _folder + "/Existing.asset";
            string source = TechnicalVisualProfileTools.SampleFolder + "/" + TechnicalVisualProfileTools.ProfileFileName;
            Assert.That(AssetDatabase.CopyAsset(source, existing), Is.True);
            byte[] before = File.ReadAllBytes(existing);
            Assert.Throws<InvalidOperationException>(() =>
                ModuleVisualPairTools.EnsurePair(_folder, _folder, otherId, _sample));
            Assert.That(File.ReadAllBytes(existing), Is.EqualTo(before));
            Assert.That(File.Exists(_folder + "/" + ModuleVisualPairTools.ProfileName(otherId)), Is.False);
            Assert.That(File.Exists(_folder + "/" + ModuleVisualPairTools.PrefabName(otherId)), Is.False);
        }
    }
}
