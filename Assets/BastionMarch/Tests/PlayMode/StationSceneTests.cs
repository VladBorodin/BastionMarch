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
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class StationSceneTests : RangeSceneTest<BastionArtillery>
    {
        protected override string Name => "BastionManeuver";
        protected override bool Ready => View.Ready;
        private const double Phase=BastionArtillery.PhaseSeconds;
        private void Step(double n) => View.AdvancePlayback(n*Phase);
        private bool Active(string name) =>
            View.GetComponentsInChildren<Transform>().Any(t=>t.name==name && t.gameObject.activeInHierarchy);

        private string Line(string name) =>
            View.GetComponentsInChildren<Text>().Single(t=>t.name==name).text;

        private void Readable()
        {
            foreach (var t in View.GetComponentsInChildren<Text>())
                Assert.That(t.text,Is.Not.Empty.And.Not.Contains("arty.").And.Not.Contains("{"),t.name);
        }

        private void StartDrill()
        {
            Assert.That(View.Restart(true,24,true),Is.True);
            Press("bStations");
            Assert.That(Line("Magazine warning"),Does.Contain("4"));
            Press("bDrill");
            Assert.That(View.Cutaway && View.Battle.DrillQueued,Is.True);
            Assert.That(View.Selected.Id,Is.EqualTo(View.Battle.Own.Equipment.Store.Id));
            Assert.That(View.Duration,Is.EqualTo(1));
            Press("aIssue");
        }

        private void Hold(int duration)
        {
            Assert.That(View.Plan(new GunneryOrder(2100,fire:false),duration),Is.True);
            Assert.That(View.Issue(),Is.True);
        }

        private void Burn()
        {
            Assert.That(View.Restart(true,24,true),Is.True);
            Assert.That(View.Plan(new GunneryOrder(2100,weapon:RangeWeapon.ContinuousLaser,fire:false),6),Is.True);
            Assert.That(View.Defense() && View.Issue(),Is.True);
        }

        [UnityTest]
        public IEnumerator PlayersCanInspectAndHoldEitherStationWithoutSpendingATurn()
        {
            Press("wRange");
            Press("bStations");
            Press("bSelect1");
            Assert.That(Command("wType0").interactable,Is.False);
            Press("wType5");
            Assert.That(!View.BowOrder.Fire && View.RoofOrder.Fire,Is.True);
            Press("bSelect0");
            Assert.That(Command("wType5").interactable,Is.False);
            Press("wType0");
            Assert.That(!View.BowOrder.Fire && View.RoofOrder.Fire,Is.True);
            Press("bPartner");
            Assert.That(View.BowOrder.Fire && View.RoofOrder.Fire,Is.True);
            Press("bFire0");
            Assert.That(View.BowOrder.Fire && !View.RoofOrder.Fire,Is.True);
            Press("bFire1");
            Assert.That(View.BowOrder.Fire || View.RoofOrder.Fire,Is.False);
            Press("bFire0");
            Press("bFire1");
            Press("bShow1");
            Assert.That(View.Cutaway && View.Selected==View.Battle.Own.Equipment.Gun,Is.True);
            Assert.That(View.Battle.Tick,Is.Zero);
            Press("aIssue");
            Step(2.55);
            Press("bStations");
            Assert.That(Command("bOrder1").interactable || Command("bFire0").interactable,Is.False);
            Assert.That(View.Battle.Last.Roof.Work,Is.EqualTo(GunneryWork.Fire));
            Assert.That(View.Battle.Last.Bow.Work,Is.EqualTo(GunneryWork.Fire));
            Assert.That(View.Battle.Last.Facts.Count(f=>f.Notice==RangeNotice.Fired),Is.EqualTo(2));
            Press("aPause");
            var snapshot=View.Battle.Last;
            Press("aLang");
            yield return null;
            Readable();
            Step(60);
            Assert.That(View.Battle.Last,Is.SameAs(snapshot));
            Press("aPause");
            Step(10);
            Assert.That(View.Battle.Own.Roof.Shots,Is.EqualTo(2));
            Assert.That(View.Battle.Own.Bow.Shots,Is.EqualTo(7));
        }

        [UnityTest]
        public IEnumerator BlastRespectsPlaybackAndMedicsActuallyReachTheirPatients()
        {
            StartDrill();
            Step(1.1);
            Assert.That(View.Planning && Active("Range magazine alarm"),Is.True);
            Assert.That(Active("Range smoke 0"),Is.True);
            Hold(12);
            Step(3.12);
            Assert.That(View.Battle.Last.Hazards.LostPackages,Is.EqualTo(4));
            Press("aPause");
            Press("bStations");
            Assert.That(Line("Magazine warning"),Does.Contain("1"));
            Assert.That(Line("Supply 0"),Does.Contain("2"));
            Assert.That(Active("Range detonation"),Is.False);
            Press("bClose");
            Press("aPause");
            Step(.34);
            Step(.13);
            Assert.That(Active("Range detonation") && !Active("Range magazine alarm"),Is.True);
            Assert.That(Active("Range casualty 0"),Is.True);
            Assert.That(Line("Journal"),Does.Contain(BastionTexts.CurrentLanguageCode=="ru"
                ? "Детонация" : "exploded"));
            Press("aPause");
            Press("wFx");
            Assert.That(Active("Range detonation"),Is.False);
            Press("aView");
            Press("aView");
            Press("wFx");
            Assert.That(Active("Range detonation"),Is.True);
            Press("aPause");
            Step(6);
            Assert.That(Active("Range aid"),Is.True);
            Assert.That(Active("Range detonation"),Is.False);
            Step(3);
            var events=View.Battle.Journal.SelectMany(p=>p.Facts).ToArray();
            Assert.That(events.Count(f=>f.Notice==RangeNotice.CookOff),Is.EqualTo(1));
            Assert.That(events.Any(f=>f.Notice==RangeNotice.Aid),Is.True);
            Assert.That(View.Battle.Own.Packages,Is.Zero);
            Assert.That(View.Battle.Own.Rounds,Is.EqualTo(8));
            yield return null;
        }

        [UnityTest]
        public IEnumerator TwoCoolingPhasesSaveTheSameStore()
        {
            StartDrill();
            Step(1.1);
            Press("bStations");
            Press("bOrder1");
            Assert.That(View.Battle.Own.Emergency,Is.EqualTo(RangeEmergency.SaveMagazine));
            Hold(2);
            Step(.53);
            Assert.That(Active("Range cooling"),Is.True);
            Assert.That(View.Battle.Last.Hazards.MagazineProgress,Is.EqualTo(1));
            Step(1.6);
            Assert.That(View.Battle.Last.Hazards.Saved,Is.True);
            Assert.That(View.Battle.Own.Packages,Is.EqualTo(4));
            Assert.That(Active("Range magazine alarm") || Active("Range detonation"),Is.False);
            Hold(6);
            Step(6.1);
            Assert.That(View.Battle.Journal.Any(s=>s.Hazards.Detonated),Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator WeldedPatchSurvivesViewAndEffectsSwitches()
        {
            Burn();
            Step(6.1);
            Assert.That(Active("Range breach 0"),Is.True);
            Press("bStations");
            Press("bOrder2");
            Hold(10);
            Step(7.46);
            Assert.That(View.Battle.Last.Hazards.Sealing && Active("Range welding 0"),Is.True);
            Step(3);
            Assert.That(View.Battle.Last.Hazards.Seals,Is.EqualTo(1));
            Press("wFx");
            Press("aView");
            Press("aView");
            Assert.That(!Active("Range breach 0") && Active("Range seal 0"),Is.True);
            Press("aNew");
            yield return null;
            Assert.That(Active("Range seal 0") || Active("Range smoke 0"),Is.False);
        }

        [UnityTest]
        public IEnumerator InspectStationsAndDamageControl()
        {
            string path=Evidence("Stations");
            IEnumerator Frame(string label, int w=1920,int h=1080) =>
                ShowcaseRecording.Frame(View.ViewCamera,path,label,w,h);
            float scale=Time.timeScale;
            try
            {
                Time.timeScale=0;
                View.Restart(true,24,true);
                Press("bPartner");
                Press("bStations");
                BastionTexts.TrySetLanguage("en");
                yield return null;
                Readable();
                yield return Frame("01-stations-en",1366,768);
                BastionTexts.TrySetLanguage("ru");
                yield return null;
                Readable();
                yield return Frame("02-stations");
                Press("aIssue");
                Step(2.42);
                yield return Frame("03-battery");
                Step(3.12);
                Press("bStations");
                yield return Frame("04-cycles");
                Step(7);
                StartDrill();
                Step(1.05);
                yield return Frame("05-store");
                Press("bStations");
                yield return Frame("06-countdown");
                Hold(12);
                Step(3.45);
                Step(.18);
                yield return Frame("07-cookoff");
                Step(2.4);
                yield return Frame("08-smoke");
                Step(3.41);
                yield return Frame("09-medics");
                Step(3);
                Press("wHistory");
                Press("wFilter3");
                yield return Frame("10-journal");
                StartDrill();
                Step(1.05);
                Press("bStations");
                Press("bOrder1");
                Hold(2);
                Step(.65);
                yield return Frame("11-cooling");
                Step(1.45);
                Press("bStations");
                yield return Frame("12-saved");
                Burn();
                Step(6.1);
                yield return Frame("13-hole");
                Press("bStations");
                Press("bOrder2");
                Hold(10);
                Step(7.46);
                yield return Frame("14-welding");
                Step(3);
                yield return Frame("15-patch");
                Walk();
                Step(3.2);
                yield return Frame("16-sappers");
                Step(9);
            }
            finally {Time.timeScale=scale;}
            if (Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_STATIONS")!="1") yield break;
            yield return ShowcaseRecording.Record(View.ViewCamera,Path.Combine(path,"Stations.mp4"),75,
                ()=>View.Restart(true,24,true),frame=>
                {
                    switch (frame)
                    {
                        case 0: Press("bPartner"); Press("bStations"); break;
                        case 96: Press("aIssue"); break;
                        case 340: Press("bStations"); break;
                        case 446: StartDrill(); break;
                        case 501: Press("bStations"); break;
                        case 564: Hold(12); break;
                        case 915: Press("wHistory"); Press("wFilter3"); break;
                        case 1010: StartDrill(); break;
                        case 1052: Press("bStations"); Press("bOrder1"); break;
                        case 1126: Hold(6); break;
                        case 1236: Press("bStations"); break;
                        case 1310: Burn(); break;
                        case 1500: Press("bStations"); Press("bOrder2"); break;
                        case 1560: Hold(10); break;
                        case 1852: Press("bStations"); Press("bShow1"); break;
                        case 1940: Walk(); break;
                    }
                });
        }

        private void Walk()
        {
            Assert.That(View.Restart(true,24,true),Is.True);
            Assert.That(View.Plan(new GunneryOrder(2100,fire:false,scout:ScoutOrder.Send,
                mission:EngineerMission.Foot),12),Is.True);
            Assert.That(View.Issue(),Is.True);
            View.TrackScout();
        }
    }
}
#endif
