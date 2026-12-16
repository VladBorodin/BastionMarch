using System;
using System.IO;
using BastionMarch.Presentation.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class TechnicalSpriteToolsTests
    {
        private string _folder;

        [TearDown]
        public void TearDown()
        {
            if (_folder != null && AssetDatabase.IsValidFolder(_folder))
                AssetDatabase.DeleteAsset(_folder);
        }

        [TestCase("Assets/BastionMarch/Art/Presentation/Technical/TS_Module_1x1.png", true)]
        [TestCase("Assets/BastionMarch/Art/Presentation/Technical/Sub/Sample.PNG", true)]
        [TestCase("Assets/BastionMarch/Art/Presentation/TechnicalOther/Sample.png", false)]
        [TestCase("Assets/BastionMarch/Art/Presentation/Technical/../Sample.png", false)]
        [TestCase("Assets/BastionMarch/Art/Presentation/Technical/Sample.jpg", false)]
        [TestCase("Assets/BastionMarch/Prefabs/Presentation/Bastion/ModuleView.prefab", false)]
        public void MenuScopeIsRestrictedToTechnicalPng(string path, bool expected)
        {
            Assert.That(TechnicalSpriteTools.IsTechnicalSpritePath(path), Is.EqualTo(expected));
        }

        [Test]
        public void GeneratedSampleHasExpectedDimensionsAndTransparency()
        {
            var texture = new Texture2D(2, 2);
            try
            {
                Assert.That(texture.LoadImage(TechnicalSpriteTools.EncodeSample()), Is.True);
                Assert.That(texture.width, Is.EqualTo(192));
                Assert.That(texture.height, Is.EqualTo(128));
                Assert.That(texture.GetPixel(0, 0).a, Is.EqualTo(0f));
                Assert.That(texture.GetPixel(96, 64).a, Is.EqualTo(1f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void ImportProducesCenteredSpriteOfOneCellAndIsIdempotent()
        {
            string path = CreateTemporaryPng();
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.SaveAndReimport();
            importer = (TextureImporter)AssetImporter.GetAtPath(path);
            string guid = AssetDatabase.AssetPathToGUID(path);
            byte[] originalPng = File.ReadAllBytes(path);

            Assert.That(TechnicalSpriteTools.ApplySettings(importer), Is.True);
            importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.That(TechnicalSpriteTools.MatchesSettings(importer), Is.True);
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            Assert.That(sprite, Is.Not.Null);
            Assert.That(sprite.rect.width, Is.EqualTo(192f));
            Assert.That(sprite.rect.height, Is.EqualTo(128f));
            Assert.That(sprite.pivot.x, Is.EqualTo(96f).Within(0.01f));
            Assert.That(sprite.pivot.y, Is.EqualTo(64f).Within(0.01f));
            Assert.That(sprite.bounds.size.x, Is.EqualTo(3f).Within(0.01f));
            Assert.That(sprite.bounds.size.y, Is.EqualTo(2f).Within(0.01f));
            byte[] meta = File.ReadAllBytes(path + ".meta");

            Assert.That(TechnicalSpriteTools.ApplySettings(importer), Is.False);
            Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(originalPng));
            Assert.That(File.ReadAllBytes(path + ".meta"), Is.EqualTo(meta));
        }

        [Test]
        public void ExistingMultipleSpriteImporterIsNotOverwritten()
        {
            string path = CreateTemporaryPng();
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.SaveAndReimport();
            importer = (TextureImporter)AssetImporter.GetAtPath(path);
            byte[] meta = File.ReadAllBytes(path + ".meta");

            Assert.Throws<InvalidOperationException>(() => TechnicalSpriteTools.ApplySettings(importer));
            Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Multiple));
            Assert.That(File.ReadAllBytes(path + ".meta"), Is.EqualTo(meta));
        }

        private string CreateTemporaryPng()
        {
            string name = "__BastionMarchSpriteTest_" + Guid.NewGuid().ToString("N");
            string guid = AssetDatabase.CreateFolder("Assets", name);
            _folder = AssetDatabase.GUIDToAssetPath(guid);
            Assert.That(_folder, Is.EqualTo("Assets/" + name));
            string path = _folder + "/Sample.png";
            File.WriteAllBytes(path, TechnicalSpriteTools.EncodeSample());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(AssetImporter.GetAtPath(path), Is.TypeOf<TextureImporter>());
            return path;
        }
    }
}
