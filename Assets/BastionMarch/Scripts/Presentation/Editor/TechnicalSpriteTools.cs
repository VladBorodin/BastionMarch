using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>
    /// Explicit, opt-in import policy for technical single-sprite placeholders.
    /// No postprocessor and no changes to existing assets on editor startup.
    /// </summary>
    public static class TechnicalSpriteTools
    {
        public const string TechnicalFolder = "Assets/BastionMarch/Art/Presentation/Technical";
        public const string SamplePath = TechnicalFolder + "/TS_Module_1x1.png";
        public const int PixelsPerUnit = 64;
        public const int SampleWidth = 192;
        public const int SampleHeight = 128;

        [MenuItem("BastionMarch/Assets/Create Technical Sprite Sample")]
        private static void CreateSampleFromMenu()
        {
            try
            {
                // Do not repair or overwrite an existing source, even if it is invalid.
                if (File.Exists(SamplePath) || File.Exists(SamplePath + ".meta") ||
                    AssetImporter.GetAtPath(SamplePath) != null)
                {
                    Debug.LogWarning("Technical sample already exists or its path is reserved: " + SamplePath);
                    return;
                }

                EnsureFolder(TechnicalFolder);
                byte[] png = EncodeSample();
                using (var stream = new FileStream(SamplePath, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.Write(png, 0, png.Length);
                }

                AssetDatabase.ImportAsset(SamplePath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(SamplePath) as TextureImporter;
                if (importer == null)
                    throw new InvalidOperationException("Technical sample has no TextureImporter.");

                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                // Persist the initial single-sprite mode even if the remaining defaults match.
                if (!ApplySettings(importer))
                    importer.SaveAndReimport();
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<Sprite>(SamplePath);
                Debug.Log("Created technical sprite: " + SamplePath);
            }
            catch (Exception exception)
            {
                Debug.LogError("Cannot create technical sprite: " + exception.Message);
            }
        }

        [MenuItem("BastionMarch/Assets/Apply Technical Sprite Settings")]
        private static void ApplySelectedFromMenu()
        {
            string path = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (!IsTechnicalSpritePath(path) || !(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                Debug.LogWarning("Select a technical PNG in " + TechnicalFolder + ".");
                return;
            }

            try
            {
                bool changed = ApplySettings(importer);
                Debug.Log(changed ? "Technical sprite settings applied: " + path :
                    "Technical sprite settings already match: " + path);
            }
            catch (InvalidOperationException exception)
            {
                Debug.LogError(exception.Message);
            }
        }

        public static bool IsTechnicalSpritePath(string path)
        {
            if (string.IsNullOrEmpty(path) ||
                !path.StartsWith(TechnicalFolder + "/", StringComparison.Ordinal) ||
                !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.Contains("\\"))
                return false;

            foreach (string segment in path.Split('/'))
                if (segment == "." || segment == ".." || segment.Length == 0)
                    return false;

            return true;
        }

        /// <summary>
        /// Applies only the documented import settings to an explicitly supplied importer.
        /// The menu restricts production usage to TechnicalFolder. No-op on a matching importer.
        /// </summary>
        public static bool ApplySettings(TextureImporter importer)
        {
            if (importer == null)
                throw new ArgumentNullException(nameof(importer));

            if (importer.textureType == TextureImporterType.Sprite &&
                importer.spriteImportMode != SpriteImportMode.Single)
                throw new InvalidOperationException("Refusing to replace non-single sprite data: " + importer.assetPath);

            if (MatchesSettings(importer))
                return false;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spritePivot = new Vector2(0.5f, 0.5f);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            return true;
        }

        public static bool MatchesSettings(TextureImporter importer)
        {
            if (importer == null)
                return false;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            return importer.textureType == TextureImporterType.Sprite &&
                   importer.spriteImportMode == SpriteImportMode.Single &&
                   Mathf.Approximately(importer.spritePixelsPerUnit, PixelsPerUnit) &&
                   importer.npotScale == TextureImporterNPOTScale.None &&
                   !importer.mipmapEnabled && importer.filterMode == FilterMode.Point &&
                   importer.wrapMode == TextureWrapMode.Clamp &&
                   importer.textureCompression == TextureImporterCompression.Uncompressed &&
                   importer.alphaSource == TextureImporterAlphaSource.FromInput && importer.alphaIsTransparency &&
                   settings.spriteAlignment == (int)SpriteAlignment.Center &&
                   settings.spriteMeshType == SpriteMeshType.FullRect;
        }

        public static byte[] EncodeSample()
        {
            var texture = new Texture2D(SampleWidth, SampleHeight, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[SampleWidth * SampleHeight];
                var border = new Color32(104, 119, 133, 255);
                var interior = new Color32(44, 52, 62, 255);
                var transparent = new Color32(0, 0, 0, 0);
                for (int y = 0; y < SampleHeight; y++)
                for (int x = 0; x < SampleWidth; x++)
                {
                    int edge = Math.Min(Math.Min(x, SampleWidth - 1 - x), Math.Min(y, SampleHeight - 1 - y));
                    pixels[y * SampleWidth + x] = edge < 2 ? transparent : edge < 6 ? border : interior;
                }
                texture.SetPixels32(pixels);
                texture.Apply();
                return texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            int separator = path.LastIndexOf('/');
            string parent = path.Substring(0, separator);
            EnsureFolder(parent);
            string guid = AssetDatabase.CreateFolder(parent, path.Substring(separator + 1));
            if (string.IsNullOrEmpty(guid) || !AssetDatabase.IsValidFolder(path))
                throw new IOException("Cannot create folder: " + path);
        }
    }
}
