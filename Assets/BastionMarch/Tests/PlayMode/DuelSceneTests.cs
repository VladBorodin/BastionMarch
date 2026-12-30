#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class DuelSceneTests : RangeSceneTest<BastionDuel>
    {
        protected override string Name => "BastionDuel";
        protected override bool Ready => View.Ready;
        private const double Phase = BastionDuel.PhaseSeconds;

        [UnityTest]
        public IEnumerator InputLocksUntilOneReactionPhaseAndFreePauseDoesNotAdvanceTime()
        {
            var r = View.Range;
            Assert.That(View.Planning, Is.True);
            Press("dMore");
            Press("dGo");
            Press("dUpper");
            Assert.That(r.Reports, Is.Empty);
            Press("dIssue");
            Assert.That(r.West.Aim, Is.EqualTo(DuelAim.Upper));
            Assert.That(r.West.Moved, Is.Positive);
            Assert.That(r.East.Moved, Is.Positive);
            Assert.That(View.Issue() || View.Restart(), Is.False);
            View.AdvancePlayback(Phase*1.25);
            Press("dPause");
            float moment = View.Progress;
            var token = r.Time;
            Assert.That(Command("dGo").interactable || Command("dIssue").interactable, Is.False);
            Press("dView");
            Press("dLanguage");
            yield return null;
            View.AdvancePlayback(50);
            Assert.That(View.Progress, Is.EqualTo(moment));
            Assert.That(r.Time, Is.SameAs(token));
            Assert.That(View.Interrupt() || View.Plan(2, MarchOrder.Hold, DuelAim.Hold), Is.False);
            Press("dPause");
            Press("dIssue");
            Assert.That(r.Interrupting, Is.True);
            Assert.That(View.Interrupt(), Is.False);
            View.AdvancePlayback(Phase);
            Assert.That(r.Last.Interrupted, Is.True);
            Assert.That(View.Playing && !View.Planning, Is.True);
            Assert.That(View.Plan(8, MarchOrder.Hold, DuelAim.Gun), Is.False);
            View.AdvancePlayback(50);
            Assert.That(View.Planning, Is.True);
            Assert.That(r.Reports.Count, Is.EqualTo(3));
            Assert.That(r.Last.Planned, Is.EqualTo(9));
            Assert.That(r.InFlight, Is.EqualTo(2));
            Assert.That(r.West.Rounds, Is.EqualTo(7));
            Press("dLength");
            Press("dLength");
            Press("dHold");
            Press("dSafe");
            Assert.That(View.Duration, Is.EqualTo(1));
            Press("dIssue");
            Assert.That(View.CanInterrupt, Is.False);
            View.AdvancePlayback(2);
            Assert.That(r.Last.Turn, Is.EqualTo(2));
            Assert.That(r.Last.Phase, Is.EqualTo(1));
            Assert.That(r.Last.WestTask, Is.EqualTo(DuelTask.Reload));
            Assert.That(r.West.Rounds, Is.EqualTo(7));
            Assert.That(r.Reports.Count, Is.EqualTo(4));
            Press("dReset");
            Assert.That(View.Range.Reports, Is.Empty);
            Assert.That(View.Range.West.Rounds, Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator FlightAndScarsAreVisibleAndSurviveCameraChanges()
        {
            Assert.That(View.Issue(), Is.True);
            View.AdvancePlayback(2.25*Phase);
            Assert.That(View.VisibleShells, Is.Zero);
            View.AdvancePlayback(.17*Phase);
            Assert.That(View.VisibleShells, Is.EqualTo(2));
            var shot = View.Range.Last;
            Assert.That(shot.Traces.Count, Is.EqualTo(2));
            Assert.That(View.GetComponentsInChildren<Transform>().Count(t=>t.name.StartsWith("Duel tracer")), Is.Positive);
            View.AdvancePlayback(1.58*Phase+.78*Phase);
            var hit = View.Range.Last;
            Assert.That(hit.Phase, Is.EqualTo(5));
            Assert.That(hit.Traces.Any(x=>x.Contact), Is.True);
            Assert.That(hit.Traces.Count(x=>x.Resolved && x.Contact), Is.EqualTo(2));
            Assert.That(View.VisibleShells, Is.EqualTo(View.Range.InFlight));
            View.TogglePause();
            View.SetView(1);
            View.ToggleHud();
            yield return null;
            Assert.That(View.GetComponentsInChildren<Transform>().Any(t=>t.name=="Duel dent"), Is.True);
            Assert.That(View.Range.West.GunCondition, Is.LessThan(100));
            Assert.That(View.Range.Last, Is.SameAs(hit));
            View.ToggleHud();
            View.TogglePause();
            View.ChangeSpeed();
            View.AdvancePlayback(2*Phase);
            Assert.That(View.Planning, Is.True);
            Assert.That(View.Range.Reports.Count, Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator AmbiguousFlightStopsAtTheLastConfirmedPoint()
        {
            View.Plan(12, MarchOrder.Reverse, DuelAim.Gun);
            View.Issue();
            View.AdvancePlayback(9.78*Phase);
            var report = View.Range.Last;
            Assert.That(report.Phase, Is.EqualTo(10));
            var lost = report.Traces.Single(x=>!x.Resolved);
            Assert.That(lost.End, Is.EqualTo(lost.Start));
            Assert.That(lost.Contact, Is.False);
            Assert.That(View.VisibleShells, Is.EqualTo(report.Traces.Count(x=>x.Resolved && !x.Contact)));
            View.TogglePause();
            yield return null;
            Assert.That(View.Range.Last, Is.SameAs(report));
        }

        [UnityTest]
        public IEnumerator ExistingDuelRoutesRepairsThroughTheSameCommandWindow()
        {
            var west = View.Range.West;
            Assert.That(west.Control, Is.Not.Null);
            Assert.That(Command("dRepair").interactable, Is.False);
            for (int i=0; i<24 && !Command("dRepair").interactable; i++)
            {
                Assert.That(View.Plan(1, MarchOrder.Hold, DuelAim.Gun), Is.True);
                Press("dIssue");
                Assert.That(View.ToggleGunPriority(), Is.False);
                View.AdvancePlayback(Phase*1.1);
            }
            Press("dRepair");
            Assert.That(west.Control.PriorityId, Is.EqualTo(west.Equipment.Gun.Id));
            Press("dRepair");
            Assert.That(west.Control.PriorityId, Is.Null);
            for (int i=0; i<3; i++)
            {
                Assert.That(View.Plan(12, MarchOrder.Hold, DuelAim.Gun), Is.True);
                Press("dIssue");
                View.AdvancePlayback(13*Phase);
            }
            Assert.That(View.Range.Reports.Any(p=>p.WestControl.State==DamageControlState.Patched), Is.True);
            Assert.That(west.Control.Kits, Is.LessThan(3));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RecordLocalizedPhasesAndInspectTheHit()
        {
            string path = Evidence("Duel");
            IEnumerator Frame(string label, int w=1920, int h=1080) =>
                ShowcaseRecording.Frame(View.ViewCamera, path, label, w, h);
            float scale = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                foreach (string language in new[] { "en", "ru" })
                {
                    BastionTexts.TrySetLanguage(language);
                    yield return null;
                    foreach (var t in View.GetComponentsInChildren<Text>())
                        Assert.That(t.text, Is.Not.Empty.And.Not.Contains("duel.").And.Not.Contains("{"), t.name);
                }
                yield return Frame("01-duel");
                Press("dIssue");
                View.AdvancePlayback(2.43*Phase);
                yield return Frame("02-salvo");
                View.SetView(3);
                View.AdvancePlayback(.25*Phase);
                yield return Frame("03-flight");
                View.AdvancePlayback(2.04*Phase);
                View.SetView(1);
                yield return Frame("04-hit");
                View.SetView(0);
                Press("dIssue");
                View.AdvancePlayback(5*Phase);
                Assert.That(View.Range.Reports.Count, Is.EqualTo(6));
                yield return Frame("05-new-orders");
                View.SetView(2);
                Press("dLanguage");
                yield return null;
                yield return Frame("06-opponent-en",1366,768);
            }
            finally { Time.timeScale = scale; }
            if (!Recording) yield break;
            yield return ShowcaseRecording.Record(View.ViewCamera, Path.Combine(path,"Duel.mp4"), 32,
                ()=>View.Restart(), frame =>
                {
                    switch (frame)
                    {
                        case 45: View.Issue(); break;
                        case 135: View.SetView(3); break;
                        case 201: View.Interrupt(); break;
                        case 218: View.SetView(1); break;
                        case 276: View.SetView(0); break;
                        case 305: View.Plan(8, MarchOrder.Forward, DuelAim.Gun); break;
                        case 329: View.Issue(); break;
                        case 478: View.SetView(2); break;
                        case 566: View.SetView(3); break;
                        case 615: View.TogglePause(); break;
                        case 670: View.TogglePause(); break;
                        case 737: View.SetView(0); break;
                        case 760:
                            View.Plan(4, MarchOrder.Hold, DuelAim.Upper);
                            View.Issue();
                            break;
                    }
                });
        }
    }
}
#endif
