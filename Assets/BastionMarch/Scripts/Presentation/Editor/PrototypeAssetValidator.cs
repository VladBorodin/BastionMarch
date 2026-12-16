using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    /// <summary>
    /// Read-only validation of the existing prototype asset contract.
    /// Does not open scenes, instantiate prefabs or save assets.
    /// </summary>
    public static class PrototypeAssetValidator
    {
        private const string PrefabDirectory =
            "Assets/BastionMarch/Prefabs/Presentation/Bastion/";

        private const string PrototypeScenePath =
            "Assets/BastionMarch/Scenes/BastionPrototype.unity";

        [MenuItem("BastionMarch/Validation/Prototype Assets")]
        private static void ValidateFromMenu()
        {
            IReadOnlyList<string> issues = ValidateBaseline();
            if (issues.Count == 0)
            {
                Debug.Log("BastionMarch prototype asset validation passed.");
                return;
            }

            foreach (string issue in issues)
            {
                Debug.LogError(issue);
            }
        }

        public static IReadOnlyList<string> ValidateBaseline()
        {
            var issues = new List<string>();
            ValidateAsset("ModuleView.prefab", typeof(ModuleView), issues);
            ValidateAsset("PassageView.prefab", typeof(PassageView), issues);
            ValidateAsset("BrigadeView.prefab", typeof(BrigadeView), issues);

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(PrototypeScenePath) == null)
            {
                issues.Add(PrototypeScenePath + ": Scene asset is missing.");
            }

            bool enabled = Array.Exists(
                EditorBuildSettings.scenes,
                scene => scene.enabled && scene.path == PrototypeScenePath);
            if (!enabled)
            {
                issues.Add(PrototypeScenePath + ": Scene is not enabled in build settings.");
            }

            return issues.AsReadOnly();
        }

        public static IReadOnlyList<string> ValidatePrefab(GameObject root, Type viewType)
        {
            if (viewType != typeof(ModuleView) &&
                viewType != typeof(PassageView) &&
                viewType != typeof(BrigadeView))
            {
                throw new ArgumentException("Unsupported prototype view type.", nameof(viewType));
            }

            var issues = new List<string>();
            if (root == null)
            {
                issues.Add("Prefab root is missing.");
                return issues.AsReadOnly();
            }

            Component view = root.GetComponent(viewType);
            if (view == null)
            {
                issues.Add("Required view component is missing from the root.");
                return issues.AsReadOnly();
            }

            var serializedView = new SerializedObject(view);
            SpriteRenderer renderer = root.GetComponent<SpriteRenderer>();
            if (renderer == null)
            {
                issues.Add("SpriteRenderer is missing from the root.");
            }
            else if (renderer.sprite == null)
            {
                issues.Add("SpriteRenderer sprite is missing.");
            }

            if (!ReferencesComponent(serializedView, "_bodyRenderer", renderer))
            {
                issues.Add("_bodyRenderer must reference the root SpriteRenderer.");
            }

            if (viewType == typeof(ModuleView))
            {
                BoxCollider2D collider = root.GetComponent<BoxCollider2D>();
                if (collider == null)
                {
                    issues.Add("BoxCollider2D is missing from the root.");
                }

                if (!ReferencesComponent(serializedView, "_hitCollider", collider))
                {
                    issues.Add("_hitCollider must reference the root BoxCollider2D.");
                }
            }

            return issues.AsReadOnly();
        }

        private static bool ReferencesComponent(
            SerializedObject view, string propertyName, Component expected)
        {
            SerializedProperty property = view.FindProperty(propertyName);
            return expected != null &&
                   property != null &&
                   property.propertyType == SerializedPropertyType.ObjectReference &&
                   property.objectReferenceValue == expected;
        }

        private static void ValidateAsset(
            string fileName, Type viewType, List<string> issues)
        {
            string path = PrefabDirectory + fileName;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (string issue in ValidatePrefab(prefab, viewType))
            {
                issues.Add(path + ": " + issue);
            }
        }
    }
}
