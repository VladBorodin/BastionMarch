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
