#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Localization;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public abstract class RangeSceneTest<T> where T : MonoBehaviour
    {
        protected T View;
        private string _original;
        private string _scene;
        protected abstract string Name { get; }
        protected abstract bool Ready { get; }
        protected static bool Recording => Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_DUEL") == "1";

        [UnitySetUp]
        public IEnumerator OpenScene()
        {
            _scene = "Assets/BastionMarch/Scenes/"+Name+".unity";
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(_scene,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return PresentationTestWait.Operation(Name, ()=>load.isDone,
                ()=>SceneManager.GetActiveScene().path == _scene, ()=>SceneManager.GetActiveScene().path);
            yield return PresentationTestWait.Localization();
            _original = PresentationTestWait.CaptureLanguage();
            View = PresentationTestWait.FindUnique<T>();
            Assert.That(View, Is.Not.Null);
            yield return PresentationTestWait.Operation("Scene ready", ()=>Ready, ()=>Ready, ()=>Name);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator CloseScene()
        {
            if (!string.IsNullOrEmpty(_original)) BastionTexts.TrySetLanguage(_original);
            var active = SceneManager.GetActiveScene();
            if (active.path == _scene)
            {
                var empty = SceneManager.CreateScene(Name+"Cleanup");
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(active);
            }
            yield return null;
        }

        protected static string Evidence(string title)
        {
            var output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "BastionMarch", title,
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)));
            Directory.CreateDirectory(output);
            Debug.Log(title+" frames: "+output);
            return output;
        }

        protected Button Command(string key) => View.GetComponentsInChildren<Button>(true)
            .Single(button=>button.name=="Command "+key);

        protected void Press(string key)
        {
            var button = Command(key);
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, key);
            Assert.That(EventSystem.current, Is.Not.Null);
            var data = new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
        }
    }
}
#endif
