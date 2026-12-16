using System;
using System.IO;
using BastionMarch.Presentation.EditorTools;
using BastionMarch.Presentation.Visuals;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class TechnicalVisualProfileToolsTests
    {
        private string _folder;
        private string ProfilePath => _folder + "/" + TechnicalVisualProfileTools.ProfileFileName;
        private string CatalogPath => _folder + "/" + TechnicalVisualProfileTools.CatalogFileName;

        [SetUp]
        public void SetUp()
        {
            string name = "BM_VisualProfileTest_" + Guid.NewGuid().ToString("N");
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
        public void CreatesPersistentAssetsWithCorrectDependenciesAfterReimport()
        {
            Assert.That(TechnicalVisualProfileTools.EnsureSampleInFolder(_folder), Is.True);
            Assert.That(File.Exists(ProfilePath), Is.True);
            Assert.That(File.Exists(CatalogPath), Is.True);
            AssetDatabase.ImportAsset(ProfilePath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(CatalogPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var profile = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(ProfilePath);
            var catalog = AssetDatabase.LoadAssetAtPath<ModuleVisualCatalog>(CatalogPath);
            Assert.That(profile.DefinitionId, Is.EqualTo("machine-room.small"));
            Assert.That(AssetDatabase.GetAssetPath(profile.Body), Is.EqualTo(TechnicalSpriteTools.SamplePath));
            Assert.That(profile.Equipment, Is.Null);
            Assert.That(profile.Foreground, Is.Null);
            Assert.That(catalog.TryGet(profile.DefinitionId, out var resolved), Is.True);
            Assert.That(AssetDatabase.GetAssetPath(resolved), Is.EqualTo(ProfilePath));
            Assert.That(catalog.TryGet("generator-room.standard", out _), Is.False);
            Assert.That(AssetDatabase.GetDependencies(CatalogPath, true), Does.Contain(ProfilePath));
            Assert.That(AssetDatabase.GetDependencies(CatalogPath, true), Does.Contain(TechnicalSpriteTools.SamplePath));
            Assert.DoesNotThrow(() => TechnicalVisualProfileTools.ValidateSampleInFolder(_folder));
        }

        [Test]
        public void RepeatedCreationPreservesGuidAndSerializedBytes()
        {
            Assert.That(TechnicalVisualProfileTools.EnsureSampleInFolder(_folder), Is.True);
            string profileGuid = AssetDatabase.AssetPathToGUID(ProfilePath);
            string catalogGuid = AssetDatabase.AssetPathToGUID(CatalogPath);
            Assert.That(profileGuid, Is.Not.Empty);
            Assert.That(catalogGuid, Is.Not.Empty);
            byte[] profileBytes = File.ReadAllBytes(ProfilePath);
            byte[] catalogBytes = File.ReadAllBytes(CatalogPath);
            byte[] profileMeta = File.ReadAllBytes(ProfilePath + ".meta");
            byte[] catalogMeta = File.ReadAllBytes(CatalogPath + ".meta");
            Assert.That(TechnicalVisualProfileTools.EnsureSampleInFolder(_folder), Is.False);
            Assert.That(AssetDatabase.AssetPathToGUID(ProfilePath), Is.EqualTo(profileGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(CatalogPath), Is.EqualTo(catalogGuid));
            Assert.That(File.ReadAllBytes(ProfilePath), Is.EqualTo(profileBytes));
            Assert.That(File.ReadAllBytes(CatalogPath), Is.EqualTo(catalogBytes));
            Assert.That(File.ReadAllBytes(ProfilePath + ".meta"), Is.EqualTo(profileMeta));
            Assert.That(File.ReadAllBytes(CatalogPath + ".meta"), Is.EqualTo(catalogMeta));
        }

        [Test]
        public void PartialPairDoesNotCreateOrOverwriteAssets()
        {
            var existing = ScriptableObject.CreateInstance<ModuleVisualProfile>();
            AssetDatabase.CreateAsset(existing, ProfilePath);
            byte[] before = File.ReadAllBytes(ProfilePath);
            Assert.Throws<InvalidOperationException>(() => TechnicalVisualProfileTools.EnsureSampleInFolder(_folder));
            Assert.That(File.ReadAllBytes(ProfilePath), Is.EqualTo(before));
            Assert.That(File.Exists(CatalogPath), Is.False);
        }

        [Test]
        public void WrongAssetTypeAtReservedPathIsPreserved()
        {
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ModuleVisualCatalog>(), ProfilePath);
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ModuleVisualCatalog>(), CatalogPath);
            byte[] before = File.ReadAllBytes(ProfilePath);
            Assert.Throws<InvalidOperationException>(() => TechnicalVisualProfileTools.EnsureSampleInFolder(_folder));
            Assert.That(File.ReadAllBytes(ProfilePath), Is.EqualTo(before));
            Assert.That(AssetDatabase.LoadMainAssetAtPath(ProfilePath), Is.TypeOf<ModuleVisualCatalog>());
        }

        [Test]
        public void InvalidExistingProfileIsReportedWithoutRepair()
        {
            TechnicalVisualProfileTools.EnsureSampleInFolder(_folder);
            var profile = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(ProfilePath);
            var serialized = new SerializedObject(profile);
            serialized.FindProperty("_definitionId").stringValue = "generator-room.standard";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(profile);
            byte[] before = File.ReadAllBytes(ProfilePath);
            Assert.Throws<InvalidOperationException>(() => TechnicalVisualProfileTools.ValidateSampleInFolder(_folder));
            Assert.Throws<InvalidOperationException>(() => TechnicalVisualProfileTools.EnsureSampleInFolder(_folder));
            Assert.That(File.ReadAllBytes(ProfilePath), Is.EqualTo(before));
            Assert.That(profile.DefinitionId, Is.EqualTo("generator-room.standard"));
        }

        [Test]
        public void CatalogWithWrongBindingIsReportedWithoutRepair()
        {
            TechnicalVisualProfileTools.EnsureSampleInFolder(_folder);
            var catalog = AssetDatabase.LoadAssetAtPath<ModuleVisualCatalog>(CatalogPath);
            var serialized = new SerializedObject(catalog);
            serialized.FindProperty("_profiles").arraySize = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(catalog);
            byte[] before = File.ReadAllBytes(CatalogPath);
            Assert.Throws<InvalidOperationException>(() => TechnicalVisualProfileTools.EnsureSampleInFolder(_folder));
            Assert.That(File.ReadAllBytes(CatalogPath), Is.EqualTo(before));
            Assert.That(catalog.TryGet("machine-room.small", out _), Is.False);
        }
    }
}
