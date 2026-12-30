using System;
using System.Collections.Generic;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Presentation-only pulse for a published step. One clock for all panes.
    /// Clearing a pulse never rewinds the observation or edits its report.
    /// </summary>
    public sealed class TechnicalBattleContactEffects
    {
        private const float Duration = 0.62f;
        private TechnicalBattleContactId? _lastStep;
        private float _start;
        public float Progress { get; private set; } = 1f;
        public IReadOnlyList<TechnicalBattleDeliveryContact> Active { get; private set; }
            = Array.Empty<TechnicalBattleDeliveryContact>();

        public void Sample(TechnicalBattleDeliveryFrame frame, float now, bool enabled)
        {
            if (frame == null || frame.Contacts.Count == 0)
            {
                Clear();
                return;
            }

            // A frame is published atomically. Its first key identifies this
            // batch even if the same snapshot is presented more than once.
            var first = frame.Contacts[0].Id;
            if (!_lastStep.HasValue || !_lastStep.Value.Equals(first))
            {
                _lastStep = first;
                _start = now;
                Progress = 0f;
                Active = frame.Contacts;
            }
            if (!enabled || now - _start >= Duration)
                Clear();
            else
                Progress = Math.Max(Progress, (now - _start) / Duration);
        }

        public void Clear()
        {
            Progress = 1f;
            Active = Array.Empty<TechnicalBattleDeliveryContact>();
        }
    }
}
