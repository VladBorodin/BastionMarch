using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionArmorContourTests
    {
        private static readonly ArmorLayerDefinition Plate = new ArmorLayerDefinition("test.base", 50, 20, 10, 5);
        private static BastionHullFace Top(int x) => new BastionHullFace(new GridPosition(x, 0), GridDirection.Up);

        // A three-cell horizontal terrace with a two-deck riser.
        private static Bastion Step(bool mirrorX = false, bool mirrorY = false)
        {
            var cells = new BastionHullMask(4, 3).EnumerateCells()
                .Where(cell => cell.X == (mirrorX ? 3 : 0) || cell.Deck == (mirrorY ? 2 : 0));
            var hull = new Bastion("Step", 4, 3, new BastionHullMask(4, 3, cells));
            Assert.That(hull.TryConfigureBaseArmor(Plate), Is.True);
            return hull;
        }

        [TestCase(ArmorSlopeProfile.Square, 0, 0, 0)]
        [TestCase(ArmorSlopeProfile.Compact, 1, 1, 2)]
        [TestCase(ArmorSlopeProfile.Balanced, 2, 2, 4)]
        [TestCase(ArmorSlopeProfile.Extended, 3, 2, 5)]
        public void ProfilesBridgeTheSameTerraceWithoutRemovingOrAddingCells(ArmorSlopeProfile profile,
            int run, int rise, int faces)
        {
            var hull = Step();
            var preview = BastionArmorContour.Build(hull, profile);
            Assert.That(preview.Profile, Is.EqualTo(profile));
            Assert.That(preview.HasBaseArmor, Is.True);
            Assert.That(preview.Issues, Is.Empty);
            Assert.That(hull.CompartmentCount, Is.EqualTo(6));
            Assert.That(hull.ModuleCount, Is.Zero);
            Assert.That(hull.ExteriorAttachmentCount, Is.Zero);
            Assert.That(preview.SlopedPanelCount, Is.EqualTo(faces == 0 ? 0 : 1));
            Assert.That(preview.AddedSectionArea, Is.EqualTo(run * rise / 2m));
            Assert.That(preview.Panels.SelectMany(p => p.Faces), Is.EquivalentTo(hull.HullMask.EnumerateExteriorFaces()));
            if (faces == 0) return;
            var slope = preview.Panels.Single(p => p.IsSloped);
            Assert.That(slope.Faces.Count, Is.EqualTo(faces));
            Assert.That(Math.Abs(slope.X2 - slope.X1), Is.EqualTo(run));
            Assert.That(Math.Abs(slope.Y2 - slope.Y1), Is.EqualTo(rise));
            Assert.That(slope.InclinationDegrees(3m, 2m),
                Is.EqualTo(Math.Atan2(2 * rise, 3 * run) * 180 / Math.PI).Within(1e-8));
            Assert.Throws<ArgumentOutOfRangeException>(() => slope.InclinationDegrees(0m, 1m));
            Assert.Throws<NotSupportedException>(() => ((IList<BastionHullFace>)slope.Faces).Clear());
            foreach (var face in slope.Faces)
            {
                Assert.That(hull.TryGetBaseArmor(face, out var armor), Is.True);
                Assert.That(armor.IsIntact, Is.True);
            }
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void MirrorKeepsTheSameWedgeOnEitherSideAndUnderTheHull(bool mirrorX, bool mirrorY)
        {
            var contour = BastionArmorContour.Build(Step(mirrorX, mirrorY), ArmorSlopeProfile.Extended);
            var slope = contour.Panels.Single(p => p.IsSloped);
            Assert.That(contour.AddedSectionArea, Is.EqualTo(3m));
            Assert.That(slope.X1 + slope.X2, Is.EqualTo(mirrorX ? 3 : 5));
            Assert.That(slope.Y1 + slope.Y2, Is.EqualTo(mirrorY ? 2 : 4));
            Assert.That(slope.Faces.Count, Is.EqualTo(5));
        }

        [Test]
        public void LocalTransitionsOverrideTheAutomaticProfileAndKeepIndependentRoofSpace()
        {
            var cells = new BastionHullMask(7, 3).EnumerateCells()
                .Where(cell => cell.X == 3 || cell.Deck == 0);
            var hull = new Bastion("Twin steps", 7, 3, new BastionHullMask(7, 3, cells));
            var left = new ArmorTransition(new GridPosition(3, 1), 0, 0);
            var right = new ArmorTransition(new GridPosition(4, 1), 2, 1);
            Assert.That(BastionArmorContour.Build(hull).SlopedPanelCount, Is.EqualTo(2));
            var manual = BastionArmorContour.Build(hull, ArmorSlopeProfile.Extended, new[] { right, left });
            Assert.That(manual.Issues, Is.Empty);
            var slope = manual.Panels.Single(p => p.IsSloped);
            Assert.That((slope.X1, slope.Y1, slope.X2, slope.Y2), Is.EqualTo((4m, 2m, 6m, 1m)));
            Assert.That(slope.InclinationDegrees(1m, 1m), Is.EqualTo(26.565).Within(0.001));
            Assert.That(slope.InclinationDegrees(1m, 2m), Is.EqualTo(45).Within(0.001));

            var other = BastionArmorContour.Build(hull, ArmorSlopeProfile.Square,
                new[] { new ArmorTransition(left.Corner, 1, 2) });
            Assert.That(other.Issues, Is.Empty);
            var steep = other.Panels.Single(p => p.IsSloped);
            Assert.That((steep.X1, steep.Y1, steep.X2, steep.Y2), Is.EqualTo((2m, 1m, 3m, 3m)));
            Assert.That(steep.InclinationDegrees(1m, 1m), Is.EqualTo(63.435).Within(0.001));
        }

        [TestCase(0, 1, ArmorContourIssueCode.InvalidTransition)]
        [TestCase(1, -1, ArmorContourIssueCode.InvalidTransition)]
        [TestCase(4, 1, ArmorContourIssueCode.InvalidTransition)]
        [TestCase(1, 3, ArmorContourIssueCode.TransitionBlocked)]
        public void InvalidDimensionsAreNeverReplacedWithAnAutomaticSlope(int run, int rise,
            ArmorContourIssueCode code)
        {
            var corner = new GridPosition(1, 1);
            var contour = BastionArmorContour.Build(Step(), transitions: new[] { new ArmorTransition(corner, run, rise) });
            Assert.That(contour.SlopedPanelCount, Is.Zero);
            var issue = contour.Issues.Single();
            Assert.That(issue.Code, Is.EqualTo(code));
            Assert.That(issue.IsError, Is.True);
            Assert.That(issue.Corner, Is.EqualTo(corner));
        }

        [Test]
        public void DuplicateAndOrphanedCornersBlockApplicationRegardlessOfInputOrder()
        {
            var old = new ArmorTransition(new GridPosition(3, 3), 0, 0);
            var a = new ArmorTransition(new GridPosition(1, 1), 2, 1);
            var b = new ArmorTransition(a.Corner, 1, 2);
            foreach (var list in new[] { new[] { old, a, b }, new[] { b, a, old } })
            {
                var contour = BastionArmorContour.Build(Step(), transitions: list);
                Assert.That(contour.SlopedPanelCount, Is.Zero);
                Assert.That(contour.Issues.Select(i => i.Code), Is.EqualTo(new[]
                    { ArmorContourIssueCode.DuplicateTransition, ArmorContourIssueCode.MissingCorner }));
                Assert.That(contour.Issues.All(i => i.IsError), Is.True);
            }
        }

        [Test]
        public void TheSameHatchShortensAnAutomaticSlopeButBlocksAnExactRequest()
        {
            var hull = Step();
            var hatch = new BastionExteriorOpening(Guid.NewGuid(), Top(2), BastionExteriorOpeningType.Hatch, 0.1m, 0.9m);
            Assert.That(hull.TryInstallExteriorOpening(hatch), Is.True);
            var corner = new GridPosition(1, 1);
            var request = new ArmorTransition(corner, 2, 1);
            var blocked = BastionArmorContour.Build(hull, transitions: new[] { request });
            Assert.That(blocked.Issues.Single(i => i.IsError).Code, Is.EqualTo(ArmorContourIssueCode.TransitionBlocked));
            Assert.That(blocked.Issues.Single(i => !i.IsError).Face, Is.EqualTo(hatch.Face));
            Assert.That(blocked.SlopedPanelCount, Is.Zero);
            Assert.That(BastionArmorContour.Build(hull).SlopedPanelCount, Is.EqualTo(1));
            var shortPanel = BastionArmorContour.Build(hull, transitions: new[] { new ArmorTransition(corner, 1, 1) });
            Assert.That(shortPanel.AddedSectionArea, Is.EqualTo(0.5m));
            Assert.That(shortPanel.Issues, Is.Empty);
        }

        [Test]
        public void EverySmallMaskPartitionsOriginalFacesIntoClosedOrientedLoops()
        {
            // Includes holes, isolated cells, diagonal-only contact and reentrant bays.
            var rectangle = new BastionHullMask(3, 3).EnumerateCells().ToArray();
            for (int mask = 1; mask < 512; mask++)
            {
                var cells = rectangle.Where((_, i) => (mask & (1 << i)) != 0);
                var hull = new Bastion("Shape", 3, 3, new BastionHullMask(3, 3, cells));
                var contour = BastionArmorContour.Build(hull, ArmorSlopeProfile.Extended, Array.Empty<ArmorTransition>());
                var remaining = new HashSet<BastionHullFace>(hull.HullMask.EnumerateExteriorFaces());
                decimal twiceArea = 0;
                foreach (var loop in contour.Panels.GroupBy(p => p.LoopIndex))
                {
                    var previous = loop.Last();
                    foreach (var panel in loop)
                    {
                        if (panel.X1 != previous.X2 || panel.Y1 != previous.Y2)
                            Assert.Fail("Open loop on mask " + mask);
                        foreach (var face in panel.Faces)
                            if (!remaining.Remove(face)) Assert.Fail("Repeated or foreign face on mask " + mask);
                        twiceArea += panel.Y1 * panel.X2 - panel.X1 * panel.Y2;
                        previous = panel;
                    }
                }
                Assert.That(remaining, Is.Empty, "mask " + mask);
                Assert.That(twiceArea / 2m, Is.EqualTo(hull.CompartmentCount + contour.AddedSectionArea), "mask " + mask);
            }
        }

        [Test]
        public void NoSmoothingInsideAClosedCavityOrAcrossANarrowBay()
        {
            var cells = new BastionHullMask(4, 3).EnumerateCells()
                .Where(c => !(c.X == 1 && c.Deck == 1) && !(c.X == 2 && c.Deck == 2));
            var hull = new Bastion("Opening", 4, 3, new BastionHullMask(4, 3, cells));
            Assert.That(BastionArmorContour.Build(hull).SlopedPanelCount, Is.Zero);
        }

        [Test]
        public void HatchShortensOnlyTheAffectedRunAndNeverTurnsIntoASlopedOpening()
        {
            var hull = Step();
            var before = BastionArmorContour.Build(hull);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), Top(2), BastionExteriorOpeningType.Hatch, 0.1m, 0.9m);
            Assert.That(hull.TryInstallExteriorOpening(opening), Is.True);
            var revised = BastionArmorContour.Build(hull);
            Assert.That(revised.Panels.Single(p => p.Faces.Contains(Top(2))).IsSloped, Is.False);
            Assert.That(revised.AddedSectionArea, Is.EqualTo(1m));
            Assert.That(before.AddedSectionArea, Is.EqualTo(2m));
            Assert.That(revised.Issues.Single().Code, Is.EqualTo(ArmorContourIssueCode.Opening));
            Assert.That(revised.Issues.Single().Cell, Is.EqualTo(Top(2).Cell));
            Assert.That(hull.TryRemoveExteriorOpening(opening.Id, out _), Is.True);
            Assert.That(BastionArmorContour.Build(hull).AddedSectionArea, Is.EqualTo(2m));
        }

        [Test]
        public void ProtectedSeamsAndAnUnoccupiedTurretSocketStayFlat()
        {
            var hull = Step();
            var face = Top(1);
            Assert.That(hull.TryInstallAdditionalArmorPlate(face, Plate), Is.True);
            CheckBlocked(hull, ArmorContourIssueCode.AdditionalPlate);
            Assert.That(hull.TryRemoveAdditionalArmorPlate(face, out _), Is.True);
            Assert.That(hull.TryApplyBaseArmorDamage(face, 50, out _), Is.True);
            CheckBlocked(hull, ArmorContourIssueCode.DamagedArmor);
            Assert.That(hull.TryInstallEmergencySeal(face, 10, out _), Is.True);
            CheckBlocked(hull, ArmorContourIssueCode.EmergencySeal);

            var other = Step();
            var station = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.CrewedTurretStation);
            Assert.That(other.TryInstallModule(station, face.Cell).IsSuccess, Is.True);
            CheckBlocked(other, ArmorContourIssueCode.Socket);
        }

        private static void CheckBlocked(Bastion hull, ArmorContourIssueCode code)
        {
            var contour = BastionArmorContour.Build(hull);
            Assert.That(contour.SlopedPanelCount, Is.Zero);
            Assert.That(contour.Issues.Single().Code, Is.EqualTo(code));
            Assert.That(contour.Issues.Single().IsError, Is.False);
        }

        [Test]
        public void AttachmentFacesAndRemoteGeometryAreIndependentObstacles()
        {
            var hull = Step();
            var mount = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Top(1) });
            Assert.That(hull.TryInstallExteriorAttachment(mount), Is.True);
            CheckBlocked(hull, ArmorContourIssueCode.Attachment);
            Assert.That(hull.TryRemoveExteriorAttachment(mount.Id, out _), Is.True);
            var box = new BastionAttachmentLocalBounds(1.75m, 1.75m, 2m, 2m);
            var outside = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Top(3) },
                Array.Empty<BastionAttachmentLocalBounds>(), new[] { box });
            Assert.That(hull.TryInstallExteriorAttachment(outside), Is.True);
            var reduced = BastionArmorContour.Build(hull);
            Assert.That(reduced.Issues.Single().Code, Is.EqualTo(ArmorContourIssueCode.InsufficientClearance));
            Assert.That(reduced.AddedSectionArea, Is.EqualTo(1m));
            Assert.That(BastionArmorContour.Build(hull, ArmorSlopeProfile.Compact).Issues, Is.Empty);
        }

        [Test]
        public void DesignReportCarriesTheRequestedContourAndKeepsGeometryWarningsSeparate()
        {
            var hull = Step();
            Assert.That(hull.TryInstallAdditionalArmorPlate(Top(1), Plate), Is.True);
            var square = BastionDesignValidator.Assess(hull, profile: ArmorSlopeProfile.Square);
            var report = BastionDesignValidator.Assess(hull, profile: ArmorSlopeProfile.Extended);
            Assert.That(report.Contour.Profile, Is.EqualTo(ArmorSlopeProfile.Extended));
            Assert.That(square.Contour.Issues, Is.Empty);
            var issue = report.Issues.Single(i => i.Code == BastionDesignIssueCode.ArmorContour);
            Assert.That(issue.Severity, Is.EqualTo(BastionDesignSeverity.Warning));
            Assert.That(issue.Cell, Is.EqualTo(Top(1).Cell));
            Assert.That(report.Issues.Any(i => i.Code == BastionDesignIssueCode.MissingShaft), Is.True);
        }

        [Test]
        public void OversizePreviewIsExplicitAndDoesNotEnumerateAnUnboundedGrid()
        {
            var hull = new Bastion("Huge", int.MaxValue, 1);
            var contour = BastionArmorContour.Build(hull);
            Assert.That(contour.Issues.Single().IsError, Is.True);
            Assert.That(contour.Panels, Is.Empty);
            Assert.That(ArmorContourProbe.Trace(contour, 0, 0, 1, 1, 1, 1).Contact,
                Is.EqualTo(ArmorContourContact.PreviewUnavailable));
            Assert.Throws<ArgumentOutOfRangeException>(() => BastionArmorContour.Build(hull, (ArmorSlopeProfile)99));
        }

        [Test]
        public void ProbeDistinguishesThePreviewFromTheLiveSquareMask()
        {
            var hull = Step();
            var square = BastionArmorContour.Build(hull, ArmorSlopeProfile.Square);
            var inclined = BastionArmorContour.Build(hull);
            ArmorContourProbe Probe(BastionArmorContour contour) =>
                ArmorContourProbe.Trace(contour, 5m, 1.5m, 0m, 1.5m, 3m, 2m);
            var flat = Probe(square);
            var slope = Probe(inclined);
            Assert.That(flat.Fraction, Is.EqualTo(0.8m));
            Assert.That(flat.AngleFromNormalDegrees, Is.Zero);
            Assert.That(slope.Fraction, Is.EqualTo(0.5m));
            Assert.That(slope.Contact, Is.EqualTo(ArmorContourContact.Crossing));
            Assert.That(slope.Direction, Is.EqualTo(ArmorExteriorContactDirection.Inward));
            Assert.That(slope.AngleFromNormalDegrees, Is.EqualTo(56.30993247d).Within(1e-7));
            Assert.That(slope.Panel.IsSloped, Is.True);
            var exiting = ArmorContourProbe.Trace(inclined, 0.5m, 1.5m, 5m, 1.5m, 1m, 1m);
            Assert.That(exiting.Direction, Is.EqualTo(ArmorExteriorContactDirection.Outward));
            Assert.That(exiting.AngleFromNormalDegrees, Is.EqualTo(45d).Within(1e-8));
            Assert.That(hull.TryGetBaseArmor(Top(1), out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
        }

        [Test]
        public void ASeamOrGrazingRayHasNoInventedNormal()
        {
            var contour = BastionArmorContour.Build(Step());
            var miss = ArmorContourProbe.Trace(contour, 6, 2, 3, 2, 1, 1);
            Assert.That(miss.Contact, Is.EqualTo(ArmorContourContact.Miss));
            var seam = ArmorContourProbe.Trace(contour, 2, 4, 0, 2, 1, 1);
            Assert.That(seam.Contact, Is.EqualTo(ArmorContourContact.Touch));
            Assert.That(seam.AngleFromNormalDegrees, Is.Null);
            var along = ArmorContourProbe.Trace(contour, 2.75m, 1.25m, 1.25m, 2.75m, 1, 1);
            Assert.That(along.Contact, Is.EqualTo(ArmorContourContact.Collinear));
            Assert.That(along.Panel, Is.Null);
            Assert.That(ArmorContourProbe.Trace(contour, 1, 1, 1, 1, 1, 1).Contact,
                Is.EqualTo(ArmorContourContact.GeometryInvalid));
        }
    }
}
