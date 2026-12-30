#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ArtilleryTests : RangeSceneTest<BastionArtillery>
    {
        protected override string Name => "BastionArtillery";
        protected override bool Ready => View.Ready;
        private const double Phase = BastionArtillery.PhaseSeconds;
        private RawImage Monitor => View.GetComponentsInChildren<RawImage>(true).Single(t=>t.name=="Optical picture");
        private bool OnScreen(string item) =>
            View.GetComponentsInChildren<Transform>().Any(t=>t.name==item && t.gameObject.activeInHierarchy);

        private void ConfirmOptics(bool visible)
        {
            Assert.That(Monitor.enabled, Is.EqualTo(visible));
            Assert.That(OnScreen("Optical relay"), Is.EqualTo(visible));
            Assert.That(OnScreen("Sighted hull"), Is.EqualTo(visible));
            Assert.That(OnScreen("Receiver idle"), Is.Not.EqualTo(visible));
            if (!visible) return;
            var camera = View.GetComponentsInChildren<Camera>().Single(c=>c.name=="Observer camera");
            Assert.That(camera.targetTexture, Is.SameAs(Monitor.texture));
            Assert.That(camera.targetTexture.IsCreated(), Is.True);
        }

        private static void CheckPixels(string path)
        {
            var frame = new Texture2D(2,2);
            try
            {
                Assert.That(frame.LoadImage(File.ReadAllBytes(Path.Combine(path,"01-battery.png"))), Is.True);
                int forecast = 0, sky = 0;
                // Only the middle of the plotting area. Exclude buttons,
                // crosshairs, ticks and labels. PNG origin is bottom left.
                for (int x=500; x<1300; x++)
                for (int y=285; y<395; y++)
                {
                    Color32 c = frame.GetPixel(x,y);
                    if (c.r>120 && c.g>80 && c.r>c.b+45) forecast++;
                }
                for (int x=1315; x<1820; x+=4)
                for (int y=860; y<915; y+=4)
                {
                    Color32 c = frame.GetPixel(x,y);
                    if (c.g>90 && c.b>85 && c.r<c.b+15) sky++;
                }
                Assert.That(forecast, Is.GreaterThan(120), "The forecast must reach the screen");
                Assert.That(sky, Is.GreaterThan(200), "Relay must show the sky above the target");
            }
            finally { UnityEngine.Object.Destroy(frame); }
        }

        [UnityTest]
        public IEnumerator ShotLoopIsInterruptibleAndPausedOrdersCannotReenterTheClock()
        {
            var r = View.Battle;
            Assert.That(r.EnemyEnabled, Is.False);
            var plot = View.GetComponentsInChildren<Graphic>().Single(t=>t.name=="Firing coordinates");
            var rect = plot.rectTransform;
            var position = RectTransformUtility.WorldToScreenPoint(View.ViewCamera,rect.TransformPoint(rect.rect.center));
            var input = new PointerEventData(EventSystem.current)
            {
                position = position,
                pointerPressRaycast = new RaycastResult { module=plot.canvas.GetComponent<GraphicRaycaster>() }
            };
            ExecuteEvents.Execute(plot.gameObject,input,ExecuteEvents.pointerDownHandler);
            Assert.That(View.Order.X, Is.EqualTo(800));
            Assert.That(View.SetAim(r.Own.Center), Is.True);
            Assert.That(View.Issue(), Is.False);
            Press("aFire");
            Assert.That(Command("aIssue").interactable, Is.True);
            Press("aFire");
            Press("aLock");
            Press("aAngle");
            Press("aZone");
            Assert.That(View.Order.Angle, Is.EqualTo(65));
            Assert.That(View.Order.Radius, Is.EqualTo(30));
            Press("aLoop");
            Press("aIssue");
            View.AdvancePlayback(13.45*Phase);
            Assert.That(r.Last.Turn, Is.EqualTo(2));
            Assert.That(r.Last.Phase, Is.EqualTo(2));
            Assert.That(r.Own.Shots, Is.EqualTo(3));
            Press("aPause");
            var token = r.Time;
            Assert.That(View.Restart(false) || View.Interrupt() || View.SetAim(777) || View.Defense(), Is.False);
            Press("aLang");
            Press("aView");
            yield return null;
            View.AdvancePlayback(110);
            Assert.That(r.Time, Is.SameAs(token));
            Press("aPause");
            Press("aIssue");
            Assert.That(View.Repeat, Is.False);
            View.AdvancePlayback(3*Phase);
            Assert.That(r.Last.Interrupted, Is.True);
            Assert.That(r.Tick, Is.EqualTo(15));
            Assert.That(View.Planning, Is.True);
            Press("aNew");
            yield return null;
            Assert.That(View.Battle.Tick, Is.Zero);
            Assert.That(View.Battle.Own.Shots, Is.Zero);
            ConfirmOptics(true);
        }

        [UnityTest]
        public IEnumerator RealTurretHitsStandDownTheCrewAndAllowPriorityOnlyDuringPlanning()
        {
            Assert.That(View.Restart(true, 24), Is.True);
            var own = View.Battle.Own;
            Press("aDefense");
            Press("aView");
            Press("aIssue");
            View.AdvancePlayback(12.1*Phase);
            Assert.That(own.Equipment.TurretPost.CurrentDurability, Is.EqualTo(61));
            Assert.That(own.Operable, Is.True);
            Assert.That(View.Plan(View.Order, 4), Is.True);
            Press("aIssue");
            View.AdvancePlayback(4.1*Phase);
            Assert.That(own.Operable, Is.False);
            Assert.That(OnScreen("Action stations"), Is.True);
            Assert.That(OnScreen("Mechanics badge"), Is.True);
            Assert.That(OnScreen("In cover 9"), Is.True);
            Assert.That(OnScreen("Inspection brackets"), Is.True);
            Assert.That(View.Selected, Is.SameAs(own.Equipment.TurretPost));
            Press("aPriority");
            Assert.That(own.PriorityId, Is.EqualTo(View.Selected.Id));
            Press("aPriority");
            Assert.That(own.PriorityId, Is.Null);
            Press("aNext");
            Press("aPriority");
            Assert.That(View.Plan(View.Order, 12), Is.True);
            Press("aIssue");
            Assert.That(View.Priority(), Is.False);
            var crew = View.GetComponentsInChildren<Transform>().Single(t=>t.name=="Emergency detail");
            var start = crew.localPosition;
            View.AdvancePlayback(.5*Phase);
            var middle = crew.localPosition;
            View.AdvancePlayback(.5*Phase);
            Assert.That(middle.x, Is.GreaterThan(start.x).And.LessThan(crew.localPosition.x));
            View.AdvancePlayback(7.42*Phase);
            Assert.That(own.Repair.State, Is.EqualTo(DamageControlState.Repairing));
            Assert.That(own.Shots, Is.EqualTo(3));
            View.AdvancePlayback(1.02*Phase);
            Assert.That(own.Repair.State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(own.Equipment.TurretPost.CurrentDurability, Is.EqualTo(36));
            Assert.That(OnScreen("In cover 9"), Is.False);
            Assert.That(OnScreen("Watch 9"), Is.True);
            View.AdvancePlayback(4*Phase);
            Assert.That(own.Shots, Is.EqualTo(4));
            Assert.That(own.PriorityId, Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RestartBlindsBothViewsAndScoutReportsArriveOnlyInSight()
        {
            ConfirmOptics(true);
            Press("aMode");
            yield return null;
            ConfirmOptics(false);
            Assert.That(View.Battle.Practice, Is.False);
            Assert.That(View.Restart(false, 24), Is.True);
            Press("aDefense");
            Assert.That(View.Battle.EnemyEnabled, Is.False);
            Assert.That(View.AimContact(), Is.False);
            Assert.That(View.SetAim(1180), Is.True);
            Press("aSend");
            Press("aFire");
            Press("aIssue");
            View.AdvancePlayback(9.1*Phase);
            ConfirmOptics(false);
            Assert.That(View.Patrol, Is.LessThan(1103));
            Press("aScout");
            View.AdvancePlayback(.85*Phase);
            ConfirmOptics(true);
            View.AdvancePlayback(3*Phase);
            Assert.That(View.FollowScout, Is.True);
            Press("aScout");
            Press("aLock");
            Assert.That(View.Order.X, Is.EqualTo(View.Battle.IdentifiedX));
            Assert.That(View.Order.Radius, Is.Zero);
            Press("aRecall");
            Press("aIssue");
            View.AdvancePlayback(3*Phase);
            Assert.That(View.Battle.IdentifiedX, Is.Null);
            ConfirmOptics(false);
            Press("aLang");
            View.ToggleHud();
            View.ToggleHud();
            yield return null;
            ConfirmOptics(false);
            View.AdvancePlayback(12*Phase);
            Assert.That(View.Battle.Intel.Patrol, Is.EqualTo(ScoutStatus.Ready));
            Assert.That(View.Battle.Intel.Heard, Is.False);
            Press("aDefense");
            Assert.That(View.Battle.EnemyEnabled, Is.True);
        }

        [UnityTest]
        public IEnumerator AcousticAreaCannotTurnOnTheMonitorOrChangeAnOrderInProgress()
        {
            Assert.That(View.Restart(false, 24), Is.True);
            Assert.That(View.Plan(new GunneryOrder(850), 12), Is.True);
            Press("aIssue");
            View.AdvancePlayback(5.25*Phase);
            Assert.That(View.Battle.Intel.Heard, Is.True);
            Assert.That(View.Battle.Intel.Visual, Is.False);
            Assert.That(View.AimContact(), Is.False);
            ConfirmOptics(false);
            View.AdvancePlayback(8*Phase);
            Press("aLock");
            Assert.That(View.Order.X, Is.EqualTo(1180));
            Assert.That(View.Order.Radius, Is.EqualTo(70));
            Assert.That(View.Battle.Intel.IdentifiedX, Is.Null);
            Press("aSend");
            Press("aFire");
            Press("aIssue");
            View.AdvancePlayback(12.1*Phase);
            ConfirmOptics(true);
            Assert.That(View.Order.Scout, Is.EqualTo(ScoutOrder.Keep));
            Press("aLock");
            Assert.That(View.Order.X, Is.EqualTo(1233));
            Assert.That(View.Order.Radius, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InspectLocalizedBatteryDamageAndVisualContact()
        {
            string path = Evidence("Artillery");
            IEnumerator Frame(string label, int w=1920, int h=1080) =>
                ShowcaseRecording.Frame(View.ViewCamera, path, label, w, h);
            float scale = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Assert.That(View.Restart(true,24), Is.True);
                foreach (string language in new[] { "en", "ru" })
                {
                    BastionTexts.TrySetLanguage(language);
                    yield return null;
                    foreach (var t in View.GetComponentsInChildren<Text>())
                        Assert.That(t.text, Is.Not.Empty.And.Not.Contains("arty.").And.Not.Contains("{"), t.name);
                }
                yield return Frame("01-battery");
                Press("aDefense");
                Press("aLoop");
                Press("aIssue");
                View.AdvancePlayback(2.15*Phase);
                yield return Frame("02-salvo");
                View.AdvancePlayback(8.74*Phase);
                yield return Frame("03-hit");
                Press("aView");
                View.AdvancePlayback(5.08*Phase);
                yield return Frame("04-alarm");
                View.AdvancePlayback(3.50*Phase);
                yield return Frame("04b-crossing");
                View.AdvancePlayback(4.92*Phase);
                yield return Frame("05-work");
                View.AdvancePlayback(1.05*Phase);
                yield return Frame("06-patched");
                Press("aLoop");
                View.AdvancePlayback(12*Phase);
                Assert.That(View.Restart(false,24), Is.True);
                yield return Frame("07-blind");
                View.Plan(new GunneryOrder(850,90),12);
                View.Issue();
                View.AdvancePlayback(5.75*Phase);
                yield return Frame("08-signal");
                View.AdvancePlayback(7*Phase);
                Press("aLock");
                Press("aSend");
                Press("aFire");
                View.Issue();
                View.AdvancePlayback(6.32*Phase);
                Press("aScout");
                yield return Frame("09-scout");
                View.AdvancePlayback(6*Phase);
                Press("aScout");
                Press("aLock");
                Press("aFire");
                ConfirmOptics(true);
                yield return Frame("10-contact");
                Press("aLang");
                Press("aAngle");
                yield return null;
                yield return Frame("11-elevation-en",1366,768);
                CheckPixels(path);
            }
            finally { Time.timeScale = scale; }

            if (Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_ARTILLERY")!="1") yield break;
            BastionTexts.TrySetLanguage("ru");
            yield return ShowcaseRecording.Record(View.ViewCamera, Path.Combine(path,"Artillery.mp4"), 60,
                ()=>View.Restart(true,24), frame =>
                {
                    switch (frame)
                    {
                        case 30: View.Defense(); View.ToggleSeries(); View.Issue(); break;
                        case 393: View.ToggleCutaway(); break;
                        case 735: View.ToggleSeries(); break;
                        case 784: View.ToggleCutaway(); break;
                        case 1080: View.Restart(false,24); break;
                        case 1100: View.Plan(new GunneryOrder(850,90),12); View.Issue(); break;
                        case 1460:
                            View.AimContact();
                            View.Plan(new GunneryOrder(View.Order.X,View.Order.Radius,50,false,ScoutOrder.Send),12);
                            View.ChangeSpeed();
                            View.Issue();
                            break;
                        case 1510: View.TrackScout(); break;
                        case 1605: View.TrackScout(); break;
                        case 1660:
                            View.AimContact();
                            View.Plan(new GunneryOrder(View.Order.X),12);
                            View.Issue();
                            break;
                    }
                });
        }
    }
}
#endif
