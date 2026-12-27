using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Passengers
{
    /// <summary>
    /// PROMPT_63: the one material and the one mesh of the taxi target (shader Resources/Shaders/TaxiMarker): box, walls, posts, beam, pin, light circle, sign post; the plates of the name card and the sign (<see cref="WorldPlate"/>) use the same material.
    /// Only one target exists at a time, so colour, pin and visibility are properties of the material. Nothing here is created twice or per frame.
    /// </summary>
    public static class TaxiMarkerArt
    {
        public static readonly Color Pickup = new Color32(255, 212, 18, 255), Drop = new Color32(52, 236, 104, 255);
        public const int BoxOrder = 10, PlateOrder = 13, TextOrder = 14;
        static readonly int ColourId = Shader.PropertyToID("_Colour"), CheckId = Shader.PropertyToID("_Check"), PinTexId = Shader.PropertyToID("_PinTex"), PinAspectId = Shader.PropertyToID("_PinAspect"), VisId = Shader.PropertyToID("_Vis");
        static Material s_material; static Mesh s_mesh; static Vector4 s_vis = Vector4.one;

        public static Material Material
        {
            get
            {
                if (s_material != null) return s_material;
                var shader = Resources.Load<Shader>("Shaders/TaxiMarker"); if (shader == null) return null;
                s_material = new Material(shader) { name = "TaxiMarker (shared)", hideFlags = HideFlags.DontSave }; SetTarget(true); return s_material;
            }
        }

        /// <summary>Taxi yellow with black and yellow checkers and the person pin, or green with black and white checkers and the flag pin.</summary>
        public static void SetTarget(bool pickup)
        {
            var m = Material; if (m == null) return; var c = pickup ? Pickup : Drop; m.SetColor(ColourId, c); m.SetColor(CheckId, pickup ? c : Color.white);
            var pin = IconLibrary.Get(pickup ? IconId.PinPickup : IconId.PinDropoff); if (pin == null) return; m.SetTexture(PinTexId, pin.texture); m.SetFloat(PinAspectId, pin.rect.width / pin.rect.height);
        }

        /// <summary>What is visible, 0 to 1: box, pin with beam, and the strength of the glow (weaker at night). The plate has its own value.</summary>
        public static void SetVisible(float box, float pin, float glow) { s_vis.x = box; s_vis.y = pin; s_vis.w = glow; Apply(); }
        public static void SetPlateVisible(float plate) { if (Mathf.Approximately(s_vis.z, plate)) return; s_vis.z = plate; Apply(); }
        public static Vector4 Visible => s_vis;
        static void Apply() { var m = Material; if (m != null) m.SetVector(VisId, s_vis); }

        // ------------------------------------------------------------------ mesh
        enum Kind { Ground = 0, Wall = 1, Post = 2, Beam = 3, Pin = 4, Spot = 5, SignPost = 6 }
        const int Across = 2, Along = 6;

        /// <summary>The shared mesh. Positions are only "which corner": the shader puts the parts at their place with the material's numbers.</summary>
        public static Mesh Mesh
        {
            get
            {
                if (s_mesh != null) return s_mesh;
                var v = new System.Collections.Generic.List<Vector3>(); var uv = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>();
                void Quad(Kind k, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
                {
                    int n = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); foreach (var q in new[] { ua, ub, uc, ud }) uv.Add(new Vector3(q.x, q.y, (float)k)); t.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
                }
                Vector2 V(float x, float y) => new Vector2(x, y);
                // the light circle and the sign post first: they lie furthest away from the driver's lane and never cover the box
                Quad(Kind.Spot, new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1), V(-1, -1), V(-1, 1), V(1, 1), V(1, -1));
                Quad(Kind.SignPost, Vector3.zero, Vector3.up, Vector3.up, Vector3.zero, V(-1, 0), V(-1, 1), V(1, 1), V(1, 0));
                for (int x = 0; x < Across; x++) for (int z = 0; z < Along; z++)
                    {
                        float x0 = x * 2f / Across - 1f, x1 = (x + 1) * 2f / Across - 1f, z0 = z * 2f / Along - 1f, z1 = (z + 1) * 2f / Along - 1f;
                        Quad(Kind.Ground, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), new Vector3(x1, 0, z0), default, default, default, default);
                    }
                void Wall(Vector3 a, Vector3 b) => Quad(Kind.Wall, a, a + Vector3.up, b + Vector3.up, b, V(0, 0), V(0, 1), V(1, 1), V(1, 0));
                Vector3 fl = new Vector3(-1, 0, 1), fr = new Vector3(1, 0, 1), bl = new Vector3(-1, 0, -1), br = new Vector3(1, 0, -1), ml = new Vector3(-1, 0, 0), mr = new Vector3(1, 0, 0);
                Wall(fl, fr); Wall(bl, ml); Wall(ml, fl); Wall(br, mr); Wall(mr, fr); Wall(bl, br);
                foreach (var c in new[] { fl, fr, bl, br }) Quad(Kind.Post, c, c + Vector3.up, c + Vector3.up, c, V(-1, 0), V(-1, 1), V(1, 1), V(1, 0));
                Quad(Kind.Beam, Vector3.zero, Vector3.up, Vector3.up, Vector3.zero, V(-1, 0), V(-1, 1), V(1, 1), V(1, 0));
                Quad(Kind.Pin, Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, V(0, 0), V(0, 1), V(1, 1), V(1, 0));
                s_mesh = new Mesh { name = "TaxiTarget (shared)", hideFlags = HideFlags.DontSave }; s_mesh.SetVertices(v); s_mesh.SetUVs(0, uv); s_mesh.SetTriangles(t, 0);
                s_mesh.bounds = new Bounds(new Vector3(0f, 15f, 0f), new Vector3(40f, 60f, 40f));   // pin, sign post and light circle are placed by the shader
                return s_mesh;
            }
        }
    }
}