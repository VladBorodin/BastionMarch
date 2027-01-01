#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationPersonnelTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;

        private static string Caption(OpPerson p) =>
            BastionTexts.CurrentLanguageCode=="ru" ? p.Name : p.NameEn;

        private Text[] Labels() => Command("opPersonnelFile").transform.parent.GetComponentsInChildren<Text>();
        private string Line(string name) => Labels().Single(t=>t.name==name).text;

        private void CheckTranslations()
        {
            foreach (var label in Labels())
                if (!string.IsNullOrEmpty(label.text))
                    Assert.That(label.text,Does.Not.Contain("op.").And.Not.Contain("{"),label.name);
        }

        private OperationHull Arrive()
        {
            Press("commissionStock");
            Assert.That(View.Hull.Tactical,Is.True);
            Press("ai");
            Press("depart");
            Press("arrive");
            Assert.That(View.Planning,Is.True);
            return View.Run.Player;
        }

        [UnityTest]
        public IEnumerator MapFilesSwitchLanguageWithoutChangingTheSelectedPersonOrTheClock()
        {
            Press("commissionStock");
            var hull=View.Run.Player;
            var member=hull.Crew.Team(9).People[1];
            Press("files");
            Assert.That(View.Personnel,Is.True);
            Press("opTeam8");
            Press("opMember1");
            Assert.That(Line("Name"),Is.EqualTo(Caption(member)));
            Assert.That(Command("opTaskCool").IsInteractable(),Is.False);
            CheckTranslations();
            string before=Line("Name");
            Press("language");
            yield return null;
            Assert.That(Line("Name"),Is.EqualTo(Caption(member)).And.Not.EqualTo(before));
            CheckTranslations();
            Press("opPersonnelMemorial");
            Assert.That(Line("No losses"),Is.EqualTo(BastionTexts.Ui("op.peopleNoLosses")));
            Press("opPersonnelLog");
            Press("opLogCrew");
            Assert.That(Line("No entries"),Is.EqualTo(BastionTexts.Ui("op.peopleNoEvents")));
            View.AdvancePlayback(10);
            Assert.That(hull.Tick,Is.Zero);
            Assert.That(hull.Crew.Sorties,Is.Zero);
            Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Map));
            Press("opPersonnelClose");
            Assert.That(View.Personnel,Is.False);
        }

        [UnityTest]
        public IEnumerator APlanningOrderTargetsARealCompartmentAndPlaybackLocksThePanel()
        {
            var hull=Arrive();
            var workshop=hull.Find(OpRole.Workshop);
            var team=hull.Crew.Team(11);
            hull.Damage(workshop,31);
            int before=workshop.Hp;
            int kits=hull.Kits;
            Press("files");
            Press("opTeam10");
            for (int i=0;i<hull.Rooms.Count && !Line("Selected room").EndsWith("#"+workshop.Id);i++)
                Press("opTargetNext");
            Assert.That(Line("Selected room"),Does.EndWith("#"+workshop.Id));
            Press("opTaskRepair");
            Assert.That(team.Order,Is.EqualTo(OpOrder.Repair));
            Assert.That(team.Priority,Is.EqualTo(workshop.Id));
            Assert.That(hull.Tick,Is.Zero);
            Press("opTaskAuto");
            Assert.That(team.Ordered,Is.False);
            Press("opTaskRepair");
            CheckTranslations();
            Press("opPersonnelClose");
            Press("execute");
            Assert.That(View.Playing,Is.True);
            Assert.That(Command("files").IsInteractable(),Is.False);
            View.AdvancePlayback(12*View.PhaseDuration/View.Speed);
            Assert.That(View.Planning && !View.Playing,Is.True);
            Assert.That(workshop.Hp,Is.GreaterThan(before));
            Assert.That(hull.Kits,Is.LessThan(kits));
            Assert.That(hull.Events.Any(e=>e.Code=="crewPatch" && e.Team==11),Is.True);
            Press("files");
            Press("opPersonnelLog");
            Press("opLogCrew");
            CheckTranslations();
            Assert.That(Command("opEntry0").gameObject.activeInHierarchy,Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeathAndWoundEventsOpenTheCorrectDossierAndRetainTheMemorial()
        {
            var hull=Arrive();
            hull.Damage(hull.Find(OpRole.Workshop),70);
            var dead=hull.Crew.Memorial.Single();
            var wounded=hull.Crew.People.Single(p=>p.Health==OpHealth.Severe);
            Press("files");
            Press("opPersonnelMemorial");
            Press("opFallen0");
            Assert.That(Line("Name"),Is.EqualTo(Caption(dead)));
            Assert.That(Line("Station"),Does.Contain("#"+dead.Room));
            CheckTranslations();
            Press("opPersonnelLog");
            Press("opLogCrew");
            Assert.That(Command("opEntry0").GetComponentInChildren<Text>().text,Does.Contain(Caption(wounded)));
            Press("opEntry0");
            Assert.That(Line("Name"),Is.EqualTo(Caption(wounded)));
            Assert.That(Line("Assistance"),Does.Contain(wounded.Deadline.ToString()));
            Press("opPersonnelLog");
            Press("opEntry1");
            Assert.That(Line("Name"),Is.EqualTo(Caption(dead)));
            Press("language");
            yield return null;
            Assert.That(Line("Name"),Is.EqualTo(Caption(dead)));
            Assert.That(hull.Crew.Memorial.Single(),Is.SameAs(dead));
            Assert.That(wounded.Health,Is.EqualTo(OpHealth.Severe));
            CheckTranslations();
            Press("staffAlarm");
            Assert.That(hull.Alarm,Is.True);
            Assert.That(hull.Tick,Is.Zero);
            Press("opPersonnelClose");
            Press("execute");
            View.AdvancePlayback(12*View.PhaseDuration/View.Speed);
            Assert.That(wounded.Health is OpHealth.Stable or OpHealth.Patient,Is.True);
            Press("files");
            Press("opPersonnelMemorial");
            Assert.That(Line("Name"),Is.EqualTo(Caption(dead)));
            Assert.That(dead.Alive,Is.False);
        }

        [UnityTest]
        public IEnumerator ReliefToggleAndFoamBankReadOneStateAcrossFilesAndCombat()
        {
            var hull=Arrive();
            Press("frontView1");
            Press("safety");
            Assert.That(hull.Alarm,Is.False);
            Press("damageAlarm");
            Assert.That(hull.Alarm,Is.True);
            Press("files");
            CheckTranslations();
            Press("staffAlarm");
            Assert.That(hull.Alarm,Is.False);
            Press("opPersonnelClose");
            Assert.That(hull.Tick,Is.Zero);
            var bank=hull.Find(OpRole.Suppression);
            var magazine=hull.Find(OpRole.Magazine);
            var station=View.GetComponentsInChildren<UnityEngine.SpriteRenderer>()
                .Single(x=>x.name=="Station" && x.transform.parent.name=="Operation Suppression");
            var full=station.sprite;
            hull.Damage(magazine,0,3);
            Press("execute");
            Assert.That(Command("damageAlarm").IsInteractable(),Is.False);
            View.AdvancePlayback(.6*View.PhaseDuration/View.Speed);
            Assert.AreEqual(OperationHull.FoamCapacity-1,hull.FoamAt(bank.Id));
            Assert.That(hull.Spraying(magazine.Id),Is.True);
            Assert.That(station.sprite,Is.Not.SameAs(full));
            Assert.That(hull.Fuse,Is.Zero);
            View.AdvancePlayback(12*View.PhaseDuration/View.Speed);
            Press("files");
            Press("opPersonnelLog");
            Press("opLogCrew");
            CheckTranslations();
            Assert.AreEqual(1,hull.Events.Count(e=>e.Code=="crewFoam"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RefitKeepsTheOriginalDeathStationInTheMemorialAndTheDossier()
        {
            Press("commissionStock");
            var hull=View.Hull;
            hull.Damage(hull.Find(OpRole.Workshop),70);
            var dead=hull.Crew.Memorial.Single();
            Assert.That(View.Launch(OpBlueprint.Template(hull.Frame)),Is.True);
            Press("files");
            Press("opPersonnelMemorial");
            Press("opFallen0");
            for(int i=0;i<2;i++)
            {
                if(i==1) Press("language");
                yield return null;
                var location=BastionTexts.Ui("op.yardFormer",BastionTexts.Ui("op.roomWorkshop"));
                Assert.That(Line("Name"),Is.EqualTo(Caption(dead)));
                Assert.That(Line("Station"),Does.Contain(location));
                Assert.That(Command("opFallen0").GetComponentInChildren<Text>().text,Does.Contain(location));
                CheckTranslations();
            }
        }

        [UnityTest]
        public IEnumerator CrewJournalPaginatesInReverseOrderAndKeepsTheFilterWhenLocalizing()
        {
            var hull=Arrive();
            foreach (var team in hull.Crew.Teams.Take(15)) hull.Damage(hull.Rooms[team.Home],13);
            var events=hull.Events.Where(e=>e.Code=="crewLight").Reverse().ToArray();
            Assert.That(events.Length,Is.EqualTo(15));
            Press("files");
            Press("opPersonnelLog");
            Press("opLogCrew");
            Press("opNextJournal");
            var member=hull.Crew.Person(events[13].Value);
            Assert.That(Command("opEntry0").GetComponentInChildren<Text>().text,Does.Contain(Caption(member)));
            Press("language");
            yield return null;
            Assert.That(Command("opEntry0").GetComponentInChildren<Text>().text,Does.Contain(Caption(member)));
            Assert.That(Command("opNextJournal").IsInteractable(),Is.False);
            CheckTranslations();
            Press("opPrevJournal");
            Press("opEntry0");
            Assert.That(Line("Name"),Is.EqualTo(Caption(hull.Crew.Person(events[0].Value))));
            Assert.That(hull.Tick,Is.Zero);
        }
    }
}
#endif
