using System.Collections.Generic;
using BastionMarch.Presentation.EditorTools;
using BastionMarch.Presentation.Visuals;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class ModuleVisualCatalogTests
    {
        private const string GeneratorId = "generator-room.standard";
        private const string MachineId = "machine-room.small";
        private readonly List<ScriptableObject> _created = new List<ScriptableObject>();
        private Sprite _sample;

        [SetUp]
        public void SetUp()
        {
            _sample = AssetDatabase.LoadAssetAtPath<Sprite>(TechnicalSpriteTools.SamplePath);
            Assert.That(_sample, Is.Not.Null, "The committed technical sample must import as a sprite.");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ScriptableObject item in _created)
                Object.DestroyImmediate(item);
            _created.Clear();
        }

        [Test]
        public void ProfileRequiresOnlyDefinitionIdAndBody()
        {
            var profile = CreateProfile(GeneratorId, _sample);
            Assert.That(profile.IsValid, Is.True);
            Assert.That(profile.DefinitionId, Is.EqualTo(GeneratorId));
            Assert.That(profile.Body, Is.SameAs(_sample));
            Assert.That(profile.Equipment, Is.Null);
            Assert.That(profile.Foreground, Is.Null);
        }

        [Test]
        public void ProfileExposesOptionalLayers()
        {
            var profile = CreateProfile(GeneratorId, _sample);
            var serialized = new SerializedObject(profile);
            serialized.FindProperty("_equipment").objectReferenceValue = _sample;
            serialized.FindProperty("_foreground").objectReferenceValue = _sample;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(profile.IsValid, Is.True);
            Assert.That(profile.Equipment, Is.SameAs(_sample));
            Assert.That(profile.Foreground, Is.SameAs(_sample));
        }

        [Test]
        public void EmptyCatalogIsValidAndDoesNotResolve()
        {
            var catalog = CreateCatalog();
            Assert.That(catalog.GetValidationIssues(), Is.Empty);
            Assert.That(catalog.TryGet(GeneratorId, out var profile), Is.False);
            Assert.That(profile, Is.Null);
        }

        [Test]
        public void LookupUsesExactOrdinalDefinitionIdNotAssetName()
        {
            var generator = CreateProfile(GeneratorId, _sample);
            var machine = CreateProfile(MachineId, _sample);
            generator.name = MachineId;
            machine.name = GeneratorId;
            var catalog = CreateCatalog(generator, machine);
            Assert.That(catalog.GetValidationIssues(), Is.Empty);
            Assert.That(catalog.TryGet(GeneratorId, out var result), Is.True);
            Assert.That(result, Is.SameAs(generator));
            Assert.That(catalog.TryGet(MachineId, out result), Is.True);
            Assert.That(result, Is.SameAs(machine));
            Assert.That(catalog.TryGet("Generator-room.standard", out result), Is.False);
            Assert.That(result, Is.Null);
            Assert.That(catalog.TryGet(" " + GeneratorId, out result), Is.False);
            Assert.That(result, Is.Null);
        }

        [Test]
        public void UnknownAndBlankIdsReturnNoProfile()
        {
            var catalog = CreateCatalog(CreateProfile(GeneratorId, _sample));
            foreach (string id in new[] { null, "", "  ", "unknown.module" })
            {
                Assert.That(catalog.TryGet(id, out var profile), Is.False);
                Assert.That(profile, Is.Null);
            }
        }

        [Test]
        public void IncompleteProfilesAreDiagnosedAndNotResolved()
        {
            var noBody = CreateProfile(GeneratorId, null);
            var noId = CreateProfile("  ", _sample);
            var catalog = CreateCatalog(noBody, noId, null);
            Assert.That(noBody.IsValid, Is.False);
            Assert.That(noId.IsValid, Is.False);
            Assert.That(catalog.GetValidationIssues(), Is.EqualTo(new[]
            {
                "Profile[0]: Body sprite is missing.",
                "Profile[1]: DefinitionId is empty.",
                "Profile[2]: Profile reference is missing."
            }));
            Assert.That(catalog.TryGet(GeneratorId, out var result), Is.False);
            Assert.That(result, Is.Null);
        }

        [Test]
        public void DuplicateIdNeverSelectsAnArbitraryProfile()
        {
            var first = CreateProfile(GeneratorId, _sample);
            var second = CreateProfile(GeneratorId, _sample);
            foreach (var catalog in new[] { CreateCatalog(first, second), CreateCatalog(second, first) })
            {
                Assert.That(catalog.GetValidationIssues(), Does.Contain(
                    "Profile[1]: Duplicate DefinitionId '" + GeneratorId + "'."));
                Assert.That(catalog.TryGet(GeneratorId, out var result), Is.False);
                Assert.That(result, Is.Null);
            }
        }

        [Test]
        public void RepeatedReferenceAndInvalidDuplicateRemainAmbiguous()
        {
            var valid = CreateProfile(GeneratorId, _sample);
            var invalid = CreateProfile(GeneratorId, null);
            foreach (var catalog in new[] { CreateCatalog(valid, valid), CreateCatalog(invalid, valid) })
            {
                Assert.That(catalog.GetValidationIssues(), Does.Contain(
                    "Profile[1]: Duplicate DefinitionId '" + GeneratorId + "'."));
                Assert.That(catalog.TryGet(GeneratorId, out var result), Is.False);
                Assert.That(result, Is.Null);
            }
        }

        [Test]
        public void UnrelatedInvalidEntriesDoNotHideAUniqueValidProfile()
        {
            var valid = CreateProfile(MachineId, _sample);
            var duplicate = CreateProfile(GeneratorId, _sample);
            var catalog = CreateCatalog(null, duplicate, valid, duplicate);
            Assert.That(catalog.GetValidationIssues().Count, Is.EqualTo(2));
            Assert.That(catalog.TryGet(MachineId, out var result), Is.True);
            Assert.That(result, Is.SameAs(valid));
        }

        [Test]
        public void LookupAndDiagnosticsReadCurrentSerializedValues()
        {
            var profile = CreateProfile(GeneratorId, _sample);
            var catalog = CreateCatalog(profile);
            Assert.That(catalog.TryGet(GeneratorId, out _), Is.True);
            var serialized = new SerializedObject(profile);
            serialized.FindProperty("_definitionId").stringValue = MachineId;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(catalog.TryGet(GeneratorId, out _), Is.False);
            Assert.That(catalog.TryGet(MachineId, out var result), Is.True);
            Assert.That(result, Is.SameAs(profile));
            Assert.That(catalog.GetValidationIssues(), Is.Empty);
        }

        private ModuleVisualProfile CreateProfile(string id, Sprite body)
        {
            var profile = ScriptableObject.CreateInstance<ModuleVisualProfile>();
            _created.Add(profile);
            var serialized = new SerializedObject(profile);
            serialized.FindProperty("_definitionId").stringValue = id;
            serialized.FindProperty("_body").objectReferenceValue = body;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return profile;
        }

        private ModuleVisualCatalog CreateCatalog(params ModuleVisualProfile[] profiles)
        {
            var catalog = ScriptableObject.CreateInstance<ModuleVisualCatalog>();
            _created.Add(catalog);
            var serialized = new SerializedObject(catalog);
            var array = serialized.FindProperty("_profiles");
            array.arraySize = profiles.Length;
            for (int i = 0; i < profiles.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = profiles[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return catalog;
        }
    }
}
