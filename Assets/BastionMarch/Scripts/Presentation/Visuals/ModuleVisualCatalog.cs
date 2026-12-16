using System;
using System.Collections.Generic;
using UnityEngine;

namespace BastionMarch.Presentation.Visuals
{
    /// <summary>
    /// Sparse, presentation-only mapping. Missing, invalid and ambiguous
    /// matches are unavailable; callers may keep the existing technical view.
    /// </summary>
    [CreateAssetMenu(
        fileName = "ModuleVisualCatalog",
        menuName = "BastionMarch/Presentation/Module Visual Catalog")]
    public sealed class ModuleVisualCatalog : ScriptableObject
    {
        [SerializeField]
        private ModuleVisualProfile[] _profiles = Array.Empty<ModuleVisualProfile>();

        public bool TryGet(string definitionId, out ModuleVisualProfile profile)
        {
            profile = null;
            if (string.IsNullOrWhiteSpace(definitionId) || _profiles == null)
                return false;

            ModuleVisualProfile match = null;
            // No cached index: serialized asset edits must be visible immediately.
            foreach (ModuleVisualProfile candidate in _profiles)
            {
                if (candidate == null || !string.Equals(
                        candidate.DefinitionId, definitionId, StringComparison.Ordinal))
                    continue;

                // A duplicate is ambiguous even if one of the entries is invalid.
                if (match != null)
                    return false;

                match = candidate;
            }

            if (match == null || !match.IsValid)
                return false;

            profile = match;
            return true;
        }

        /// <summary>
        /// Read-only diagnostics. An empty catalog is a valid technical fallback.
        /// </summary>
        public IReadOnlyList<string> GetValidationIssues()
        {
            var issues = new List<string>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (_profiles == null)
            {
                issues.Add("Profile array is missing.");
                return issues.AsReadOnly();
            }

            for (int i = 0; i < _profiles.Length; i++)
            {
                ModuleVisualProfile profile = _profiles[i];
                string prefix = $"Profile[{i}]: ";
                if (profile == null)
                {
                    issues.Add(prefix + "Profile reference is missing.");
                    continue;
                }

                string id = profile.DefinitionId;
                if (string.IsNullOrWhiteSpace(id))
                    issues.Add(prefix + "DefinitionId is empty.");
                else if (!ids.Add(id))
                    issues.Add(prefix + $"Duplicate DefinitionId '{id}'.");

                if (profile.Body == null)
                    issues.Add(prefix + "Body sprite is missing.");
            }

            return issues.AsReadOnly();
        }
    }
}
