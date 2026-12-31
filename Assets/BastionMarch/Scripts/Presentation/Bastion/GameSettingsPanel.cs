using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace BastionMarch.Presentation
{
    // One modal for the active view. It only suspends scene input and presentation playback.
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class GameSettingsPanel : MonoBehaviour
    {
        private MonoBehaviour _owner;
        private SettingsDesk _desk;
        private static GameSettingsPanel _open;
        private static int _menuFrame=-1;

        public static GameSettingsPanel Attach(MonoBehaviour owner)
        {
            if(!owner.TryGetComponent(out GameSettingsPanel panel))
                panel=owner.gameObject.AddComponent<GameSettingsPanel>();
            panel._owner=owner;
            return panel;
        }

        public void Show()
        {
            if(_open || !_owner || !_owner.isActiveAndEnabled || !BastionTexts.IsReady) return;
            if(!EventSystem.current)
            {
                var events=new GameObject("Settings input",typeof(EventSystem),typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform,false);
            }
            EventSystem.current.SetSelectedGameObject(null);
            _desk??=new SettingsDesk(transform,(_owner as BastionOperation)?.ViewCamera,Close);
            _open=this;
            GameInput.SetMenuOpen(true);
            _desk.Open();
        }

        private void Update()
        {
            if(!_owner || !_owner.isActiveAndEnabled) { Close(); return; }
            GamePreferences.StartSession();
            if(_open && _open!=this) return;
            if(GameInput.MenuPressed && _menuFrame!=Time.frameCount)
            {
                _menuFrame=Time.frameCount;
                if(_open) Close();
                else Show();
                return;
            }
            if(!_open) return;
            if(!_desk.Poll() && GameInput.CancelPressed) Close();
        }

        private void OnDisable()=>Close();

        public void Close()
        {
            if(_open!=this) return;
            _open=null;
            GameInput.CancelCapture();
            GameInput.SetMenuOpen(false);
            _desk.Hide();
        }
    }
}
