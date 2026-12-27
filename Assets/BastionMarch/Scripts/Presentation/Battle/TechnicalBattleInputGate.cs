using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Raycasts the current screen position against real UGUI graphics,
    /// rather than relying on cached pointer-over state from another frame.
    /// World raycasters/colliders are not UI. No change to orders or focus.
    /// </summary>
    public sealed class TechnicalBattleInputGate
    {
        private readonly List<RaycastResult> _hits = new();

        public bool AllowsWorldPointer(Vector2 screenPoint, bool applicationFocused) =>
            applicationFocused && !BlocksWorldInput(screenPoint);

        // Text editors (including UGUI and TMP) consume update-selected
        // keyboard events. A merely selected toolbar Button does not.
        public bool HasUiKeyboardCapture
        {
            get
            {
                var events = EventSystem.current;
                var selected = events == null ? null : events.currentSelectedGameObject;
                return selected != null && selected.activeInHierarchy &&
                    ExecuteEvents.CanHandleEvent<IUpdateSelectedHandler>(selected);
            }
        }

        public bool BlocksWorldInput(Vector2 screenPoint)
        {
            var events = EventSystem.current;
            if (events == null)
                return false;
            _hits.Clear();
            events.RaycastAll(new PointerEventData(events) { position = screenPoint }, _hits);
            foreach (var hit in _hits)
                if (hit.module is GraphicRaycaster)
                    return true;
            return false;
        }
    }
}
