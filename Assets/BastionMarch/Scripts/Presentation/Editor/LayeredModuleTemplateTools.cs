using System;
using System.IO;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Visuals;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>Creates a separate, unbound technical template; never edits the original prefab.</summary>
    public static class LayeredModuleTemplateTools
    {
        public const string PrefabFolder = "Assets/BastionMarch/Prefabs/Presentation/Bastion";
        public const string SourcePath = PrefabFolder + "/ModuleView.prefab";
        public const string TemplateFileName = "ModuleViewLayered.prefab";
        public const string TemplatePath = PrefabFolder + "/" + TemplateFileName;

        [MenuItem("BastionMarch/Assets/Create Layered Module Template")]
        private static void CreateFromMenu()
        {
            try
            {
                bool created = EnsureTemplateInFolder(PrefabFolder);
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePath);
                Debug.Log(created ? "Created layered module template." :
                    "Layered module template already exists; no changes made.");
            }
            catch (Exception exception)
            {
                Debug.LogError("Cannot create layered module template: " + exception.Message);
            }
        }

        [MenuItem("BastionMarch/Validation/Layered Module Template")]
        private static void ValidateFromMenu()
        {
            try
            {
                ValidateTemplate(AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePath));
                Debug.Log("BastionMarch layered module template validation passed.");
            }
            catch (Exception exception)
            {
                Debug.LogError("Layered module template validation failed: " + exception.Message);
            }
        }

        public static bool EnsureTemplateInFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal) ||
                !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException("An existing Assets subfolder is required.", nameof(folder));

            string path = folder + "/" + TemplateFileName;
            if (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta") ||
                AssetDatabase.LoadMainAssetAtPath(path) != null || AssetImporter.GetAtPath(path) != null)
            {
                ValidateTemplate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                return false;
            }

            var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
            var issues = PrototypeAssetValidator.ValidatePrefab(source, typeof(ModuleView));
            if (issues.Count != 0 || source.transform.childCount != 0)
                throw new InvalidOperationException("Original module prefab is not the expected prototype: " +
                    string.Join("; ", issues));

            // Load in isolation, then save at a DIFFERENT path. Never save SourcePath.
            GameObject root = PrefabUtility.LoadPrefabContents(SourcePath);
            try
            {
                root.name = "ModuleViewLayered";
                var fallback = root.GetComponent<SpriteRenderer>();
                var layers = root.AddComponent<ModuleVisualLayers>();
                var data = new SerializedObject(layers);
                data.FindProperty("_fallback").objectReferenceValue = fallback;
                data.FindProperty("_body").objectReferenceValue = CreateLayer(root.transform, "Body", 1, fallback);
                data.FindProperty("_equipment").objectReferenceValue = CreateLayer(root.transform, "Equipment", 2, fallback);
                data.FindProperty("_foreground").objectReferenceValue = CreateLayer(root.transform, "Foreground", 3, fallback);
                data.FindProperty("_damageOverlay").objectReferenceValue = CreateChild(root.transform, "DamageOverlay");
                data.FindProperty("_effects").objectReferenceValue = CreateChild(root.transform, "Effects");
                data.FindProperty("_attachmentPoints").objectReferenceValue = CreateChild(root.transform, "AttachmentPoints");
                data.ApplyModifiedPropertiesWithoutUndo();
                ValidateTemplate(root);
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
                if (!success)
                    throw new IOException("Cannot save layered module template: " + path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ValidateTemplate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            return true;
        }

        private static Transform CreateChild(Transform parent, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        private static SpriteRenderer CreateLayer(Transform parent, string name, int order, SpriteRenderer fallback)
        {
            var renderer = CreateChild(parent, name).gameObject.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = fallback.sharedMaterial;
            renderer.sortingLayerID = fallback.sortingLayerID;
            renderer.sortingOrder = order;
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>Read-only checks of the unbound, saved template (not a live module).</summary>
        public static void ValidateTemplate(GameObject root)
        {
            var issues = PrototypeAssetValidator.ValidatePrefab(root, typeof(ModuleView));
            if (issues.Count != 0)
                throw new InvalidOperationException(string.Join("; ", issues));

            var layers = root.GetComponent<ModuleVisualLayers>();
            if (layers == null || !layers.HasValidBindings || root.transform.childCount != 6 ||
                layers.Fallback != root.GetComponent<SpriteRenderer>())
                throw new InvalidOperationException("Layered template requires six distinct direct child bindings.");

            var fallback = layers.Fallback;
            var collider = root.GetComponent<BoxCollider2D>();
            if (!fallback.enabled || fallback.sortingOrder != 0 ||
                fallback.sortingLayerID != SortingLayer.NameToID("Default") ||
                !collider.enabled || collider.size != Vector2.one || collider.offset != Vector2.zero ||
                root.GetComponentsInChildren<Collider2D>(true).Length != 1)
                throw new InvalidOperationException("Layered template must preserve the technical fallback and root hit area.");

            CheckLayer(layers.Body, "Body", 1, fallback);
            CheckLayer(layers.Equipment, "Equipment", 2, fallback);
            CheckLayer(layers.Foreground, "Foreground", 3, fallback);
            CheckEmptyChild(layers.DamageOverlay, "DamageOverlay");
            CheckEmptyChild(layers.Effects, "Effects");
            CheckEmptyChild(layers.AttachmentPoints, "AttachmentPoints");
        }

        private static void CheckLayer(SpriteRenderer renderer, string name, int order, SpriteRenderer fallback)
        {
            CheckChild(renderer.transform, name);
            if (renderer.enabled || renderer.sprite != null || renderer.sortingOrder != order ||
                renderer.sortingLayerID != fallback.sortingLayerID || renderer.sharedMaterial != fallback.sharedMaterial ||
                renderer.drawMode != SpriteDrawMode.Simple || renderer.GetComponents<Component>().Length != 2)
                throw new InvalidOperationException(name + " must be an empty disabled sprite layer with the expected sorting and material.");
        }

        private static void CheckEmptyChild(Transform child, string name)
        {
            CheckChild(child, name);
            if (child.GetComponents<Component>().Length != 1)
                throw new InvalidOperationException(name + " must be an empty visual container.");
        }

        private static void CheckChild(Transform child, string name)
        {
            if (child.name != name || !child.gameObject.activeSelf || child.childCount != 0 ||
                child.localPosition != Vector3.zero || child.localRotation != Quaternion.identity ||
                child.localScale != Vector3.one)
                throw new InvalidOperationException(name + " must be an active, empty, normalized direct child.");
        }
    }
}
