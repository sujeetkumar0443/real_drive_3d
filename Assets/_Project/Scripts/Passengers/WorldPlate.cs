using TMPro;
using UnityEngine;

namespace RealDrive.Passengers
{
    /// <summary>
    /// PROMPT_63: a plate that stands in the world and turns to the camera: dark blue, coloured border, round icon, a white line and a coloured line in Russo One, and a small pointer at the lower left. The name card of the waiting passenger
    /// (yellow, person) and the sign at the drop-off (green, flag). Local units: plate height = 1, the origin is the tip of the pointer, the plate reaches to the right, away from the road. No collider.
    /// </summary>
    public sealed class WorldPlate : MonoBehaviour
    {
        public const float TextLeft = 1.0f, TextRight = 0.32f, MinWidth = 3.2f, MaxWidth = 6.2f, PointerX = 0.5f, PointerDrop = 0.17f, NameSize = 3.75f, LineSize = 2.65f;
        /// <summary>Plate height in pixels of a 1080 screen (as in the approved pictures), and how small it gets far away.</summary>
        public const float ScreenHeight = 70f / 1080f, FullUntil = 28f, FarAt = 60f, FarShare = 0.62f;

        [SerializeField] TextMeshPro title, line;
        [SerializeField] MeshFilter filter;
        [SerializeField] MeshRenderer plate;
        Mesh _mesh; float _width; bool _flag; float _alpha = 1f;

        public TextMeshPro Title => title;
        public TextMeshPro Line => line;
        public float Width => _width;

        /// <summary>Adds the parts to an object (the prefab builder and the drop-off sign use the same code).</summary>
        public static WorldPlate Build(GameObject go, TMP_FontAsset font)
        {
            var p = go.AddComponent<WorldPlate>(); var body = new GameObject("Card"); body.transform.SetParent(go.transform, false); p.filter = body.AddComponent<MeshFilter>(); p.plate = body.AddComponent<MeshRenderer>(); Quiet(p.plate);
            p.title = Text(go.transform, "Name", font, NameSize); p.line = Text(go.transform, "Line", font, LineSize); return p;
        }

        static void Quiet(MeshRenderer r)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        static TextMeshPro Text(Transform parent, string name, TMP_FontAsset font, float size)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); var t = go.AddComponent<TextMeshPro>(); if (font != null) t.font = font;
            t.fontSize = size; t.alignment = TextAlignmentOptions.MidlineLeft; t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow; t.color = Color.white; t.rectTransform.pivot = new Vector2(0f, 0.5f); Quiet(t.GetComponent<MeshRenderer>()); return t;
        }

        /// <summary>New content: once per target, not per frame. The plate is as wide as its longer line; a line that is too long for the widest plate gets smaller.</summary>
        public void Set(string name, string text, bool flag)
        {
            _flag = flag; title.text = name; line.text = text; line.color = flag ? TaxiMarkerArt.Drop : TaxiMarkerArt.Pickup; title.color = Color.white; _alpha = 1f;
            const float most = MaxWidth - TextLeft - TextRight; title.fontSize = Fit(title, NameSize, most); line.fontSize = Fit(line, LineSize, most);
            float wide = Mathf.Max(title.GetPreferredValues(name).x, line.GetPreferredValues(text).x); _width = Mathf.Clamp(TextLeft + wide + TextRight, MinWidth, MaxWidth);
            float left = -PointerX; Place(title, left, 0.665f); Place(line, left, 0.275f);
            title.GetComponent<MeshRenderer>().sortingOrder = line.GetComponent<MeshRenderer>().sortingOrder = TaxiMarkerArt.TextOrder;
            plate.sharedMaterial = TaxiMarkerArt.Material; plate.sortingOrder = TaxiMarkerArt.PlateOrder; filter.sharedMesh = BuildMesh(left);
        }

        static float Fit(TextMeshPro t, float size, float most) { t.fontSize = size; float w = t.GetPreferredValues(t.text).x; return w > most ? size * most / w : size; }
        void Place(TextMeshPro t, float left, float y) { t.rectTransform.sizeDelta = new Vector2(_width - TextLeft - TextRight * 0.5f, 0.5f); t.rectTransform.localPosition = new Vector3(left + TextLeft, PointerDrop + y, -0.01f); }

        Mesh BuildMesh(float left)
        {
            const float m = 0.06f; float x0 = -m, x1 = _width + m, y0 = -PointerDrop - m, y1 = 1f + m; var data = new Vector4(_width, 0f, _flag ? 1f : 0f, 0f);
            if (_mesh == null) _mesh = new Mesh { name = "TaxiPlate", hideFlags = HideFlags.DontSave }; else _mesh.Clear();
            _mesh.vertices = new[] { new Vector3(left + x0, PointerDrop + y0), new Vector3(left + x0, PointerDrop + y1), new Vector3(left + x1, PointerDrop + y1), new Vector3(left + x1, PointerDrop + y0) };
            _mesh.SetUVs(0, new[] { new Vector3(x0, y0, 7f), new Vector3(x0, y1, 7f), new Vector3(x1, y1, 7f), new Vector3(x1, y0, 7f) }); _mesh.SetUVs(1, new[] { data, data, data, data }); _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; _mesh.RecalculateBounds(); return _mesh;
        }

        /// <summary>Plate height in metres so that it is never larger on the screen than in the approved pictures: 70 of 1080 pixels up to 28 m, then smaller, down to 62 percent at 60 m.</summary>
        public static float HeightAt(float depth, float fieldOfView, float aspect)
        {
            float share = ScreenHeight * Mathf.Lerp(1f, FarShare, Mathf.InverseLerp(FullUntil, FarAt, depth)) * Mathf.Min(1f, aspect / (16f / 9f)); return Mathf.Max(0.05f, depth) * 2f * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * share;
        }

        /// <summary>Once per frame: the pointer's tip at a place, the plate turned to the camera.</summary>
        public void Face(Vector3 tip, Camera cam, float alpha)
        {
            transform.position = tip; if (cam != null) { var c = cam.transform; transform.rotation = c.rotation; transform.localScale = Vector3.one * HeightAt(Vector3.Dot(tip - c.position, c.forward), cam.fieldOfView, cam.aspect); }
            if (Mathf.Abs(alpha - _alpha) > 0.004f) { _alpha = alpha; title.alpha = alpha; line.alpha = alpha; }
            TaxiMarkerArt.SetPlateVisible(alpha);
        }

        void OnDestroy() { if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); } }
    }
}