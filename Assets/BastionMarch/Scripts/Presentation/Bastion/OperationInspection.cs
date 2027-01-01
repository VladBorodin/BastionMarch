using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationTheatre
    {
        private Transform _haul;
        private FirstMarchLandscape _marchGround;
        private OperationRoad _route;
        private double? _departure;
        private int _extraWatch, _rotation;
        private Vector2 _anchor, _pan;
        private bool _following;
        private float _hullScale = 1, _scoutScale = 1;
        private Vector2 _hullPan, _scoutPan;

        internal bool Parking => _route?.Parking == true;
        internal bool Parked => _route?.Parked == true;
        internal bool ToggleParking() => _route?.ToggleParking() == true;
        internal OpLift Hatch => _route?.Hatch;
        internal bool HatchRequested => _route?.HatchRequested == true;
        internal bool HatchLocked => _route?.HatchLocked == true;
        internal float HatchExtension => _route?.HatchExtension ?? 0;
        internal bool CanDeploy => _route?.CanDeploy == true;
        internal bool ToggleHatch() => _route?.ToggleHatch() == true;
        internal int Watch => _rotation < 0 ? 0 : 1 + (_rotation & 1);
        internal int Resting => _west?.Resting ?? 0;
        internal string Habitat(int id) => _west?.Habitat(id);

        internal void ChangeWatch()
        {
            if (_route != null) _extraWatch++;
        }

        private int Rotation(BastionOperation game)
        {
            _rotation = game.Run?.Stage == OpStage.March && !_route.Boost
                ? Mathf.FloorToInt(game.Transit / 60) + _extraWatch
                : -1;
            return _rotation;
        }

        private void BeginTrip(OperationHull hull, ConvoyRoute terrain)
        {
            _route = new OperationRoad(hull, terrain);
            _haul = ArtilleryField.Node(_root, "Service route");
            _flatRoute.gameObject.SetActive(false);
            _marchGround = new FirstMarchLandscape(_haul, _route.Survey, _sky, _bed, _flat);
            _marchGround.ExtendRange(_haul, _route.Survey, new[] { _bed, _nextBed }, _flat);
        }

        private void ResetInspection()
        {
            _pan = Vector2.zero;
            _hullPan = _scoutPan = Vector2.zero;
            _hullScale = _scoutScale = 1;
            _following = false;
            _departure = null;
            _extraWatch = 0;
            _rotation = -1;
            _route = null;
            _marchGround = null;
            if (!_haul) return;
            _haul.gameObject.SetActive(false);
            foreach (var filter in _haul.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh && filter.sharedMesh.name.StartsWith("Showcase ", System.StringComparison.Ordinal))
                {
                    Object.Destroy(filter.sharedMesh);
                    filter.sharedMesh = null;
                }
            Object.Destroy(_haul.gameObject);
            _haul = null;
            _flatRoute.gameObject.SetActive(true);
        }

        internal void Home(BastionOperation game)
        {
            game.Zoom = 1;
            _pan = Vector2.zero;
        }

        internal void Focus(BastionOperation game, int room)
        {
            if (_west == null || room < 0 || room >= _ours.Rooms.Count) return;
            var centre = _ours.Rooms[room].Center;
            var p = _west.Root.TransformPoint((float)centre.X, (float)centre.Y, 0);
            _pan = new Vector2(p.x, p.y) - _anchor;
            game.Zoom = Mathf.Max(game.Zoom, 2.45f);
        }

        internal void FocusExit(BastionOperation game)
        {
            if (_west == null || Hatch == null) return;
            float halfGap = _route.Ground(_route.HatchAxis) * .5f;
            var p = _west.Root.TransformPoint(_route.HatchAxis - .4f, halfGap, 0);
            _pan = new Vector2(p.x, p.y) - _anchor;
            game.Zoom = 7;
        }

        internal void Pan(Vector2 delta)
        {
            if (_camera.pixelHeight > 0)
                _pan -= delta * (2 * _camera.orthographicSize / _camera.pixelHeight);
        }

        // Orthographic zoom keeps the same hull detail under the pointer,
        // including the off-centre combat viewport and a pre-existing pan.
        internal void ZoomAt(BastionOperation game, Vector2 screen, float factor)
        {
            if (!float.IsFinite(factor) || factor <= 0) return;
            float next = Mathf.Clamp(game.Zoom * factor, .8f, 7);
            Vector2 point = _camera.ScreenToWorldPoint(screen);
            _pan += (point - _anchor - _pan) * (1 - game.Zoom / next);
            game.Zoom = next;
        }

        private void AimCamera(BastionOperation game, float x, OpPose pose)
        {
            if (_following != game.OnPatrol)
            {
                if (_following)
                {
                    _scoutScale = game.Zoom;
                    _scoutPan = _pan;
                    game.Zoom = _hullScale;
                    _pan = _hullPan;
                }
                else
                {
                    _hullScale = game.Zoom;
                    _hullPan = _pan;
                    game.Zoom = _scoutScale;
                    _pan = _scoutPan;
                }
                _following = game.OnPatrol;
            }
            var h = pose.Hull;
            bool march = _route != null;
            float focus = game.Designing ? 622 : game.Combat ? 522 : march ? 800 : 540;
            float middle = game.Designing ? 435 : game.Combat ? 356 : march ? 452 : 409;
            float span = (float)h.Width, centre = 6.6f;
            float limit = game.Combat ? 18 : 24;
            if (!_following && h.Design?.Modern == true)
            {
                // Frame the swept envelope, not the current firing solution.
                // Turning the barrels must not move the camera under the mouse.
                float rear = 0, front = span, top = (float)h.Height + 2.45f;
                foreach (var post in h.Posts)
                {
                    if (!post.InBow) rear = Mathf.Min(rear, (float)(post.Pivot.X - post.Length));
                    front = Mathf.Max(front, (float)(post.Pivot.X + post.Length));
                    top = Mathf.Max(top, (float)(post.Pivot.Y + post.Length));
                }
                x += (pose.East ? -.5f : .5f) * (rear + front - span);
                span = front - rear;
                centre = Mathf.Max(centre, (top + 2.5f) * .5f);
                limit = Mathf.Min(limit, (game.Designing ? 635 : game.Combat ? 346 : 520) / (top + 5.5f));
            }
            float scale = Mathf.Min((game.Designing ? 1160 : game.Combat ? 928 : march ? 1310 : 977) /
                (span + 12), limit) * game.Zoom;
            float height = Mathf.Max(900, 1600 / _camera.aspect);
            if (_following) scale = 23.5f * game.Zoom;
            _anchor = new Vector2(x, _following ? 2.45f : centre + (_route?.Rise ?? 0));
            float width = span * .5f;
            _pan.x = Mathf.Clamp(_pan.x, -width - 3, width + 4);
            _pan.y = Mathf.Clamp(_pan.y, -7, (float)h.Height + 4);
            _camera.orthographicSize = height / (2 * scale);
            var position = _anchor + _pan + new Vector2(800 - focus, middle - 450) / scale;
            _camera.transform.position = new Vector3(position.x, position.y, -50);
        }
    }
}
