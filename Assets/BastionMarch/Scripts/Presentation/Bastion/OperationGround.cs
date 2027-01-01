using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationTheatre
    {
        private static readonly int Footprint = Shader.PropertyToID("_Footprint");
        private static readonly int HullAxis = Shader.PropertyToID("_HullAxis");
        private static readonly int SurveyFrame = Shader.PropertyToID("_SurveyFrame");

        private void ProjectGround(OperationHull hull, OpPose pose, float x, float anchor, float distance)
        {
            // Pan changes the observer, never the material coordinates of
            // gravel, tyre marks or shadows. Both horizons use the observer.
            var landscape = _marchGround ?? _ground;
            landscape.OperationView(anchor + _pan.x, distance + _pan.x,
                (_route?.Rise ?? 0) + _pan.y, _route != null);
            landscape.Cover(_camera);

            // The camera is periodically rebased. Cancel the integer shift
            // only, so rounding in subject interpolation cannot creep into UVs.
            float origin = Mathf.Round((distance - anchor) / 576) * 576;
            Cast(_bed, _west, pose, x, origin, (float)hull.Width);
            Cast(_nextBed, _west, pose, x, origin, (float)hull.Width);
        }

        private void ProjectScope(OperationModel model, OpPose pose) =>
            Cast(_bed2, model, pose, 100, 0, (float)pose.Hull.Width);

        private static void Cast(Material bed, OperationModel model, OpPose pose, float x, float origin, float width)
        {
            var axis = pose.WorldVector(new OpPoint(1, 0));
            bed.SetVector(HullAxis, new Vector4(x, (float)pose.Y, (float)axis.X, (float)axis.Y));
            bed.SetVector(SurveyFrame, new Vector4(origin, width, 0, 0));
            bed.SetTexture(Footprint, model.Footprint);
        }
    }

    internal sealed partial class OperationModel
    {
        internal Texture2D Footprint => _bogie.Contact.Texture;
    }

    internal static partial class ShowcaseExterior
    {
        internal sealed partial class MarchTrack
        {
            internal float FirstRoller => _centres[0].x;
            internal float LastRoller => _centres[^1].x;
        }

        // A single longitudinal contact mask in hull metres. The surveyed
        // mesh supplies elevation at each fragment, including on slopes.
        internal sealed class GroundContact
        {
            private readonly byte[] _values = new byte[1024];
            private readonly float _scale;
            internal Texture2D Texture { get; }

            internal GroundContact(float width)
            {
                _scale = _values.Length / width;
                Texture = new Texture2D(_values.Length, 1, TextureFormat.R8, false, true)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave,
                    name = "Operation contact footprint"
                };
            }

            internal void Clear() => Array.Clear(_values, 0, _values.Length);

            internal void Add(float start, float end, float feather, float strength = 1)
            {
                int low = Mathf.Max(0, Mathf.FloorToInt((start - feather) * _scale));
                int high = Mathf.Min(_values.Length, Mathf.CeilToInt((end + feather) * _scale));
                for (int i = low; i < high; i++)
                {
                    float x = (i + .5f) / _scale;
                    float falloff = Mathf.Max(start - x, x - end) / feather;
                    int weight = Mathf.RoundToInt(255 * strength * Mathf.SmoothStep(1, 0, falloff));
                    if (weight > _values[i]) _values[i] = (byte)weight;
                }
            }

            internal void Upload()
            {
                Texture.SetPixelData(_values, 0);
                Texture.Apply(false, false);
            }
        }
    }
}
