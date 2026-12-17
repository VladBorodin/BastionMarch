using System;
using System.IO;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Visuals;
using BastionMarch.Simulation.Modules.Catalog;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>Explicit generation of an independent profile and populated prefab.
    /// Never updates the active scene, catalog, template or existing output.</summary>
    public static class ModuleVisualPairTools
    {
        public static string ProfileName(string id) => "MVP_" + id + ".asset";
        public static string PrefabName(string id) => "MV_" + id + ".prefab";

        public static bool EnsurePair(string profileFolder, string prefabFolder, string id,
            Sprite body, Sprite equipment = null, Sprite foreground = null)
        {
            CheckInput(profileFolder, prefabFolder, id, body, equipment, foreground);
            string profilePath = profileFolder + "/" + ProfileName(id);
            string prefabPath = prefabFolder + "/" + PrefabName(id);
            CheckOtherProfiles(profileFolder, profilePath, id);
            bool hasProfile = IsOccupied(profilePath);
            bool hasPrefab = IsOccupied(prefabPath);
            if (hasProfile || hasPrefab)
            {
                if (!hasProfile || !hasPrefab)
                    throw new InvalidOperationException("Generated pair is incomplete; existing assets are preserved.");
                ValidatePair(profileFolder, prefabFolder, id, body, equipment, foreground);
                return false;
            }

            var template = AssetDatabase.LoadAssetAtPath<GameObject>(LayeredModuleTemplateTools.TemplatePath);
            LayeredModuleTemplateTools.ValidateTemplate(template);
            var profile = ScriptableObject.CreateInstance<ModuleVisualProfile>();
            GameObject root = null;
            try
            {
                var data = new SerializedObject(profile);
                data.FindProperty("_definitionId").stringValue = id;
                data.FindProperty("_body").objectReferenceValue = body;
                data.FindProperty("_equipment").objectReferenceValue = equipment;
                data.FindProperty("_foreground").objectReferenceValue = foreground;
                data.ApplyModifiedPropertiesWithoutUndo();
                root = PrefabUtility.LoadPrefabContents(LayeredModuleTemplateTools.TemplatePath);
                root.name = Path.GetFileNameWithoutExtension(prefabPath);
                var layers = root.GetComponent<ModuleVisualLayers>();
                if (!layers.TryShowProfile(profile))
                    throw new InvalidOperationException("Cannot populate the layered prefab from the profile.");
                CheckPopulated(root, profile, template);

                AssetDatabase.CreateAsset(profile, profilePath);
                AssetDatabase.SaveAssetIfDirty(profile);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool success);
                if (!success)
                    throw new IOException("Cannot save generated prefab: " + prefabPath);
                ValidatePair(profileFolder, prefabFolder, id, body, equipment, foreground);
                return true;
            }
            finally
            {
                if (root != null)
                    PrefabUtility.UnloadPrefabContents(root);
                if (!EditorUtility.IsPersistent(profile))
                    UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        public static void ValidatePair(string profileFolder, string prefabFolder, string id,
            Sprite body, Sprite equipment = null, Sprite foreground = null)
        {
            CheckInput(profileFolder, prefabFolder, id, body, equipment, foreground);
            string profilePath = profileFolder + "/" + ProfileName(id);
            CheckOtherProfiles(profileFolder, profilePath, id);
            var profile = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(profilePath);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(prefabFolder + "/" + PrefabName(id));
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(LayeredModuleTemplateTools.TemplatePath);
            LayeredModuleTemplateTools.ValidateTemplate(template);
            if (profile == null || !profile.IsValid || profile.DefinitionId != id ||
                profile.Body != body || profile.Equipment != equipment || profile.Foreground != foreground)
                throw new InvalidOperationException("Existing profile differs from requested input; no changes made.");
            CheckPopulated(root, profile, template);
        }

        private static void CheckInput(string profileFolder, string prefabFolder, string id,
            Sprite body, Sprite equipment, Sprite foreground)
        {
            RequireFolder(profileFolder);
            RequireFolder(prefabFolder);
            if (string.IsNullOrEmpty(id))
                throw new ArgumentException("DefinitionId is required.", nameof(id));
            foreach (char c in id)
                if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '.' && c != '-')
                    throw new ArgumentException("DefinitionId cannot be used as an asset filename.", nameof(id));
            if (!InitialModuleDefinitions.CreateCatalog().TryGet(id, out var definition))
                throw new ArgumentException("Unknown DefinitionId: " + id, nameof(id));
            if (!IsPersistentSprite(body) || (equipment != null && !IsPersistentSprite(equipment)) ||
                (foreground != null && !IsPersistentSprite(foreground)))
                throw new ArgumentException("Body and any optional layers must be persistent sprite assets.");

            // This convention is for technical PNGs only; do not constrain future art resolution.
            // Use the domain definition as read-only input rather than inferring a footprint from a picture.
            CheckTechnicalCanvas(body, "Body", definition.Size.Width, definition.Size.Height);
            CheckTechnicalCanvas(equipment, "Equipment", definition.Size.Width, definition.Size.Height);
            CheckTechnicalCanvas(foreground, "Foreground", definition.Size.Width, definition.Size.Height);
        }

        private static void CheckTechnicalCanvas(Sprite sprite, string layer, int columns, int rows)
        {
            if (sprite == null)
                return;
            string path = AssetDatabase.GetAssetPath(sprite);
            if (!TechnicalSpriteTools.IsTechnicalSpritePath(path))
                return;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!TechnicalSpriteTools.MatchesSettings(importer) ||
                !TechnicalSpriteTools.MatchesNominalCanvas(sprite, columns, rows))
                throw new ArgumentException(layer + " technical sprite must use the full " +
                    columns + "x" + rows + " module canvas at 64 PPU with technical import settings: " + path);
        }

        private static bool IsPersistentSprite(Sprite sprite) => sprite != null &&
            EditorUtility.IsPersistent(sprite) && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(sprite));

        private static void RequireFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal) ||
                !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException("An existing Assets subfolder is required.", nameof(folder));
        }

        private static void CheckOtherProfiles(string folder, string expectedPath, string id)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:ModuleVisualProfile", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path == expectedPath)
                    continue;
                var profile = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(path);
                if (profile != null && profile.DefinitionId == id)
                    throw new InvalidOperationException("Another profile already uses DefinitionId: " + path);
            }
        }

        private static bool IsOccupied(string path) => File.Exists(path) || Directory.Exists(path) ||
            File.Exists(path + ".meta") || AssetDatabase.LoadMainAssetAtPath(path) != null ||
            AssetImporter.GetAtPath(path) != null;

        private static void CheckPopulated(GameObject root, ModuleVisualProfile profile, GameObject template)
        {
            var issues = PrototypeAssetValidator.ValidatePrefab(root, typeof(ModuleView));
            if (issues.Count != 0)
                throw new InvalidOperationException(string.Join("; ", issues));
            var layers = root.GetComponent<ModuleVisualLayers>();
            var source = template.GetComponent<ModuleVisualLayers>();
            if (layers == null || !layers.HasValidBindings || root.transform.childCount != 6 ||
                layers.Fallback != root.GetComponent<SpriteRenderer>() || layers.Fallback.enabled ||
                layers.Fallback.sprite != source.Fallback.sprite || layers.Fallback.sortingOrder != 0 ||
                layers.Fallback.sortingLayerID != source.Fallback.sortingLayerID ||
                layers.Fallback.sharedMaterial != source.Fallback.sharedMaterial ||
                root.GetComponentsInChildren<Collider2D>(true).Length != 1)
                throw new InvalidOperationException("Generated prefab has invalid layer bindings or fallback.");
            var hit = root.GetComponent<BoxCollider2D>();
            if (!hit.enabled || hit.size != Vector2.one || hit.offset != Vector2.zero)
                throw new InvalidOperationException("Generated prefab must preserve the root hit area.");
            CheckLayer(layers.Body, source.Body, profile.Body);
            CheckLayer(layers.Equipment, source.Equipment, profile.Equipment);
            CheckLayer(layers.Foreground, source.Foreground, profile.Foreground);
            CheckContainer(layers.DamageOverlay, "DamageOverlay");
            CheckContainer(layers.Effects, "Effects");
            CheckContainer(layers.AttachmentPoints, "AttachmentPoints");
        }

        private static void CheckLayer(SpriteRenderer layer, SpriteRenderer source, Sprite sprite)
        {
            if (layer.name != source.name || layer.sprite != sprite || layer.enabled != (sprite != null) ||
                !layer.gameObject.activeSelf || layer.transform.childCount != 0 ||
                layer.GetComponents<Component>().Length != 2 || layer.sortingOrder != source.sortingOrder ||
                layer.sortingLayerID != source.sortingLayerID || layer.sharedMaterial != source.sharedMaterial ||
                layer.drawMode != SpriteDrawMode.Simple || layer.transform.localRotation != Quaternion.identity)
                throw new InvalidOperationException("Generated sprite layer differs from the profile: " + source.name);
            Vector3 scale = Vector3.one;
            Vector3 position = Vector3.zero;
            if (sprite != null)
            {
                Vector2 size = sprite.rect.size / sprite.pixelsPerUnit;
                Vector2 center = (sprite.rect.size * 0.5f - sprite.pivot) / sprite.pixelsPerUnit;
                scale = new Vector3(1f / size.x, 1f / size.y, 1f);
                position = new Vector3(-center.x / size.x, -center.y / size.y, 0f);
            }
            if (layer.transform.localScale != scale || layer.transform.localPosition != position)
                throw new InvalidOperationException("Generated sprite layer has incorrect normalization: " + source.name);
        }

        private static void CheckContainer(Transform child, string name)
        {
            if (child.name != name || !child.gameObject.activeSelf || child.childCount != 0 ||
                child.GetComponents<Component>().Length != 1 || child.localPosition != Vector3.zero ||
                child.localScale != Vector3.one || child.localRotation != Quaternion.identity)
                throw new InvalidOperationException("Generated prefab has invalid container: " + name);
        }
    }
}
