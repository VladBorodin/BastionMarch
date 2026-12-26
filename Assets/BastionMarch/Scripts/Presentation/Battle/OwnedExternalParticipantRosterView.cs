using System;
using System.Collections.Generic;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Reconciles a complete disclosed own-side roster by stable participant
    /// identity. All children share one battle-space scale and origin.
    /// Art is explicitly supplied per ID until the visual profiles exist.
    /// No Simulation entities, world queries or enemy state are accepted here.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OwnedExternalParticipantRosterView : MonoBehaviour
    {
        private readonly Dictionary<Guid, ExternalParticipantView> _views = new();

        public OwnedExternalParticipantRosterState State { get; private set; }
        public int ViewCount => _views.Count;

        public bool TryGetView(Guid participantId, out ExternalParticipantView view)
        {
            if (_views.TryGetValue(participantId, out view) && view != null)
                return true;

            view = null;
            return false;
        }

        public void Render(OwnedExternalParticipantRosterState state,
            IReadOnlyDictionary<Guid, Sprite> sprites, float unityUnitsPerBattleUnit)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (sprites == null)
                throw new ArgumentNullException(nameof(sprites));

            ExternalParticipantView.ValidateScale(unityUnitsPerBattleUnit);

            // Validate every incoming profile and projection before changing the
            // previous roster. Do not invent a sprite or apply a partial refresh.
            var incoming = new HashSet<Guid>();
            var prepared = new List<ExternalParticipantView.PreparedRender>(state.Participants.Count);
            foreach (var participant in state.Participants)
            {
                if (!sprites.TryGetValue(participant.ParticipantId, out var sprite) || sprite == null)
                    throw new ArgumentException("Missing explicit external participant sprite.", nameof(sprites));

                prepared.Add(ExternalParticipantView.PrepareRender(participant, sprite, unityUnitsPerBattleUnit));
                incoming.Add(participant.ParticipantId);
            }

            // Do not carry View identity or visual state between viewing sides.
            if (State != null && State.ViewingSideId != state.ViewingSideId)
                Clear();

            var removed = new List<Guid>();
            foreach (var pair in _views)
            {
                if (incoming.Contains(pair.Key))
                    continue;
                Retire(pair.Value);
                removed.Add(pair.Key);
            }
            foreach (var id in removed)
                _views.Remove(id);

            foreach (var projection in prepared)
            {
                Guid id = projection.State.ParticipantId;
                if (!TryGetView(id, out var view))
                {
                    var child = new GameObject("External participant " + id);
                    child.transform.SetParent(transform, false);
                    view = child.AddComponent<ExternalParticipantView>();
                    _views[id] = view;
                }

                view.ApplyPrepared(projection);
                view.gameObject.SetActive(true);
            }

            State = state;
        }

        public void Clear()
        {
            foreach (var view in _views.Values)
                Retire(view);
            _views.Clear();
            State = null;
        }

        private static void Retire(ExternalParticipantView view)
        {
            if (view == null)
                return;

            // Destroy is deferred during play. Remove obsolete information
            // and visibility immediately, even in the current frame.
            view.Clear();
            view.gameObject.SetActive(false);

            if (Application.isPlaying)
                Destroy(view.gameObject);
            else
                DestroyImmediate(view.gameObject);
        }

        private void OnDestroy() => Clear();
    }
}
