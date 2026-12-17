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

        [TestCase(2, 1, 384, 128)]
        [TestCase(2, 2, 384, 256)]
        public void MulticellSampleHasOnlyOneOuterBorder(int columns, int rows, int width, int height)
        {
            var texture = new Texture2D(2, 2);
            try
            {
                Assert.That(texture.LoadImage(TechnicalSpriteTools.EncodeModuleSample(columns, rows)), Is.True);
                Assert.That(texture.width, Is.EqualTo(width));
                Assert.That(texture.height, Is.EqualTo(height));
                Color interior = texture.GetPixel(10, 10);
                Color border = texture.GetPixel(3, 10);
                Assert.That(interior.a, Is.EqualTo(1f));
                Assert.That(border.a, Is.EqualTo(1f));
                Assert.That(border, Is.Not.EqualTo(interior));
                Assert.That(texture.GetPixel(width - 1, height - 1).a, Is.EqualTo(0f));
                for (int x = 6; x < width - 6; x++)
                for (int y = 6; y < height - 6; y++)
                    if (Math.Abs(x - TechnicalSpriteTools.SampleWidth) <= 6 ||
                        (rows == 2 && Math.Abs(y - TechnicalSpriteTools.SampleHeight) <= 6))
                        Assert.That(texture.GetPixel(x, y), Is.EqualTo(interior), "Internal seam at " + x + "," + y);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void MulticellGenerationPreservesExistingAssetsAcrossRepeatedRuns()
        {
            CreateTemporaryFolder();
            string wide = TechnicalSpriteTools.ModuleSamplePath(_folder, 2, 1);
            string tall = TechnicalSpriteTools.ModuleSamplePath(_folder, 2, 2);
            Assert.That(TechnicalSpriteTools.EnsureMulticellSamples(_folder), Is.EqualTo(2));
            TechnicalSpriteTools.ValidateModuleSample(wide, 2, 1);
            TechnicalSpriteTools.ValidateModuleSample(tall, 2, 2);
            var wideSprite = AssetDatabase.LoadAssetAtPath<Sprite>(wide);
            var tallSprite = AssetDatabase.LoadAssetAtPath<Sprite>(tall);
            Assert.That(wideSprite.bounds.size.x, Is.EqualTo(6f).Within(0.01f));
            Assert.That(wideSprite.bounds.size.y, Is.EqualTo(2f).Within(0.01f));
            Assert.That(tallSprite.bounds.size.x, Is.EqualTo(6f).Within(0.01f));
            Assert.That(tallSprite.bounds.size.y, Is.EqualTo(4f).Within(0.01f));
            Assert.That(TechnicalSpriteTools.MatchesNominalCanvas(wideSprite, 2, 2), Is.False);
            string[] paths = { wide, tall, wide + ".meta", tall + ".meta" };
            var bytes = Array.ConvertAll(paths, File.ReadAllBytes);
            string wideGuid = AssetDatabase.AssetPathToGUID(wide);
            string tallGuid = AssetDatabase.AssetPathToGUID(tall);

            Assert.That(TechnicalSpriteTools.EnsureMulticellSamples(_folder), Is.Zero);
            for (int i = 0; i < paths.Length; i++)
                Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(bytes[i]), paths[i]);
            Assert.That(AssetDatabase.AssetPathToGUID(wide), Is.EqualTo(wideGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(tall), Is.EqualTo(tallGuid));

            Assert.That(AssetDatabase.DeleteAsset(tall), Is.True);
            Assert.That(TechnicalSpriteTools.EnsureMulticellSamples(_folder), Is.EqualTo(1));
            Assert.That(File.ReadAllBytes(wide), Is.EqualTo(bytes[0]));
            Assert.That(File.ReadAllBytes(wide + ".meta"), Is.EqualTo(bytes[2]));
            Assert.That(AssetDatabase.AssetPathToGUID(wide), Is.EqualTo(wideGuid));
            TechnicalSpriteTools.ValidateModuleSample(tall, 2, 2);
        }

        [Test]
        public void InvalidOccupiedMulticellPathIsNotOverwrittenAndPreventsOtherCreation()
        {
            CreateTemporaryFolder();
            string wide = TechnicalSpriteTools.ModuleSamplePath(_folder, 2, 1);
            string tall = TechnicalSpriteTools.ModuleSamplePath(_folder, 2, 2);
            File.WriteAllBytes(tall, TechnicalSpriteTools.EncodeSample());
            AssetDatabase.ImportAsset(tall, ImportAssetOptions.ForceSynchronousImport);
            // This PNG was just created by the fixture, not an existing user asset.
            var importer = (TextureImporter)AssetImporter.GetAtPath(tall);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            if (!TechnicalSpriteTools.ApplySettings(importer))
                importer.SaveAndReimport();

            // The only intended conflict is the 1x1 canvas at the 2x2 path.
            TechnicalSpriteTools.ValidateModuleSample(tall, 1, 1);
            byte[] png = File.ReadAllBytes(tall);
            byte[] meta = File.ReadAllBytes(tall + ".meta");

            Assert.Throws<InvalidOperationException>(() => TechnicalSpriteTools.EnsureMulticellSamples(_folder));
            Assert.That(File.Exists(wide), Is.False);
            Assert.That(File.Exists(wide + ".meta"), Is.False);
            Assert.That(File.ReadAllBytes(tall), Is.EqualTo(png));
            Assert.That(File.ReadAllBytes(tall + ".meta"), Is.EqualTo(meta));
        }

        private void CreateTemporaryFolder()
        {
            string name = "__BastionMarchSpriteTest_" + Guid.NewGuid().ToString("N");
            string guid = AssetDatabase.CreateFolder("Assets", name);
            _folder = AssetDatabase.GUIDToAssetPath(guid);
            Assert.That(_folder, Is.EqualTo("Assets/" + name));
        }

        private string CreateTemporaryPng()
        {
            CreateTemporaryFolder();
            string path = _folder + "/Sample.png";
            File.WriteAllBytes(path, TechnicalSpriteTools.EncodeSample());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(AssetImporter.GetAtPath(path), Is.TypeOf<TextureImporter>());
            return path;
        }
    }
}
