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
    public sealed class ArsenalTests : RangeSceneTest<BastionArtillery>
    {
        protected override string Name => "BastionManeuver";
        protected override bool Ready => View.Ready;
        private const double Phase=BastionArtillery.PhaseSeconds;
        private void Step(double n) => View.AdvancePlayback(n*Phase);
        private bool Active(string name) =>
            View.GetComponentsInChildren<Transform>().Any(t=>t.name==name && t.gameObject.activeInHierarchy);

        private void Trial(RangeWeapon weapon,int duration=12,bool fire=true,bool proof=true)
        {
            Assert.That(View.Restart(true,24,true),Is.True);
            Assert.That(View.Plan(new GunneryOrder(2100,weapon:weapon,fire:fire),duration),Is.True);
            if (proof) Assert.That(View.Defense(),Is.True);
            Assert.That(View.Issue(),Is.True);
        }

        private void Sappers(EngineerMission mission)
        {
            Assert.That(View.Restart(true,24,true),Is.True);
            Assert.That(View.Plan(new GunneryOrder(2100,fire:false,scout:ScoutOrder.Send,mission:mission),12),Is.True);
            Assert.That(View.Issue(),Is.True);
            View.TrackScout();
        }

        private string Line(string name) =>
            View.GetComponentsInChildren<Text>().Single(t=>t.name==name).text;

        private void Readable()
        {
            foreach (var t in View.GetComponentsInChildren<Text>())
                Assert.That(t.text,Is.Not.Empty.And.Not.Contains("arty.").And.Not.Contains("{"),t.name);
        }

        [UnityTest]
        public IEnumerator EnemyPatrolIsReportedOnlyAfterReachingSightRadius()
        {
            View.Restart(false,24,true);
            Assert.That(View.Plan(new GunneryOrder(2100),5) && View.Issue(),Is.True);
            Step(5.1);
            Assert.That(View.Plan(new GunneryOrder(2100,scout:ScoutOrder.Send,engineers:true),4)
                && View.Issue(),Is.True);
            Step(1.45);
            Assert.That(View.Battle.Intel.EnemyPatrolX,Is.EqualTo(1817));
            Assert.That(View.Patrol,Is.LessThan(1687));
            Assert.That(Line("Scouts"),Does.Not.Contain("1817"));
            Step(.54);
            Assert.That(View.Patrol,Is.GreaterThan(1687));
            Assert.That(Line("Scouts"),Does.Contain("1817"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BenchProvidesAllWeaponsAndReturnsToBlindCombat()
        {
            Press("wRange");
            Assert.That(View.Battle.ShortStart && View.Battle.Practice,Is.True);
            Assert.That(View.Battle.IdentifiedX-View.Battle.Own.Center,Is.EqualTo(600));
            for (int i=0;i<8;i++)
            {
                Press("wPick");
                Assert.That(Active("Armament desk"),Is.True);
                Press("wType"+i);
                Assert.That(View.Order.Weapon,Is.EqualTo((RangeWeapon)i));
            }
            Press("aZone");
            Assert.That(View.Order.Intercept,Is.True);
            Press("wPick");
            Press("wType4");
            Assert.That(View.Order.Intercept,Is.False);
            Press("aAngle");
            Assert.That(View.Order.Deck,Is.EqualTo(1));
            Assert.That(Command("mLead").interactable,Is.False);
            Press("aMode");
            yield return null;
            Assert.That(View.Battle.ShortStart,Is.True);
            Assert.That(View.Battle.IdentifiedX,Is.Null);
            Assert.That(Active("Sighted hull"),Is.False);
            Press("wHistory");
            Assert.That(View.LogOpen,Is.True);
            Assert.That(Active("Notice 0"),Is.False);
            Press("wDismiss");
            Press("wRange");
            Assert.That(View.Battle.ShortStart,Is.False);
        }

        [UnityTest]
        public IEnumerator SuppressionAndPlateDamageAreReplaySafeAcrossPauseAndLanguages()
        {
            Trial(RangeWeapon.Incendiary,fire:false);
            Step(8.15);
            Assert.That(Active("Range fire 0"),Is.False);
            Assert.That(Line("Selected station"),Does.Contain("100/100"));
            Press("aPause");
            Step(2);
            Assert.That(Line("Selected station"),Does.Contain("100/100"));
            Press("aPause");
            Step(.45);
            Assert.That(Line("Selected station"),Does.Contain("88/100"));
            Assert.That(Active("Range contact"),Is.True);
            Assert.That(Active("Range scar 0"),Is.True);
            Assert.That(Active("Range fire 0"),Is.True);
            Press("aView");
            Step(1);
            Press("aPause");
            Assert.That(Active("Range hose 0"),Is.True);
            Assert.That(Active("Range foam 0"),Is.True);
            Assert.That(Line("Local crew"),Does.Contain(BastionTexts.CurrentLanguageCode=="ru"
                ? "Тушение" : "Firefighting"));
            var report=View.Battle.Last;
            var token=View.Battle.Time;
            Assert.That(report.Fires.Count,Is.EqualTo(1));
            Assert.That(report.Fires.Sites.Single().TeamNumber,Is.EqualTo(9));
            Assert.That(View.Battle.Own.Operable,Is.False);
            var keys=View.Battle.Journal.SelectMany(p=>p.Facts).Select(f=>f.Key).ToArray();
            Assert.That(keys.Distinct().Count(),Is.EqualTo(keys.Length));
            Press("wHistory");
            Press("wFilter2");
            Press("wFx");
            Assert.That(Active("Range effects"),Is.False);
            Press("aLang");
            yield return null;
            Readable();
            Assert.That(Line("Local crew"),Does.Contain(BastionTexts.CurrentLanguageCode=="ru"
                ? "Тушение" : "Firefighting"));
            Step(100);
            Assert.That(View.Battle.Time,Is.SameAs(token));
            Assert.That(View.Battle.Journal.SelectMany(p=>p.Facts).Select(f=>f.Key),Is.EqualTo(keys));
            Press("wInspect0");
            Assert.That(View.Selected.Id,Is.EqualTo(View.Battle.Own.Equipment.TurretPost.Id));
            Assert.That(View.Cutaway && !View.LogOpen,Is.True);
            Press("wFx");
            Assert.That(Active("Range hose 0"),Is.True);
            Press("aPause");
            Step(3);
            Assert.That(View.Battle.Own.Fires.Count,Is.Zero);
            Assert.That(View.Battle.Own.Operable,Is.True);
            Assert.That(View.Battle.Journal.SelectMany(p=>p.Facts).Any(f=>f.Notice==RangeNotice.Extinguished),Is.True);
        }

        [UnityTest]
        public IEnumerator SustainedBeamHasAnActualSourceAndAFilterableJournal()
        {
            Trial(RangeWeapon.ContinuousLaser);
            Step(3.47);
            Assert.That(Active("Range ray") && Active("Range discharge"),Is.True);
            Assert.That(View.Battle.Own.ContinuousSteps,Is.EqualTo(3));
            Assert.That(View.Battle.Last.Events.Single(e=>!e.Friendly).Strike.Impact.BurnThrough,Is.True);
            Assert.That(View.Battle.Last.Events.Single(e=>e.Friendly).Strike.Impact,Is.Null);
            Assert.That(Active("Range fire 0"),Is.True);
            Assert.That(Command("wRange").interactable,Is.False);
            Step(9);
            Press("wHistory");
            Assert.That(Command("wOlder").interactable,Is.True);
            Press("wOlder");
            Press("wNewer");
            Press("wFilter3");
            Assert.That(Active("Notice 0"),Is.True);
            Press("wFilter4");
            Press("aLang");
            yield return null;
            Readable();
            Press("aNew");
            yield return null;
            Assert.That(View.LogOpen || Active("Range scar 0") || Active("Range ray"),Is.False);
        }

        [UnityTest]
        public IEnumerator PlasmaTravelsBeforeTheFirstFlashOnTheHull()
        {
            Trial(RangeWeapon.Plasma);
            Step(1.16);
            Assert.That(Active("Range plasma"),Is.True);
            Assert.That(Active("Range contact"),Is.False);
            Step(1.18);
            Assert.That(Active("Range fire 0"),Is.False);
            Step(.43);
            Assert.That(Active("Range fire 0") && Active("Range contact"),Is.True);
            Assert.That(View.Battle.Last.Events.Single(e=>!e.Friendly).Strike.Impact.Plates.Count,Is.GreaterThan(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator DisabledEffectsStillRecordTheActualBeltAndContact()
        {
            Press("wFx");
            Trial(RangeWeapon.MachineGun,4);
            Step(1.42);
            Assert.That(Active("Range discharge") || Active("Range ray"),Is.False);
            Assert.That(View.Battle.Own.Belt,Is.EqualTo(RangeArmament.Belt-RangeArmament.Burst));
            Assert.That(View.Battle.Last.Facts.Any(f=>f.Notice==RangeNotice.Plate),Is.True);
            Step(3);
            Press("wHistory");
            Press("wFilter1");
            Assert.That(Active("Notice 0"),Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HoldingAfterARealPulseCannotReplayAFiredNotice()
        {
            Trial(RangeWeapon.Laser,2,proof:false);
            Step(1.6);
            string message=Line("Journal");
            Assert.That(View.Battle.Last.Facts.Count(f=>f.Notice==RangeNotice.Fired),Is.EqualTo(1));
            Assert.That(message,Does.Contain(BastionTexts.CurrentLanguageCode=="ru" ? "лазер" : "laser"));
            Step(1);
            Assert.That(View.Plan(new GunneryOrder(2100,weapon:RangeWeapon.Laser,fire:false),2),Is.True);
            Assert.That(View.Issue(),Is.True);
            Step(2.1);
            Assert.That(View.Battle.Last.Work,Is.EqualTo(GunneryWork.Idle));
            Assert.That(View.Battle.Journal.SelectMany(r=>r.Facts)
                .Count(f=>f.Notice==RangeNotice.Fired),Is.EqualTo(1));
            Assert.That(View.Battle.Own.DirectShots,Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator CarrierUnloadsAnActualPartyAndFootPatrolDoesNotBorrowTheCrane()
        {
            Press("mKit");
            Press("mKit");
            Assert.That(View.Order.Mission,Is.EqualTo(EngineerMission.Foot));
            Press("mKit");
            Assert.That(View.Order.Mission,Is.EqualTo(EngineerMission.Carrier));
            Sappers(EngineerMission.Carrier);
            Step(2.5);
            Assert.That(Active("Armoured carrier") && !Active("Field engineers"),Is.True);
            Step(5);
            Assert.That(Active("Field engineers"),Is.True);
            Assert.That(Active("Bridge crane"),Is.False);
            Assert.That(View.Battle.Intel.BuildWork,Is.EqualTo(3));
            Step(5);
            Assert.That(View.Battle.Intel.BridgeKnown,Is.True);
            var notices=View.Battle.Journal.SelectMany(r=>r.Facts).Select(f=>f.Notice).ToArray();
            CollectionAssert.IsSubsetOf(new[]{RangeNotice.Depart,RangeNotice.Offload,
                RangeNotice.Construction,RangeNotice.Bridge,RangeNotice.Board},notices);
            Sappers(EngineerMission.Foot);
            Step(3.5);
            Assert.That(Active("Field engineers") && !Active("Armoured carrier"),Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InspectFireControlAndDamageInBothLanguages()
        {
            string path=Evidence("Arsenal");
            IEnumerator Frame(string label, int w=1920,int h=1080) =>
                ShowcaseRecording.Frame(View.ViewCamera,path,label,w,h);
            float scale=Time.timeScale;
            try
            {
                Time.timeScale=0;
                View.Restart(true,24,true);
                Press("wPick");
                foreach (string language in new[]{"en","ru"})
                {
                    BastionTexts.TrySetLanguage(language);
                    yield return null;
                    Readable();
                }
                yield return Frame("01-armament");
                Trial(RangeWeapon.Incendiary,fire:false);
                Step(8.42);
                yield return Frame("02-ignition");
                Press("aView");
                Step(.35);
                yield return Frame("03-fire");
                Step(.79);
                yield return Frame("04-foam");
                Step(3);
                Press("wHistory");
                yield return Frame("05-journal");
                Press("wFilter3");
                Press("aLang");
                yield return null;
                Readable();
                yield return Frame("06-crew-en",1366,768);
                Press("aLang");
                yield return null;
                Trial(RangeWeapon.ContinuousLaser,6);
                Step(3.45);
                yield return Frame("07-beam");
                Step(3);
                Press("wHistory");
                Press("wFilter2");
                yield return Frame("08-plate");
                Trial(RangeWeapon.Plasma,6);
                Step(1.16);
                yield return Frame("09-bolt");
                Step(1.58);
                yield return Frame("10-plasma");
                Step(4);
                Trial(RangeWeapon.MachineGun,4);
                Step(1.42);
                yield return Frame("11-burst");
                Step(3);
                Trial(RangeWeapon.Laser,3);
                Step(1.09);
                yield return Frame("12-pulse");
                Step(2);
                Trial(RangeWeapon.HighExplosive,10);
                Step(8.54);
                yield return Frame("13-blast");
                Step(2);
                Sappers(EngineerMission.Carrier);
                Step(1.43);
                yield return Frame("14-carrier");
                Step(6);
                yield return Frame("15-engineers");
                Step(5);
                Sappers(EngineerMission.Foot);
                Step(2.41);
                yield return Frame("16-foot");
                Step(10);
            }
            finally {Time.timeScale=scale;}
            if (Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_ARSENAL")!="1") yield break;
            yield return ShowcaseRecording.Record(View.ViewCamera,Path.Combine(path,"Arsenal.mp4"),75,
                ()=>View.Restart(true,24,true),frame=>
                {
                    switch (frame)
                    {
                        case 0: Press("wPick"); break;
                        case 90: Trial(RangeWeapon.Incendiary,fire:false); break;
                        case 338: View.ToggleCutaway(); break;
                        case 440: View.ToggleLog(); break;
                        case 515: Press("wFilter3"); break;
                        case 570: Trial(RangeWeapon.ContinuousLaser,8); break;
                        case 810: View.ToggleLog(); Press("wFilter2"); break;
                        case 902: Trial(RangeWeapon.Plasma,8); break;
                        case 1052: View.ToggleCutaway(); break;
                        case 1145: Trial(RangeWeapon.Laser,6); break;
                        case 1330: Trial(RangeWeapon.MachineGun,6); break;
                        case 1510: Trial(RangeWeapon.HighExplosive,10); break;
                        case 1808: Sappers(EngineerMission.Carrier); break;
                        case 2158: Sappers(EngineerMission.Foot); break;
                    }
                });
        }
    }
}
#endif
