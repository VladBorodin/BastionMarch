using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Minimal validated lookup for immutable ammunition and full-package definitions.
    /// It does not own inventory or create actual rounds.
    /// </summary>
    public sealed class AmmoCatalog
    {
        private readonly Dictionary<string, AmmunitionDefinition> _ammoById;
        private readonly Dictionary<string, AmmoPackageDefinition> _packagesById;

        public IReadOnlyList<AmmunitionDefinition> Ammunition { get; }
        public IReadOnlyList<AmmoPackageDefinition> Packages { get; }

        public AmmoCatalog(
            IEnumerable<AmmunitionDefinition> ammunition,
            IEnumerable<AmmoPackageDefinition> packages)
        {
            if (ammunition == null)
                throw new ArgumentNullException(nameof(ammunition));
            if (packages == null)
                throw new ArgumentNullException(nameof(packages));

            _ammoById = new Dictionary<string, AmmunitionDefinition>(StringComparer.Ordinal);
            foreach (AmmunitionDefinition definition in ammunition)
            {
                if (definition == null)
                    throw new ArgumentException("Ammunition collection cannot contain null.", nameof(ammunition));
                if (_ammoById.ContainsKey(definition.Id))
                    throw new ArgumentException("Duplicate ammunition id.", nameof(ammunition));
                _ammoById.Add(definition.Id, definition);
            }

            _packagesById = new Dictionary<string, AmmoPackageDefinition>(StringComparer.Ordinal);
            foreach (AmmoPackageDefinition package in packages)
            {
                if (package == null)
                    throw new ArgumentException("Package collection cannot contain null.", nameof(packages));

                // A package must refer to the exact canonical definition in this catalog.
                if (!_ammoById.TryGetValue(package.Ammunition.Id, out AmmunitionDefinition registered) ||
                    !ReferenceEquals(registered, package.Ammunition))
                {
                    throw new ArgumentException("Package references unregistered ammunition definition.", nameof(packages));
                }

                if (_packagesById.ContainsKey(package.Id))
                    throw new ArgumentException("Duplicate package id.", nameof(packages));
                _packagesById.Add(package.Id, package);
            }

            Ammunition = new ReadOnlyCollection<AmmunitionDefinition>(
                _ammoById.Values.OrderBy(item => item.Id, StringComparer.Ordinal).ToList());
            Packages = new ReadOnlyCollection<AmmoPackageDefinition>(
                _packagesById.Values.OrderBy(item => item.Id, StringComparer.Ordinal).ToList());
        }

        public bool TryGetAmmunition(string id, out AmmunitionDefinition definition)
        {
            definition = null;
            return !string.IsNullOrWhiteSpace(id) && _ammoById.TryGetValue(id, out definition);
        }

        public bool TryGetPackage(string id, out AmmoPackageDefinition definition)
        {
            definition = null;
            return !string.IsNullOrWhiteSpace(id) && _packagesById.TryGetValue(id, out definition);
        }

        public AmmoPackageDefinition GetRequiredPackage(string id)
        {
            if (!TryGetPackage(id, out AmmoPackageDefinition definition))
                throw new KeyNotFoundException("Unknown package id: " + id);
            return definition;
        }
    }
}
