using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BastionMarch.Presentation.Bastions
{
    // One static mesh per depth group. Distances are in the same units as BastionGridLayout.
    internal sealed class ShowcaseBatch
    {
        private readonly List<Vector3> _points = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Color32> _paint = new();
        private readonly List<int> _indices = new();
        private static readonly Vector3 Face = Vector3.back;

        internal static Color32 Paint(int c) => new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);

        private void Point(Vector3 p, Vector3 normal, int c)
        {
            _points.Add(p);
            _normals.Add(normal);
            _paint.Add(Paint(c));
        }

        private void Index(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int color, Vector3 normal)
        {
            int n = _points.Count;
            Point(a, normal, color);
            Point(b, normal, color);
            Point(c, normal, color);
            Point(d, normal, color);
            Index(n, n + 1, n + 2);
            Index(n, n + 2, n + 3);
        }

        internal void Triangle(float x, float y, float u, float v, float r, float s, float z, int color)
        {
            int n = _points.Count;
            Point(new Vector3(x,y,z), Face, color);
            Point(new Vector3(u,v,z), Face, color);
            Point(new Vector3(r,s,z), Face, color);
            Index(n, n + 1, n + 2);
        }

        internal void Rect(float x, float y, float w, float h, float z, int color)
        {
            if (w <= 0f || h <= 0f) return;
            Quad(new Vector3(x,y,z), new Vector3(x,y+h,z), new Vector3(x+w,y+h,z),
                 new Vector3(x+w,y,z), color, Face);
        }

        internal void Line(float x, float y, float u, float v, float width, float z, int color)
        {
            var a = new Vector3(x,y,z);
            var b = new Vector3(u,v,z);
            var side = new Vector3(y-v,u-x,0f).normalized * (width * .5f);
            Quad(a - side, a + side, b + side, b - side, color, Face);
        }

        internal void Disc(float x, float y, float rx, float ry, float z, int color, int sides = 10)
        {
            int n = _points.Count;
            Point(new Vector3(x,y,z), Face, color);
            for (int j = 0; j < sides; j++)
            {
                float a = j * Mathf.PI * 2f / sides;
                Point(new Vector3(x + Mathf.Cos(a)*rx, y + Mathf.Sin(a)*ry, z), Face, color);
                Index(n, n + 1 + (j + 1) % sides, n + j + 1);
            }
        }

        // Front face with glancing bevels and a return to the rear wall.
        internal void Plate(float x, float y, float w, float h, float z, int color,
            float bevel = .026f, float depth = .135f)
        {
            if (w <= 0f || h <= 0f) return;
            float b = Mathf.Min(bevel, Mathf.Min(w,h) * .32f);
            Rect(x+b, y+b, w-2*b, h-2*b, z, color);
            var a = new Vector3(x,y,z+b);
            var e = new Vector3(x,y+h,z+b);
            var f = new Vector3(x+w,y+h,z+b);
            var g = new Vector3(x+w,y,z+b);
            var t = new Vector3(x+b,y+b,z);
            var u = new Vector3(x+b,y+h-b,z);
            var v = new Vector3(x+w-b,y+h-b,z);
            var r = new Vector3(x+w-b,y+b,z);
            Quad(a,e,u,t,color,(Face+Vector3.left).normalized);
            Quad(e,f,v,u,color,(Face+Vector3.up).normalized);
            Quad(f,g,r,v,color,(Face+Vector3.right).normalized);
            Quad(g,a,t,r,color,(Face+Vector3.down).normalized);
            if (depth <= b) return;
            var back = new Vector3(0,0,depth-b);
            Quad(a,a+back,e+back,e,color,Vector3.left);
            Quad(e,e+back,f+back,f,color,Vector3.up);
            Quad(f,f+back,g+back,g,color,Vector3.right);
            Quad(g,g+back,a+back,a,color,Vector3.down);
            Quad(g+back,f+back,e+back,a+back,color,Vector3.forward);
        }

        internal GameObject Finish(Transform parent, string label, Material material)
        {
            if (_points.Count == 0) return null;
            var mesh = new Mesh {name = "Showcase " + label};
            if (_points.Count > 65535)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_points);
            mesh.SetNormals(_normals);
            mesh.SetColors(_paint);
            mesh.SetTriangles(_indices, 0);
            mesh.RecalculateBounds();
            var node = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent, false);
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            var render = node.GetComponent<MeshRenderer>();
            render.sharedMaterial = material;
            render.shadowCastingMode = ShadowCastingMode.Off;
            render.receiveShadows = false;
            return node;
        }
    }
}
