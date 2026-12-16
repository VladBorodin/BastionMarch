using System;
using BastionMarch.Presentation.Visuals;
using UnityEditor;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    public sealed class ModuleVisualPairWindow : EditorWindow
    {
        [SerializeField] private string _definitionId = "ventilation.standard";
        [SerializeField] private Sprite _body;
        [SerializeField] private Sprite _equipment;
        [SerializeField] private Sprite _foreground;

        [MenuItem("BastionMarch/Assets/Generate Module Visual Pair")]
        private static void Open()
        {
            var window = GetWindow<ModuleVisualPairWindow>("Module Visual Pair");
            if (window._body == null)
                window._body = AssetDatabase.LoadAssetAtPath<Sprite>(TechnicalSpriteTools.SamplePath);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("Creates a profile and populated prefab. Existing files are never overwritten. " +
                "The catalog and scene are not changed. All layers use the full module canvas.", MessageType.Info);
            _definitionId = EditorGUILayout.TextField("Definition Id", _definitionId);
            _body = (Sprite)EditorGUILayout.ObjectField("Body", _body, typeof(Sprite), false);
            _equipment = (Sprite)EditorGUILayout.ObjectField("Equipment", _equipment, typeof(Sprite), false);
            _foreground = (Sprite)EditorGUILayout.ObjectField("Foreground", _foreground, typeof(Sprite), false);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Generate or validate existing pair"))
                    Run(true);
                if (GUILayout.Button("Validate existing pair"))
                    Run(false);
            }
        }

        private void Run(bool generate)
        {
            try
            {
                string profiles = TechnicalVisualProfileTools.SampleFolder;
                string prefabs = LayeredModuleTemplateTools.PrefabFolder;
                if (generate)
                {
                    bool created = ModuleVisualPairTools.EnsurePair(profiles, prefabs, _definitionId,
                        _body, _equipment, _foreground);
                    Debug.Log(created ? "Created module visual pair: " + _definitionId :
                        "Module visual pair already exists; no changes made.");
                    Selection.activeObject = AssetDatabase.LoadAssetAtPath<ModuleVisualProfile>(
                        profiles + "/" + ModuleVisualPairTools.ProfileName(_definitionId));
                }
                else
                {
                    ModuleVisualPairTools.ValidatePair(profiles, prefabs, _definitionId,
                        _body, _equipment, _foreground);
                    Debug.Log("BastionMarch module visual pair validation passed.");
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("Module visual pair operation failed: " + exception.Message);
            }
        }
    }
}
