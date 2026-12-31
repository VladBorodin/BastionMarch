using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ShipyardDrawingTests
    {
        private static OpBlueprint Default=>OpBlueprint.Template(OpFrame.Tracked);

        [Test]
        public void FramesCanBeLaidOnAnEmptyGridWithReversibleStrokes()
        {
            var draft=new OperationDraft(Default);
            Assert.That(draft.Commit(draft.Blank()),Is.True);
            Assert.That(draft.Commit(draft.Stroke(27,4,4,0,'X')),Is.True);
            Assert.That(draft.Current.Rows.Sum(r=>r.Count(c=>c=='X')),Is.EqualTo(120));
            Assert.That(draft.Commit(draft.Stroke(15,0,15,4,'S')),Is.True);
            var report=draft.Current.Review();
            Assert.That(report.Valid,Is.False);
            Assert.That(report.Issues.Any(i=>i.Code=="missing" && i.Key=='D'),Is.True);
            Assert.That(draft.Undo(),Is.True);
            Assert.That(draft.Current.Rows[0][15],Is.EqualTo('X'));
            Assert.That(draft.Redo(),Is.True);
            Assert.That(draft.Current.Rows[4][15],Is.EqualTo('S'));
            Assert.That(draft.Undo(),Is.True);
            Assert.That(draft.Commit(draft.Paint(6,0,'D')),Is.True);
            Assert.That(draft.CanRedo,Is.False);
        }

        [Test]
        public void AGridEditCanBePreviewedWithoutMutatingTheDrawing()
        {
            var draft=new OperationDraft(Default);
            var before=OperationDrawing.Write(draft.Current);
            var preview=draft.Paint(6,1,'M');
            Assert.That(preview.Review().ShellLimit,Is.GreaterThan(draft.Current.Review().ShellLimit));
            Assert.That(OperationDrawing.Write(draft.Current),Is.EqualTo(before));
            Assert.That(draft.CanUndo,Is.False);
            Assert.That(draft.Commit(draft.Paint(-1,2,'X')),Is.False);
            Assert.That(draft.Commit(draft.Paint(12,6,'X')),Is.False);
            Assert.That(draft.Commit(draft.Paint(0,0,'?')),Is.False);
            Assert.That(draft.Commit(new OperationDraft(OpBlueprint.Template(OpFrame.Gravity)).Blank()),Is.False);
        }

        [Test]
        public void MovingSwapsBaysAndCopiesCannotDestroyAService()
        {
            var draft=new OperationDraft(Default);
            Assert.That(draft.Commit(draft.Transfer(8,0,6,1,true)),Is.True);
            Assert.That(draft.Current.Rows[1].Substring(6,2),Is.EqualTo("GG"));
            Assert.That(draft.Commit(draft.Transfer(8,0,4,0,true)),Is.False);
            Assert.That(draft.Commit(draft.Transfer(8,0,4,0,false)),Is.True);
            Assert.That(draft.Current.Rows[0].Substring(4,2),Is.EqualTo("GG"));
            Assert.That(draft.Current.Rows[0].Substring(8,2),Is.EqualTo("FF"));
            Assert.That(draft.Commit(draft.Transfer(8,0,31,2,false)),Is.False);
        }

        [Test]
        public void ADoubleDriveIsOneBrushAndNeverOverflowsTheBoard()
        {
            var draft=new OperationDraft(OpBlueprint.Template(OpFrame.Walker));
            draft.Commit(draft.Blank());
            Assert.That(draft.Commit(draft.Paint(31,0,'D')),Is.False);
            Assert.That(draft.Commit(draft.Paint(30,0,'D')),Is.True);
            Assert.That(draft.Current.Rows[0].EndsWith("DD"),Is.True);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        public void SaveAndReplayRestoreActualLayoutAndWeapon(OpFrame frame)
        {
            var draft=new OperationDraft(OpBlueprint.Template(frame));
            var design=draft.Configure(draft.Current.Armor-2,RangeWeapon.MachineGun);
            var run=OperationRun.Front(design,16);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            Assert.That(run.Refit(draft.Current),Is.False);
            var cmd=run.Battle.InitialOrder;
            cmd.Phases=2;
            Assert.That(run.Issue(run.Battle.Time,cmd),Is.True);
            while(run.Battle.Active) Assert.That(run.Step(run.Battle.Time),Is.True);
            Assert.That(run.TrySave(out var save),Is.True);
            Assert.That(save,Does.StartWith("BM3,"));
            Assert.That(OperationRun.TryRestore(save,out var copy),Is.True);
            Assert.That(copy.Save(),Is.EqualTo(save));
            Assert.That(OperationDrawing.Same(copy.Player.Design,design),Is.True);
            Assert.That(copy.Player.Bow.Weapon,Is.EqualTo(RangeWeapon.MachineGun));
            Assert.That(copy.Player.Fuel,Is.EqualTo(run.Player.Fuel));
            Assert.That(OperationRun.TryRestore(save.Replace("D1:","D2:"),out _),Is.False);
        }

        [Test]
        public void AnIncompleteDrawingIsPortableButCannotReplaceALiveMachine()
        {
            var plan=new OperationDraft(Default).Paint(15,0,'.');
            Assert.That(OperationDrawing.Read(OperationDrawing.Write(plan),out var copy),Is.True);
            Assert.That(copy.Review().Valid,Is.False);
            var run=OperationRun.Front(OpFrame.Tracked);
            var state=run.Save();
            Assert.That(run.Refit(copy),Is.False);
            Assert.That(run.Save(),Is.EqualTo(state));
            Assert.That(run.Refit(OpBlueprint.Template(OpFrame.Gravity)),Is.False);
            Assert.That(run.Save(),Is.EqualTo(state));
            Assert.That(new OperationRun(OpFrame.Tracked).Refit(Default),Is.False);
            Assert.That(run.Refit(Default),Is.True);
            Assert.That(run.Refit(Default),Is.False);
            Assert.That(OperationRun.TryRestore(run.Save(),out var replay),Is.True);
            Assert.That(replay.Save(),Is.EqualTo(run.Save()));
        }

        [Test]
        public void EngineersReturnFromReserveWithTheirIdentityAndRecords()
        {
            var d=new OperationDraft(Default);
            var engineers=d.Paint(6,1,'E');
            var run=OperationRun.Front(engineers);
            var person=run.Player.Crew.Teams.First(t=>t.Role==OpRole.Engineers).People[0];
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            var cmd=run.Battle.InitialOrder;
            cmd.Withdraw=true;
            cmd.Phases=6;
            cmd.Scout=ScoutOrder.Keep;
            Assert.That(run.Issue(run.Battle.Time,cmd),Is.True);
            while(run.Battle.Active) Assert.That(run.Step(run.Battle.Time),Is.True);
            Assert.That(run.AcceptReport() && run.CanRefit,Is.True);
            int days=run.ServiceDays;
            Assert.That(days,Is.Positive);
            var events=run.Player.Events.Select(e=>e.Code).ToArray();
            Assert.That(events,Does.Contain("service"));
            Assert.That(run.Refit(Default),Is.True);
            Assert.That(run.Player.Crew.InReserve,Is.Positive);
            Assert.That(run.Refit(engineers),Is.True);
            Assert.That(run.Player.Crew.InReserve,Is.Zero);
            Assert.That(OperationRun.TryRestore(run.Save(),out var copy),Is.True);
            var veteran=copy.Player.Crew.Person(person.Id);
            Assert.That(veteran.Name,Is.EqualTo(person.Name));
            Assert.That(veteran.Sorties,Is.EqualTo(1));
            Assert.That(veteran.History.Select(e=>e.Service),Is.EqualTo(person.History.Select(e=>e.Service)));
            Assert.That(veteran.History[0].PreviousRoom,Is.EqualTo(OpRole.Engineers));
            Assert.That(copy.Player.Events.Take(events.Length).Select(e=>e.Code),Is.EqualTo(events));
            Assert.That(copy.Player.Events.Take(events.Length).All(e=>e.Archived && e.RoomId==-1),Is.True);
            Assert.That(copy.ServiceDays,Is.EqualTo(days));
            Assert.That(copy.Encounters,Is.EqualTo(1));
        }

        [Test]
        public void DamagedOrForeignDataIsNotAccepted()
        {
            string plan=OperationDrawing.Write(Default);
            Assert.That(OperationDrawing.Read(plan.Replace("FF","FX"),out _),Is.False);
            Assert.That(OperationDrawing.Read(plan+" ",out _),Is.False);
            Assert.That(OperationDrawing.Read(plan.Replace("D1:0","D1:99"),out _),Is.False);
            Assert.That(OperationDrawing.Read(null,out _),Is.False);
            var run=OperationRun.Front(Default);
            string save=run.Save();
            Assert.That(OperationRun.TryRestore(save.Replace(",1,D1",",1,xx"),out _),Is.False);
            Assert.That(OperationRun.TryRestore(save.Replace("BM3","BM2"),out _),Is.False);
            var damaged=save.Replace(",71,0,1,D1",",72,0,1,D1");
            Assert.That(damaged,Is.Not.EqualTo(save));
            Assert.That(OperationRun.TryRestore(damaged,out _),Is.False);
            Assert.That(OperationRun.TryRestore(save.Substring(0,save.Length-9),out _),Is.False);
        }
    }
}
