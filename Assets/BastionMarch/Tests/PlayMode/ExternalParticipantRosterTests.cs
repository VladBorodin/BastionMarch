using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class ExternalParticipantRosterTests
    {
        private static readonly Guid FirstId = new Guid("00000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondId = new Guid("00000000-0000-0000-0000-000000000002");
        private static readonly Guid ThirdId = new Guid("00000000-0000-0000-0000-000000000003");

        [Test]
        public void CaptureCopiesOnlyEligibleOwnedParticipantsInStableOrder()
        {
            Guid owner = Guid.NewGuid();
            Guid otherSide = Guid.NewGuid();
            var first = Participant(FirstId, owner, 1m);
            var second = Participant(SecondId, owner, 2m);
            var enemy = Participant(ThirdId, otherSide, 9m);
            var noGeometry = new BattleParticipant(Guid.NewGuid(), owner, "Unspecified", new BattlePosition(3m, 0m));
            var bastion = BattleParticipant.FromBastion(new Bastion("Large", 2, 2), owner,
                new BattlePosition(4m, 0m), new BattleGeometry(4m, 3m, BattleFacing.Right));

            var supplied = new List<BattleParticipant> { second, enemy, noGeometry, first, bastion, enemy };
            var snapshot = OwnedExternalParticipantRosterState.Capture(owner, supplied);
            Assert.That(snapshot.ViewingSideId, Is.EqualTo(owner));
            Assert.That(snapshot.Participants.Select(item => item.ParticipantId),
                Is.EqualTo(new[] { FirstId, SecondId }));
            Assert.That(snapshot.Participants.Select(item => item.SideId), Is.All.EqualTo(owner));

            // A different hidden roster cannot change the own-side projection.
            var changed = OwnedExternalParticipantRosterState.Capture(owner, new[]
            {
                first, second, Participant(ThirdId, otherSide, 99m),
                Participant(Guid.NewGuid(), otherSide, -5m)
            });
            Assert.That(changed.Participants.Select(item => item.ParticipantId),
                Is.EqualTo(snapshot.Participants.Select(item => item.ParticipantId)));
            Assert.That(changed.Participants.Select(item => item.Position),
                Is.EqualTo(snapshot.Participants.Select(item => item.Position)));

            supplied.Clear();
            Assert.That(snapshot.Participants.Count, Is.EqualTo(2));
            Assert.That(snapshot.Participants[0].Position.X, Is.EqualTo(1m));
            Assert.Throws<NotSupportedException>(() =>
                ((IList<OwnedExternalParticipantState>)snapshot.Participants).Clear());

            Assert.Throws<ArgumentException>(() =>
                OwnedExternalParticipantRosterState.Capture(owner, new[] { first, first }));
            Assert.Throws<ArgumentException>(() =>
                OwnedExternalParticipantRosterState.Capture(Guid.Empty, Array.Empty<BattleParticipant>()));

            var empty = OwnedExternalParticipantRosterState.Capture(owner, new[] { enemy });
            Assert.That(empty.ViewingSideId, Is.EqualTo(owner));
            Assert.That(empty.Participants, Is.Empty);
        }

        [UnityTest]
        public IEnumerator RosterReusesMovesReplacesArtAndRetiresAbsentViews()
        {
            var root = new GameObject("External roster");
            var roster = root.AddComponent<OwnedExternalParticipantRosterView>();
            var texture = new Texture2D(8, 8);
            Sprite sprite = null;
            Sprite replacement = null;
            try
            {
                sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f, 8f, 0, SpriteMeshType.FullRect);
                replacement = Sprite.Create(texture, new Rect(0, 0, 8, 8), new Vector2(0.2f, 0.7f), 8f, 0, SpriteMeshType.FullRect);
                Guid owner = Guid.NewGuid();
                var profiles = new Dictionary<Guid, Sprite>
                {
                    { FirstId, sprite },
                    { SecondId, sprite },
                    { ThirdId, sprite }
                };
                var initial = OwnedExternalParticipantRosterState.Capture(owner, new[]
                {
                    Participant(FirstId, owner, 1m), Participant(SecondId, owner, 2m)
                });

                roster.Render(initial, profiles, 2f);
                Assert.That(roster.ViewCount, Is.EqualTo(2));
                Assert.That(roster.TryGetView(FirstId, out var first), Is.True);
                Assert.That(roster.TryGetView(SecondId, out var removed), Is.True);
                Assert.That(first.transform.localPosition.x, Is.EqualTo(2f).Within(0.0001f));

                // A refresh replaces snapshots and art, not the retained View.
                profiles[FirstId] = replacement;
                var refresh = OwnedExternalParticipantRosterState.Capture(owner, new[]
                {
                    Participant(ThirdId, owner, 3m),
                    Participant(FirstId, owner, 4m, BattleFacing.Left)
                });
                roster.Render(refresh, profiles, 3f);

                Assert.That(roster.State, Is.SameAs(refresh));
                Assert.That(roster.ViewCount, Is.EqualTo(2));
                Assert.That(roster.TryGetView(FirstId, out var retained), Is.True);
                Assert.That(retained, Is.SameAs(first));
                Assert.That(retained.State, Is.SameAs(refresh.Participants[0]));
                Assert.That(retained.transform.localPosition.x, Is.EqualTo(12f).Within(0.0001f));
                var body = retained.GetComponentInChildren<SpriteRenderer>();
                Assert.That(body.sprite, Is.SameAs(replacement));
                Assert.That(body.transform.localScale.x, Is.LessThan(0f));
                Assert.That(body.bounds.size.x, Is.EqualTo(1.8f).Within(0.0001f));
                Assert.That(roster.TryGetView(ThirdId, out var added), Is.True);
                Assert.That(added.transform.localPosition.x, Is.EqualTo(9f).Within(0.0001f));
                Assert.That(initial.Participants[0].Position.X, Is.EqualTo(1m));

                Assert.That(roster.TryGetView(SecondId, out _), Is.False);
                Assert.That(removed.gameObject.activeSelf, Is.False);
                Assert.That(removed.State, Is.Null);
                Assert.That(root.GetComponentsInChildren<ExternalParticipantView>().Length, Is.EqualTo(2));

                roster.Render(refresh, profiles, 3f);
                Assert.That(roster.TryGetView(ThirdId, out var sameAdded), Is.True);
                Assert.That(sameAdded, Is.SameAs(added));
                Assert.That(root.GetComponentsInChildren<SpriteRenderer>().Length, Is.EqualTo(2));
                Assert.That(root.GetComponentsInChildren<Collider2D>(true), Is.Empty);
                Assert.That(root.GetComponentsInChildren<Collider>(true), Is.Empty);

                yield return null;
                Assert.That(removed == null, Is.True);
                Assert.That(root.transform.childCount, Is.EqualTo(2));

                var empty = OwnedExternalParticipantRosterState.Capture(owner, Array.Empty<BattleParticipant>());
                roster.Render(empty, new Dictionary<Guid, Sprite>(), 3f);
                Assert.That(roster.State, Is.SameAs(empty));
                Assert.That(roster.ViewCount, Is.Zero);
                Assert.That(root.GetComponentsInChildren<ExternalParticipantView>().Length, Is.Zero);
                yield return null;
                Assert.That(root.transform.childCount, Is.Zero);
                roster.Clear();
                Assert.That(roster.State, Is.Null);
            }
            finally
            {
                roster.Clear();
                Object.DestroyImmediate(root);
                if (replacement != null)
                    Object.DestroyImmediate(replacement);
                if (sprite != null)
                    Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }

        [UnityTest]
        public IEnumerator InvalidRefreshDoesNotPartiallyUpdateAndChangingSideRetiresOldIdentity()
        {
            var root = new GameObject("External roster validation");
            var roster = root.AddComponent<OwnedExternalParticipantRosterView>();
            var texture = new Texture2D(8, 8);
            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.zero, 8f, 0, SpriteMeshType.FullRect);
                Guid owner = Guid.NewGuid();
                var initial = OwnedExternalParticipantRosterState.Capture(owner, new[]
                {
                    Participant(FirstId, owner, 1m)
                });
                var profiles = new Dictionary<Guid, Sprite> { { FirstId, sprite } };
                roster.Render(initial, profiles, 2f);
                Assert.That(roster.TryGetView(FirstId, out var original), Is.True);

                var incomplete = OwnedExternalParticipantRosterState.Capture(owner, new[]
                {
                    Participant(FirstId, owner, 7m),
                    Participant(SecondId, owner, 2m)
                });
                Assert.Throws<ArgumentException>(() => roster.Render(incomplete, profiles, 2f));
                Assert.That(roster.State, Is.SameAs(initial));
                Assert.That(roster.ViewCount, Is.EqualTo(1));
                Assert.That(original.transform.localPosition.x, Is.EqualTo(2f).Within(0.0001f));

                profiles.Add(SecondId, sprite);
                var invalidProjection = OwnedExternalParticipantRosterState.Capture(owner, new[]
                {
                    Participant(FirstId, owner, 7m),
                    Participant(SecondId, owner, decimal.MaxValue)
                });
                Assert.Throws<ArgumentOutOfRangeException>(() => roster.Render(invalidProjection, profiles, 1e12f));
                Assert.That(original.State, Is.SameAs(initial.Participants[0]));
                Assert.That(roster.State, Is.SameAs(initial));
                Assert.That(roster.ViewCount, Is.EqualTo(1));

                Assert.Throws<ArgumentOutOfRangeException>(() => roster.Render(incomplete, profiles, 0f));
                Assert.That(roster.State, Is.SameAs(initial));

                // A side switch is a new presentation context, even if a
                // participant ID is present in both supplied snapshots.
                Guid newSide = Guid.NewGuid();
                var changedSide = OwnedExternalParticipantRosterState.Capture(newSide, new[]
                {
                    Participant(FirstId, owner, 1m),
                    Participant(FirstId, newSide, 5m)
                });
                roster.Render(changedSide, profiles, 2f);
                Assert.That(original.gameObject.activeSelf, Is.False);
                Assert.That(original.State, Is.Null);
                Assert.That(roster.TryGetView(FirstId, out var current), Is.True);
                Assert.That(current, Is.Not.SameAs(original));
                Assert.That(current.State.SideId, Is.EqualTo(newSide));
                Assert.That(roster.State.ViewingSideId, Is.EqualTo(newSide));
                Assert.That(root.GetComponentsInChildren<ExternalParticipantView>().Length, Is.EqualTo(1));
                roster.Clear();
                Assert.That(roster.ViewCount, Is.Zero);
                Assert.That(roster.State, Is.Null);
                Assert.That(current.gameObject.activeSelf, Is.False);
                yield return null;
                Assert.That(root.transform.childCount, Is.Zero);
            }
            finally
            {
                roster.Clear();
                Object.DestroyImmediate(root);
                if (sprite != null)
                    Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
            }
        }

        private static BattleParticipant Participant(Guid id, Guid side, decimal x,
            BattleFacing facing = BattleFacing.Right) =>
            new BattleParticipant(id, side, "External", new BattlePosition(x, 0m),
                new BattleGeometry(0.6m, 0.3m, facing));
    }
}
