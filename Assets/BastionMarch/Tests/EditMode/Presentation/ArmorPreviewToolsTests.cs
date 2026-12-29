using System.IO;
using System.Linq;
using System.Xml.Linq;
using BastionMarch.Presentation.EditorTools;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BastionMarch.Presentation.EditModeTests
{
    public sealed class ArmorPreviewToolsTests
    {
        [Test]
        public void WorkshopShowsConflictAtHatchAndAllowsRepairWithoutLosingTheChosenAngle()
        {
            var draft = new ArmorPreviewDraft();
            Assert.That(draft.Slopes, Is.EqualTo(10));
            Assert.That(draft.Angle(1m), Is.EqualTo(26.565).Within(0.001));
            draft.SetTransition(2, 1);
            draft.ToggleHatch();
            Assert.That(draft.HatchInstalled && draft.HasConflict, Is.True);
            Assert.That(draft.Slopes, Is.EqualTo(9));
            Assert.That(draft.Angle(1m), Is.Null);
            draft.ToggleHatch();
            Assert.That(draft.HasConflict, Is.False);
            Assert.That(draft.Angle(1.5m), Is.EqualTo(36.870).Within(0.001));
            draft.ToggleHatch();
            draft.UseProfile();
            Assert.That(draft.HasConflict, Is.False);
            Assert.That(draft.HatchInstalled, Is.True);
            Assert.That(draft.Slopes, Is.EqualTo(9));
        }

        [Test]
        public void WorkshopMeasuresIncidenceAtTheFirstVisibleSurface()
        {
            var draft = new ArmorPreviewDraft();
            var above = draft.Probe(ArmorProbeSide.Above, 1m).Value;
            var right = draft.Probe(ArmorProbeSide.Right, 1m).Value;
            Assert.That(above.OnSelectedPanel && right.OnSelectedPanel, Is.True);
            Assert.That(above.FromNormal, Is.EqualTo(26.565).Within(0.001));
            Assert.That(right.FromNormal, Is.EqualTo(63.435).Within(0.001));
            Assert.That(draft.Probe(ArmorProbeSide.Left, 1m).Value.OnSelectedPanel, Is.False);
            Assert.That(draft.Probe(ArmorProbeSide.Below, 1m).Value.FromNormal, Is.Null);
            Assert.That(draft.Probe(ArmorProbeSide.Above, 1.5m).Value.FromNormal, Is.EqualTo(36.870).Within(0.001));
            draft.ToggleHatch();
            Assert.That(draft.Probe(ArmorProbeSide.Right, 1m), Is.Null);
        }

        [Test]
        public void WorkshopKeepsPerCornerChoicesAcrossProfilesAndIsolatesWindows()
        {
            var draft = new ArmorPreviewDraft();
            draft.SetTransition(0, 0);
            draft.SelectCorner(5, 4);
            draft.SetTransition(3, 2);
            draft.SetProfile(0);
            Assert.That(draft.HasConflict, Is.False);
            Assert.That(draft.Slopes, Is.EqualTo(1));
            Assert.That(draft.Angle(1m), Is.EqualTo(33.690).Within(0.001));
            draft.SetProfile(3);
            draft.SelectCorner(20, 4);
            Assert.That(draft.Angle(1m), Is.Null);
            draft.UseProfile();
            Assert.That(draft.Angle(1m), Is.EqualTo(18.435).Within(0.001));
            Assert.That(new ArmorPreviewDraft().Angle(1m), Is.EqualTo(26.565).Within(0.001));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => draft.SelectCorner(5, 5));
        }

        [Test]
        public void PreviewExportsAllProfilesAndPreservesTheHatchWithoutChangingTheScene()
        {
            var scene = SceneManager.GetActiveScene();
            bool dirty = scene.isDirty;
            int count = SceneManager.sceneCount;
            string path = ArmorPreviewTools.Save();
            Debug.Log("Armor preview: " + path);
            Assert.That(Path.GetDirectoryName(path), Is.EqualTo(Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", "Library", "BastionMarch"))));
            Assert.That(ArmorPreviewTools.Save(), Is.EqualTo(path));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
            Assert.That(scene.isDirty, Is.EqualTo(dirty));

            var svg = XDocument.Load(path).Root;
            XNamespace ns = "http://www.w3.org/2000/svg";
            Assert.That(svg.Name, Is.EqualTo(ns + "svg"));
            XElement View(string id) => svg.Elements(ns + "g").Single(g => (string)g.Attribute("id") == id);
            foreach (string profile in new[] { "Square", "Compact", "Balanced", "Extended" })
            {
                var view = View(profile);
                Assert.That(view.Descendants(ns + "rect").Count(e => (string)e.Attribute("class") == "cell"),
                    Is.EqualTo(118), profile);
                var slopes = view.Descendants(ns + "line").Where(e => (string)e.Attribute("class") == "slope").ToArray();
                Assert.That(slopes.Length, Is.EqualTo((int)view.Attribute("data-slopes")), profile);
                Assert.That(view.Descendants(ns + "path").Count(e => (string)e.Attribute("class") == "source"),
                    Is.EqualTo(slopes.Length), profile);
                if (profile == "Square")
                    Assert.That(slopes, Is.Empty);
                else
                    Assert.That(slopes, Is.Not.Empty, profile);
                foreach (var slope in slopes)
                {
                    Assert.That((decimal)slope.Attribute("x1"), Is.Not.EqualTo((decimal)slope.Attribute("x2")));
                    Assert.That((decimal)slope.Attribute("y1"), Is.Not.EqualTo((decimal)slope.Attribute("y2")));
                }
            }

            Assert.That((int)View("clear").Attribute("data-target-slope"), Is.EqualTo(1));
            Assert.That((int)View("hatch").Attribute("data-target-slope"), Is.Zero);
            var angle = View("clear").Descendants(ns + "g").Single(g => (string)g.Attribute("class") == "inclination");
            Assert.That(angle.Elements(ns + "text").Select(t => t.Value), Is.EqualTo(new[] { "26,6°", "2:1" }));
            var marks = angle.Elements(ns + "path").Select(p => (string)p.Attribute("d")).ToArray();
            Assert.That(marks.Any(d => d.Contains("H")), Is.True, "Horizontal reference");
            Assert.That(marks.Any(d => d.Contains("A")), Is.True, "Angle arc");
            Assert.That(View("hatch").Descendants(ns + "g").Any(g => (string)g.Attribute("class") == "inclination"), Is.False);
        }
    }
}
