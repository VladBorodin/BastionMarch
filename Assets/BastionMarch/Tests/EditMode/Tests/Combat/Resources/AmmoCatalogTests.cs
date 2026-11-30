using System;
using BastionMarch.Simulation.Combat.Resources;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class AmmoCatalogTests
    {
        [Test]
        public void CatalogFindsBothRoundDefinitionAndSupplyPackage()
        {
            AmmunitionDefinition ammo = CreateAmmo();
            AmmoPackageDefinition package = CreatePackage(ammo);
            var catalog = new AmmoCatalog(
                new[] { ammo },
                new[] { package });

            Assert.That(catalog.TryGetAmmunition(ammo.Id, out var actualAmmo), Is.True);
            Assert.That(actualAmmo, Is.SameAs(ammo));
            Assert.That(catalog.GetRequiredPackage(package.Id), Is.SameAs(package));
            Assert.That(catalog.TryGetPackage("missing", out _), Is.False);
            Assert.That(catalog.Ammunition.Count, Is.EqualTo(1));
            Assert.That(catalog.Packages.Count, Is.EqualTo(1));
        }

        [Test]
        public void DuplicateAmmunitionIdIsRejected()
        {
            AmmunitionDefinition first = CreateAmmo();
            AmmunitionDefinition duplicate = CreateAmmo();

            Assert.Throws<ArgumentException>(() =>
                new AmmoCatalog(new[] { first, duplicate },
                    Array.Empty<AmmoPackageDefinition>()));
        }

        [Test]
        public void DuplicatePackageIdIsRejected()
        {
            AmmunitionDefinition ammo = CreateAmmo();

            Assert.Throws<ArgumentException>(() =>
                new AmmoCatalog(new[] { ammo },
                    new[] { CreatePackage(ammo), CreatePackage(ammo) }));
        }

        [Test]
        public void PackageMustReferenceRegisteredCanonicalAmmunition()
        {
            AmmunitionDefinition registered = CreateAmmo();
            AmmunitionDefinition differentInstanceWithSameId = CreateAmmo();
            AmmoPackageDefinition package = CreatePackage(differentInstanceWithSameId);

            Assert.Throws<ArgumentException>(() =>
                new AmmoCatalog(new[] { registered }, new[] { package }));
            Assert.Throws<ArgumentException>(() =>
                new AmmoCatalog(Array.Empty<AmmunitionDefinition>(), new[] { package }));
        }

        [Test]
        public void NullCollectionsOrEntriesAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new AmmoCatalog(null, Array.Empty<AmmoPackageDefinition>()));
            Assert.Throws<ArgumentNullException>(() =>
                new AmmoCatalog(Array.Empty<AmmunitionDefinition>(), null));
            Assert.Throws<ArgumentException>(() =>
                new AmmoCatalog(new AmmunitionDefinition[] { null },
                    Array.Empty<AmmoPackageDefinition>()));
        }

        [Test]
        public void FullPackageCannotHaveLessVolumeThanRoundsInside()
        {
            AmmunitionDefinition ammo = CreateAmmo();

            Assert.Throws<ArgumentException>(() =>
                new AmmoPackageDefinition(
                    "bad", ammo, 2000, 1, 30000, 1000, "belt-box"));
        }

        [Test]
        public void RoundAndPackageValidationRejectsInvalidPhysicalValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new AmmunitionDefinition("x", "caliber", 0m, 1, 0));
            Assert.Throws<ArgumentException>(() =>
                new AmmunitionDefinition(" ", "caliber", 1m, 1, 0));

            AmmunitionDefinition ammo = CreateAmmo();
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new AmmoPackageDefinition("x", ammo, 0, 8, 30000, 100, "belt-box"));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new AmmoPackageDefinition("x", ammo, 2000, -8, 30000, 100, "belt-box"));
            Assert.Throws<ArgumentException>(() =>
                new AmmoPackageDefinition("x", ammo, 2000, 8, 1, 100, "belt-box"));
        }

        private static AmmunitionDefinition CreateAmmo()
        {
            return new AmmunitionDefinition(
                "ammo.test", "caliber.test", 0.003m, 12, 1);
        }

        private static AmmoPackageDefinition CreatePackage(AmmunitionDefinition ammo)
        {
            return new AmmoPackageDefinition(
                "package.test", ammo, 2000, 8,
                fullPackageMassGrams: 28000, fullPackageCost: 2200,
                feedFormatId: "belt-box");
        }
    }
}
