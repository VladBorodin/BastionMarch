#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationSettingsTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;
        private Keyboard _keyboard,_previousKeyboard;
        private Mouse _mouse,_previousMouse;
        private System.IDisposable _isolation;
        private string _profile;

        [SetUp]
        public void Prepare()
        {
            _profile=GamePreferences.ExportForTest();
            _isolation=new SceneInputProfile();
            _previousKeyboard=Keyboard.current;
            _previousMouse=Mouse.current;
            _keyboard=InputSystem.AddDevice<Keyboard>();
            _mouse=InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
        }

        [TearDown]
        public void Restore()
        {
            if(View) View.GetComponent<GameSettingsPanel>()?.Close();
            _isolation.Dispose();
            GamePreferences.RestoreForTest(_profile);
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            _previousKeyboard?.MakeCurrent();
            _previousMouse?.MakeCurrent();
        }

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard,new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard,new KeyboardState());
            yield return null;
        }

        [UnityTest]
        public IEnumerator PatrolReturnButtonAndCancelKeepTheRouteAndRespectTheMenu()
        {
            Press("commissionStock");
            Press("depart");
            Press("arrive");
            Press("recce");
            Press("searchArea");
            string initial=View.Run.Save();
            var order=View.Order;
            for(int i=0;i<2;i++)
            {
                yield return null;
                var text=Command("vehicle").GetComponentInChildren<Text>().text;
                Assert.That(text,Does.StartWith(BastionTexts.Ui("op.toBastion")));
                Assert.That(text,Does.Not.Contain("[key:"));
                Assert.AreSame(Command("vehicle").gameObject,FirstHit(Center("vehicle")));
                Press("vehicle");
                Assert.IsTrue(Command("v1").isActiveAndEnabled);
                Assert.IsFalse(View.FollowingScout);
                Press("recce");
                Press("language");
            }
            Press("settings");
            yield return Tap(Key.Escape);
            Assert.IsTrue(View.FollowingScout);
            yield return Tap(Key.Escape);
            Assert.IsFalse(View.FollowingScout);
            Assert.AreEqual(order.Scout,View.Order.Scout);
            Assert.AreEqual(order.ScoutX,View.Order.ScoutX);
            Assert.AreEqual(initial,View.Run.Save());
        }

        [UnityTest]
        public IEnumerator AlarmShortcutHonoursModalInputAndOrderBoundaries()
        {
            Assert.AreEqual("R",GameInput.Token(GameCommand.DamageAlarm));
            Press("commissionStock");
            Press("depart");
            Press("arrive");
            Press("safety");
            yield return Tap(Key.R);
            Assert.IsTrue(View.Hull.Alarm);
            Assert.AreEqual(0,View.Hull.Tick);
            Press("settings");
            yield return Tap(Key.R);
            Assert.IsTrue(View.Hull.Alarm);
            Press("closeSettings");
            yield return null;
            Press("damageAlarm");
            Assert.IsFalse(View.Hull.Alarm);
            Press("execute");
            yield return Tap(Key.R);
            Assert.IsFalse(View.Hull.Alarm);
        }

        private Vector2 Center(string key)
        {
            Canvas.ForceUpdateCanvases();
            var rect=(RectTransform)Command(key).transform;
            return RectTransformUtility.WorldToScreenPoint(View.ViewCamera,rect.TransformPoint(rect.rect.center));
        }

        private GameObject FirstHit(Vector2 point)
        {
            var results=new List<RaycastResult>();
            var system=EventSystem.current;
            system.RaycastAll(new PointerEventData(system){position=point},results);
            Assert.That(results,Is.Not.Empty);
            return results[0].gameObject;
        }

        private void CheckPage()
        {
            foreach(var text in View.GetComponentsInChildren<Text>().Where(x=>x.isActiveAndEnabled && x.canvas.name=="Game settings"))
                Assert.That(text.text,Is.Not.Empty.And.Not.Contains("No translation").And.Not.Contains("input.")
                    .And.Not.Contains("settings.").And.Not.Contains("[key:").And.Not.Contains("{"),text.name);
            Assert.AreSame(Command("closeSettings").gameObject,FirstHit(Center("closeSettings")));
        }

        [UnityTest]
        public IEnumerator BindingConflictCaptureReloadAndResetWorkFromHangarToBattle()
        {
            View.UseTestSlot();
            var frames=Evidence("CommandSettings");
            Assert.IsTrue(BastionTexts.TrySetLanguage("ru"));
            yield return null;
            Press("settings");
            yield return null;
            Assert.IsTrue(GameInput.MenuOpen);
            Assert.AreNotSame(Command("commissionStock").gameObject,FirstHit(Center("commissionStock")));
            CheckPage();
            yield return ShowcaseRecording.Frame(View.ViewCamera,frames,"01-controls",1600,900);
            int index=GameInput.Commands.ToList().IndexOf(GameCommand.Lift);
            for(int page=0;page<index/8;page++) Press("nextKeys");
            string button="bind"+index%8;
            Press(button);
            yield return Tap(Key.Space);
            Assert.AreEqual("V",GameInput.Token(GameCommand.Lift));
            Assert.That(View.GetComponentsInChildren<Text>().Single(t=>t.name=="Settings help").text,
                Does.Contain(BastionTexts.Ui(GameInput.NameKey(GameCommand.Pause))));
            yield return ShowcaseRecording.Frame(View.ViewCamera,frames,"02-conflict",1600,900);
            Press(button);
            yield return Tap(Key.T);
            GameInput.Reload();
            Assert.AreEqual("T",GameInput.Token(GameCommand.Lift));
            Assert.IsFalse(View.ShaftCutaway);
            yield return Tap(Key.Escape);
            Assert.IsFalse(GameInput.MenuOpen);
            yield return Tap(Key.Digit2);
            yield return Tap(Key.V);
            Assert.IsFalse(View.ShaftCutaway);
            yield return Tap(Key.T);
            Assert.IsTrue(View.ShaftCutaway);
            Assert.That(Command("liftView").GetComponentInChildren<Text>().text,Does.Contain("T"));
            Press("shipyard");
            Press("inspectHull");
            yield return Tap(Key.Digit2);
            yield return Tap(Key.T);
            Assert.IsFalse(View.ShaftCutaway);
            Press("backToPlan");
            Press("closeYard");
            Press("commissionStock");
            Press("ai");
            Press("depart");
            yield return Tap(Key.Digit3);
            yield return Tap(Key.T);
            Assert.IsTrue(View.ShaftCutaway && View.Domestic);
            Press("arrive");
            yield return Tap(Key.Digit2);
            var before=View.Run.Save();
            yield return Tap(Key.T);
            Assert.IsFalse(View.ShaftCutaway);
            Assert.AreEqual(before,View.Run.Save());
            yield return Tap(Key.F10);
            Assert.IsTrue(GameInput.MenuOpen);
            Press("resetKeys");
            Assert.AreEqual("T",GameInput.Token(GameCommand.Lift));
            Press("resetKeys");
            Assert.AreEqual("V",GameInput.Token(GameCommand.Lift));
            Press("closeSettings");
            yield return null;
            yield return Tap(Key.V);
            Assert.IsTrue(View.ShaftCutaway);
            Assert.AreEqual(before,View.Run.Save());
        }

        [UnityTest]
        public IEnumerator ProfileChangesAreLocalizedAndDoNotIssueOrAdvanceOrders()
        {
            View.UseTestSlot();
            var frames=Evidence("PreferencePages");
            Press("commissionStock");
            Press("ai");
            Press("depart");
            Press("arrive");
            var before=View.Run.Save();
            Press("settings");
            yield return null;
            foreach(string code in new[]{"ru","en"})
            {
                Press("interface");
                if(BastionTexts.CurrentLanguageCode!=code) Press("value0");
                Assert.AreEqual(code,BastionTexts.CurrentLanguageCode);
                foreach(var tab in new[]{"interface","graphics","game","controls"})
                {
                    Press(tab);
                    CheckPage();
                    if(tab=="controls")
                    {
                        for(int i=8;i<GameInput.Commands.Count;i+=8)
                        {
                            Press("nextKeys");
                            CheckPage();
                        }
                    }
                    if(code=="ru" || tab=="controls")
                        yield return ShowcaseRecording.Frame(View.ViewCamera,frames,code+"-"+tab,1600,900);
                }
            }
            Press("interface");
            Press("decrease1");
            Press("value2");
            Press("value3");
            Press("game");
            Press("value0");
            Press("increase1");
            Press("decrease2");
            Press("increase3");
            var saved=GamePreferences.ExportForTest();
            GamePreferences.RestoreForTest(_profile);
            GamePreferences.RestoreForTest(saved);
            yield return Tap(Key.Space);
            Assert.AreEqual(before,View.Run.Save());
            Assert.AreEqual(.95f,GamePreferences.Scale);
            Assert.AreEqual(.75f,GamePreferences.ZoomSpeed);
            Assert.AreEqual(1.25f,GamePreferences.PanSpeed);
            Assert.IsFalse(GamePreferences.AutoPause || GamePreferences.Hints || GamePreferences.DamageLabels);
            Assert.AreEqual(2,View.Speed);
            Press("closeSettings");
            yield return null;
            yield return null;
            Assert.IsTrue(View.Planning);
            Assert.AreSame(Command("settings").gameObject,FirstHit(Center("settings")));
            Press("clock");
            Press("longer");
            yield return Tap(Key.Enter);
            Assert.IsTrue(View.Playing);
            Press("settings");
            var tick=View.Run.Battle.Tick;
            float progress=View.Progress;
            View.AdvancePlayback(10);
            yield return Tap(Key.Space);
            Assert.AreEqual(progress,View.Progress);
            Assert.AreEqual(tick,View.Run.Battle.Tick);
            Assert.IsFalse(View.Paused);
        }

        [UnityTest]
        public IEnumerator BindingCaptureDoesNotTypeInTheOpenStencilOrCloseItWithEscape()
        {
            View.UseTestSlot();
            Press("shipyard");
            yield return null;
            Press("paint");
            Press("nameplate");
            InputSystem.QueueTextEvent(_keyboard,'М');
            yield return Tap(Key.V);
            yield return Tap(Key.F10);
            Assert.IsTrue(GameInput.MenuOpen);
            Press("bind0");
            InputSystem.QueueTextEvent(_keyboard,'Т');
            yield return Tap(Key.T);
            Assert.AreEqual("T",GameInput.Token(GameCommand.ToggleHud));
            yield return Tap(Key.Escape);
            Assert.IsFalse(GameInput.MenuOpen);
            Assert.IsTrue(Command("acceptName").isActiveAndEnabled);
            InputSystem.QueueTextEvent(_keyboard,'А');
            yield return Tap(Key.T);
            yield return Tap(Key.Enter);
            Assert.AreEqual("МА",View.Drawing.Marking);
            Assert.IsFalse(View.ShaftCutaway);
        }

        [UnityTest]
        public IEnumerator ReboundGridUsesOneStrokeAndSuspendsItForSettings()
        {
            View.UseTestSlot();
            Press("shipyard");
            Press("bench1");
            Press("tool3");
            yield return null;
            var grid=View.GetComponentInChildren<ShipyardGrid>();
            Assert.AreEqual(BindResult.Applied,GameInput.Bind(GameCommand.Select,"T",out _));
            Canvas.ForceUpdateCanvases();
            var point=grid.CellPosition(15,1);
            Assert.AreSame(grid.gameObject,FirstHit(point));
            InputSystem.QueueStateEvent(_mouse,new MouseState{position=point});
            yield return null;
            var drawing=View.Drawing;
            Assert.AreEqual('S',drawing.Rows[1][15]);
            InputSystem.QueueStateEvent(_keyboard,new KeyboardState(Key.T));
            yield return null;
            yield return Tap(Key.F10);
            Assert.IsTrue(GameInput.MenuOpen);
            Press("closeSettings");
            yield return null;
            Assert.AreSame(drawing,View.Drawing);
            yield return Tap(Key.T);
            Assert.AreEqual('X',View.Drawing.Rows[1][15]);
            Assert.IsFalse(View.Drawing.Review().Valid);
            InputSystem.QueueStateEvent(_keyboard,new KeyboardState(Key.LeftCtrl,Key.Z));
            yield return null;
            Assert.AreEqual('S',View.Drawing.Rows[1][15]);
            Assert.IsTrue(View.Drawing.Review().Valid);
        }
    }
}
#endif
