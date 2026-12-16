using System;
using System.IO;
using BastionMarch.Presentation.Visuals;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>
    /// Explicit first persistent visual profile/catalog sample. Never replaces an
    /// existing asset, even when it is malformed or the pair is incomplete.
    /// </summary>
    public static class TechnicalVisualProfileTools
    {
        public const string SampleFolder = "Assets/BastionMarch/Data/Presentation";
        public const string ProfileFileName = "MVP_MachineRoom_Small.asset";
        public const string CatalogFileName = "MVC_Technical.asset";
        public const string SampleDefinitionId = ModuleDefinitionIds.SmallMachineRoom;

        [MenuItem("BastionMarch/Assets/Create Technical Visual Profile Sample")]
        private static void CreateFromMenu()
        {
            try
            {
                // Validate the source before creating any project folders.
                LoadSourceSprite();
                if (!AssetDatabase.IsValidFolder(SampleFolder))
                {
                    string guid = AssetDatabase.CreateFolder(
                        "Assets/BastionMarch/Data", "Presentation");
                    if (string.IsNullOrEmpty(guid) || !AssetDatabase.IsValidFolder(SampleFolder))
                        throw new IOException("Cannot create sample folder: " + SampleFolder);
                }

                bool created = EnsureSampleInFolder(SampleFolder);
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<ModuleVisualCatalog>(
                    SampleFolder + "/" + CatalogFileName);
                Debug.Log(created ? "Created technical visual profile and catalog." :
                    "Technical visual profile and catalog already exist; no changes made.");
            }
            catch (Exception exception)
            {
                Debug.LogError("Cannot create technical visual sample: " + exception.Message);
            }
        }

        [MenuItem("BastionMarch/Validation/Technical Visual Profile Sample")]
        private static void ValidateFromMenu()
        {
            try
            {
                ValidateSampleInFolder(SampleFolder);
                Debug.Log("BastionMarch technical visual profile validation passed.");
            }
            catch (Exception exception)
            {
                Debug.LogError("Technical visual profile validation failed: " + exception.Message);
            }
        }

        /// <summary>
        /// Creates the fixed sample in an existing Assets folder, or validates the
        /// existing pair and returns false. Partial or occupied paths fail closed.
        /// </summary>
        public static bool EnsureSampleInFolder(string folder)
        {
            RequireFolder(folder);
            Sprite body = LoadSourceSprite();
            string profilePath = folder + "/" + ProfileFileName;
            string catalogPath = folder + "/" + CatalogFileName;
            bool profileOccupied = IsOccupied(profilePath);
            bool catalogOccupied = IsOccupied(catalogPath);
            if (profileOccupied || catalogOccupied)
            {
                if (!profileOccupied || !catalogOccupied)
                    throw new InvalidOperationException("Sample pair is incomplete; existing assets are preserved.");

                ValidateSampleInFolder(folder);
                return false;
            }

            var profile = ScriptableObject.CreateInstance<ModuleVisualProfile>();
            var catalog = ScriptableObject.CreateInstance<ModuleVisualCatalog>();
            try
            {
                var profileData = new SerializedObject(profile);
                profileData.FindProperty("_definitionId").stringValue = SampleDefinitionId;
                profileData.FindProperty("_body").objectReferenceValue = body;
                profileData.ApplyModifiedPropertiesWithoutUndo();
                if (!profile.IsValid)
                    throw new InvalidOperationException("Generated visual profile is invalid.");

                // Persist the referenced object before serializing its catalog.
                AssetDatabase.CreateAsset(profile, profilePath);
                AssetDatabase.SaveAssetIfDirty(profile);
                var catalogData = new SerializedObject(catalog);
                SerializedProperty profiles = catalogData.FindProperty("_profiles");
                profiles.arraySize = 1;
                profiles.GetArrayElementAtIndex(0).objectReferenceValue = profile;
                catalogData.ApplyModifiedPropertiesWithoutUndo();
                if (catalog.GetValidationIssues().Count != 0)
                    throw new InvalidOperationException("Generated visual catalog is invalid.");

                AssetDatabase.CreateAsset(catalog, catalogPath);
                AssetDatabase.SaveAssetIfDirty(catalog);
                ValidateSampleInFolder(folder);
                return true;
            }
            finally
            {
                // On an unexpected I/O failure, preserve any persisted asset for
                // diagnosis. A subsequent run will refuse an incomplete pair.
                if (!EditorUtility.IsPersistent(catalog))
                    UnityEngine.Object.DestroyImmediate(catalog);
                if (!EditorUtility.IsPersistent(profile))
                    UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        public static void ValidateSampleInFolder(string folder)
        {
            RequireFolder(folder);
            Sprite body = LoadSourceSprite();
            var profile = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(folder + "/" + ProfileFileName);
            var catalog = AssetDatabase.LoadAssetAtPath<ModuleVisualCatalog>(folder + "/" + CatalogFileName);
            if (profile == null || catalog == null)
                throw new InvalidOperationException("Sample profile or catalog is missing or has the wrong type.");
            if (!profile.IsValid || !string.Equals(profile.DefinitionId, SampleDefinitionId, StringComparison.Ordinal) ||
                profile.Body != body)
                throw new InvalidOperationException("Sample profile must reference the expected definition and technical body sprite.");

            var issues = catalog.GetValidationIssues();
            if (issues.Count != 0)
                throw new InvalidOperationException("Sample catalog is invalid: " + string.Join("; ", issues));
            if (!catalog.TryGet(SampleDefinitionId, out var resolved) || resolved != profile)
                throw new InvalidOperationException("Sample catalog must resolve to the persisted sample profile.");
        }

        private static Sprite LoadSourceSprite()
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(SampleDefinitionId);
            if (definition.Size.Width != 1 || definition.Size.Height != 1)
                throw new InvalidOperationException("Technical sample requires a 1x1 module definition.");

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TechnicalSpriteTools.SamplePath);
            var importer = AssetImporter.GetAtPath(TechnicalSpriteTools.SamplePath) as TextureImporter;
            if (sprite == null || !TechnicalSpriteTools.MatchesSettings(importer) ||
                !Mathf.Approximately(sprite.rect.width, TechnicalSpriteTools.SampleWidth) ||
                !Mathf.Approximately(sprite.rect.height, TechnicalSpriteTools.SampleHeight))
                throw new InvalidOperationException("Technical 1x1 source sprite is missing or does not match the import convention.");
            return sprite;
        }

        private static void RequireFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal) ||
                !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException("An existing Assets subfolder is required.", nameof(folder));
        }

        private static bool IsOccupied(string path)
        {
            return File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta") ||
                AssetDatabase.LoadMainAssetAtPath(path) != null || AssetImporter.GetAtPath(path) != null;
        }
    }
}
