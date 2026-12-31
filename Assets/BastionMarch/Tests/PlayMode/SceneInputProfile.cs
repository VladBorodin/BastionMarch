#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BastionMarch.Presentation.PlayModeTests
{
    // A batch editor has no focused Game view. Route queued device states
    // through the normal player loop without editing the project's settings.
    internal sealed class SceneInputProfile : IDisposable
    {
        private readonly IDisposable _bindings=GameInput.TestProfile();
        private readonly InputSettings _original=InputSystem.settings;
        private readonly InputSettings _settings;

        internal SceneInputProfile()
        {
            _settings=UnityEngine.Object.Instantiate(_original);
            _settings.hideFlags=HideFlags.HideAndDontSave;
            _settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            _settings.updateMode=InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            InputSystem.settings=_settings;
        }

        public void Dispose()
        {
            InputSystem.settings=_original;
            UnityEngine.Object.Destroy(_settings);
            _bindings.Dispose();
        }
    }
}
#endif
