using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Builds the quads of the RealDrive/Glow shader: camera-facing glows and flat light pools.</summary>
    public sealed class GlowQuads
    {
        readonly List<Vector3> _v = new List<Vector3>(); readonly List<Vector2> _uv = new List<Vector2>(), _size = new List<Vector2>();
        readonly List<Color32> _c = new List<Color32>(); readonly List<int> _i = new List<int>();
        static readonly Vector2[] Corners = { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };

        public void Billboard(Vector3 centre, float halfSize, Color32 color) => Add(color, halfSize, centre, centre, centre, centre);

        /// <summary>Flat quad lying in the XZ plane (half widths along x and z).</summary>
        public void Flat(Vector3 centre, float halfX, float halfZ, Color32 color) =>
            Add(color, 0f, centre + new Vector3(-halfX, 0, -halfZ), centre + new Vector3(-halfX, 0, halfZ), centre + new Vector3(halfX, 0, halfZ), centre + new Vector3(halfX, 0, -halfZ));

        void Add(Color32 color, float size, params Vector3[] p)
        {
            int k = _v.Count;
            for (int n = 0; n < 4; n++) { _v.Add(p[n]); _uv.Add(Corners[n]); _size.Add(new Vector2(size, 0f)); _c.Add(color); }
            _i.Add(k); _i.Add(k + 1); _i.Add(k + 2); _i.Add(k); _i.Add(k + 2); _i.Add(k + 3);
        }

        public Mesh ToMesh(string name, float billboardPadding = 1f)
        {
            var m = new Mesh { name = name };
            m.SetVertices(_v); var normals = new Vector3[_v.Count]; for (int n = 0; n < normals.Length; n++) normals[n] = Vector3.forward; m.SetNormals(normals); m.SetUVs(0, _uv); m.SetUVs(1, _size); m.SetColors(_c); m.SetTriangles(_i, 0);
            m.RecalculateBounds();
            var b = m.bounds; b.Expand(billboardPadding * 2f); m.bounds = b;
            return m;
        }
    }
}
