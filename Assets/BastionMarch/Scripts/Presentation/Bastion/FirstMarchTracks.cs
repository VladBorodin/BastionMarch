using System;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal static partial class ShowcaseExterior
    {
        /// <summary>
        /// One articulated crawler. Axles are sampled from the same road stations
        /// as the hull pose. This is a follower, never a second physics simulation.
        /// </summary>
        internal sealed partial class MarchTrack
        {
            private const float PitchRadius = .70f;
            private const float ShoeHeight = .13f;
            private const float TyreRadius = .611f;
            private const float ReturnRadius = .168f;
            private const int Teeth = 13;
            private const float CrownY = -.295f;

            private readonly Transform[] _wheels, _rockers, _springs, _returns;
            private readonly Transform _drive, _idler;
            private readonly Vector2[] _centres;
            private readonly Vector2 _driveCentre, _idlerCentre;
            private readonly Belt _belt;
            private readonly Circuit _path;
            private readonly float _pitch, _restLength;
            private float _lastDistance;
            private bool _onRoad;

            internal int WheelCount => _wheels.Length;
            internal int LinkCount => _belt.Count;

            internal MarchTrack(Transform parent, int index, BastionAttachmentLocalBounds bounds, Material steel)
            {
                var root = new GameObject("March track " + index).transform;
                root.SetParent(parent, false);
                float left = (float)bounds.MinX * Pitch, right = (float)bounds.MaxX * Pitch;
                var contacts = FirstMarchRoad.GetContacts((int)bounds.MinX, (int)decimal.Ceiling(bounds.MaxX));
                _driveCentre = P(left + .88f, CrownY - PitchRadius);
                _idlerCentre = P(right - .88f, CrownY - PitchRadius);
                _drive = MountPart(root, steel, "March sprocket", DriveWheel(true));
                _idler = MountPart(root, steel, "March idler", DriveWheel(false));
                _drive.localPosition = _driveCentre;
                _idler.localPosition = _idlerCentre;

                _wheels = new Transform[contacts.Length];
                _centres = new Vector2[contacts.Length];
                for (int i = 0; i < WheelCount; i++)
                {
                    _centres[i] = P((float)contacts[i], (float)bounds.MinDeck * Deck + ShoeHeight + PitchRadius);
                    _wheels[i] = MountPart(root, steel, "March wheel " + i, Roller((index + i) % 3));
                }

                _rockers = new Transform[WheelCount / 2];
                _springs = new Transform[_rockers.Length];
                _returns = new Transform[_rockers.Length - 1];
                var frame = new Press();
                Carriage(frame, left, right);
                for (int i = 0; i < _rockers.Length; i++)
                {
                    float x = (_centres[2 * i].x + _centres[2 * i + 1].x) / 2;
                    float span = _centres[2 * i + 1].x - _centres[2 * i].x;
                    _rockers[i] = MountPart(root, steel, "March rocker " + i, Rocker(span));
                    _springs[i] = MountPart(root, steel, "March spring " + i, Spring());
                    Hanger(frame, x);
                    if (i == _returns.Length) continue;
                    float axis = (_centres[2 * i + 1].x + _centres[2 * i + 2].x) / 2;
                    _returns[i] = MountPart(root, steel, "March carrier " + i, Carrier());
                    _returns[i].localPosition = P(axis, CrownY - ReturnRadius - .087f);
                }
                frame.Mount(root, "March carriage", steel);

                _path = new Circuit(_centres.Length);
                _path.Fit(_centres, _driveCentre, _idlerCentre, null);
                _restLength = _path.Length;
                int count = Mathf.RoundToInt(_restLength * Teeth / (2 * Mathf.PI * PitchRadius));
                _pitch = _restLength / count;
                var links = Shoe(_pitch, out int pinStart);
                _belt = new Belt(MountPart(root, steel, "March links", links), count, left, right, pinStart);
                Move(0);
            }

            // Press owns all generated meshes. The showcase releases them with
            // the rest of the machine. Only individual moving parts need nodes.
            private static Transform MountPart(Transform root, Material material, string label, Press part)
            {
                part.Mount(root, label, material);
                return root.GetChild(root.childCount - 1);
            }

            internal void Sample(float distance, Func<float, float> groundLocalY)
            {
                bool changed = false;
                for (int i = 0; i < _centres.Length; i++)
                {
                    float height = groundLocalY(_centres[i].x) + ShoeHeight + PitchRadius;
                    if (height == _centres[i].y) continue;
                    _centres[i].y = height;
                    changed = true;
                }
                if (_onRoad && !changed && distance == _lastDistance) return;
                _onRoad = true;
                _path.Fit(_centres, _driveCentre, _idlerCentre, groundLocalY);
                Move(distance);
            }

            private void Move(float distance)
            {
                _lastDistance = distance;
                for (int i = 0; i < WheelCount; i++)
                {
                    _wheels[i].localPosition = _centres[i];
                    _wheels[i].localRotation = Spin(i * 41 - distance * Mathf.Rad2Deg / TyreRadius);
                }
                for (int i = 0; i < _returns.Length; i++)
                    _returns[i].localRotation = Spin(23 * i - distance * Mathf.Rad2Deg / ReturnRadius);

                for (int i = 0; i < _rockers.Length; i++)
                {
                    var a = _centres[2 * i];
                    var b = _centres[2 * i + 1];
                    var axis = (a + b) * .5f;
                    var tangent = (b - a).normalized;
                    _rockers[i].localPosition = axis;
                    _rockers[i].localRotation = Spin(Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg);
                    var joint = axis + Left(tangent) * RockerRise;
                    var cylinder = P(axis.x, HangerY) - joint;
                    _springs[i].localPosition = joint;
                    _springs[i].localRotation = Spin(-Mathf.Atan2(cylinder.x, cylinder.y) * Mathf.Rad2Deg);
                    _springs[i].localScale = new Vector3(1, cylinder.magnitude, 1);
                }

                // Pin phase at the top of the toothed sprocket stays coupled to
                // the chain even when the approach changes with suspension travel.
                _drive.localRotation = Spin(90 + (_path.CrownStart - distance) * 360 / (_pitch * Teeth));
                _idler.localRotation = Spin(-distance * Mathf.Rad2Deg / PitchRadius);
                _belt.Pose(_path, Mathf.Repeat(distance, _restLength), _pitch, _restLength);
            }

            private static Quaternion Spin(float degrees) => Quaternion.AngleAxis(degrees, Vector3.forward);
        }
    }
}
