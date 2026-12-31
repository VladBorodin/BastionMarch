using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // One representative for the actual emergency detail. Only committed
    // transitions are replayed. A blocked passage never produces a step.
    internal sealed class ArtilleryDetail
    {
        private readonly Transform _root, _badge;
        private readonly SpriteRenderer _member;
        private readonly ShowcaseCrew _people;
        private readonly Sprite _standing;
        private int _phase = -1;
        private Vector2 _from, _to;
        private bool _visible;

        internal ArtilleryDetail(Transform body, GunneryBattery own, ShowcaseCrew people,
            Material flat, Material sprites)
        {
            _people = people;
            _root = ArtilleryField.Node(body,"Emergency detail");
            _member = ArtilleryField.Node(_root,"Repair specialist").gameObject.AddComponent<SpriteRenderer>();
            _member.sharedMaterial = sprites;
            _member.sortingOrder = 7;
            if (own.Equipment.Hull.TryGetBrigade(own.Repair.RepairTeamId,out var team))
                _standing = people.Get(team.Type);

            // Mint spanner matches the mechanics line on the receiver.
            var b = new ShowcaseBatch();
            b.Disc(0,0,.49f,.49f,-3.1f,0x0c1819,16);
            b.Disc(0,0,.42f,.42f,-3.2f,0x83dfca,16);
            b.Disc(0,0,.36f,.36f,-3.3f,0x0f3032,16);
            b.Line(-.19f,-.19f,.11f,.11f,.106f,-3.4f,0xb5ffdf);
            b.Disc(-.15f,-.15f,.087f,.087f,-3.4f,0xb5ffdf);
            b.Disc(.101f,.101f,.15f,.15f,-3.4f,0xb5ffdf);
            b.Line(.112f,.112f,.225f,.225f,.13f,-3.5f,0x0f3032);
            b.Triangle(-.19f,-.41f,0,-.61f,.19f,-.41f,-3.6f,0x83dfca);
            _badge = b.Finish(_root,"Mechanics badge",flat).transform;
        }

        private void Observe(GunneryBattery own)
        {
            var step = own.Repair;
            if (_phase == step.Phase) return;
            _visible = false;
            if (step.LocationId is System.Guid id && own.Equipment.Hull.TryGetModule(id,out var room))
            {
                _visible = true;
                _from = _to;
                // Keep the repairman on the open side of the local watch.
                float lane = room.OccupyingBrigadeIds.Count > 1 ? .75f : .52f;
                _to = new Vector2((room.Position.X+room.Definition.Size.Width*lane)*3,
                    room.Position.Deck*2+.55f);
                if (_phase+1!=step.Phase || step.Phase==0) _from = _to;
            }
            _phase = step.Phase;
        }

        internal void Sample(BastionArtillery view)
        {
            var own = view.Battle.Own;
            Observe(own);
            bool show = view.Cutaway && !view.FollowScout && _visible;
            if (_root.gameObject.activeSelf!=show) _root.gameObject.SetActive(show);
            if (!show) return;

            var delta = _to-_from;
            float vertical = Mathf.Abs(delta.y), horizontal = Mathf.Abs(delta.x);
            float travel = horizontal+vertical;
            float distance = travel*view.Progress;
            bool climbing = vertical>0 && distance<vertical;
            // Keep each change of deck vertical, even for adjacent rooms
            // of different widths. The crew then walks to its work position.
            var p = _from + new Vector2(Mathf.Sign(delta.x)*Mathf.Max(0,distance-vertical),
                Mathf.Sign(delta.y)*Mathf.Min(vertical,distance));
            _root.localPosition = new Vector3(p.x,p.y,-1.7f);
            view.Shaft.Project(_member, p.x, climbing);
            if (travel>.01f && view.Progress<.98f)
            {
                float stride = climbing ? .157f : .37f;
                int pose = Mathf.FloorToInt(distance/stride*4);
                _member.sprite = _people.Preview(climbing,climbing && delta.y<0 ? -pose : pose);
                _member.flipX = !climbing && delta.x<0;
            }
            else
            {
                _member.sprite = _standing;
                _member.flipX = true;
            }
            _badge.gameObject.SetActive(view.HudVisible && GamePreferences.DamageLabels && _member.enabled && own.Repair.State!=DamageControlState.Idle);
            _badge.localPosition = new Vector3(0,1.15f,0);
        }
    }
}
