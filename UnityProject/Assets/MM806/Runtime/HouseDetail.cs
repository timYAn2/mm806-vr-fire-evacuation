// Detail layer of the runtime-built house (pure visuals, no colliders, no rule changes):
// skirting and crown mouldings, door casings and panelled door leaves, windows on the exterior
// walls, one ceiling fixture per room, switch plates, room props (kitchen, bath, bed, laundry,
// mudroom, living room, hallway) and fake contact shadows. Most static pieces are merged into a few
// meshes (Parts) per material so the static batcher has little left to do.
using System.Collections.Generic;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    /// <summary>
    /// Small mesh accumulator: boxes, low-poly cylinders, ellipsoids, quads and gable prisms, one sub-mesh
    /// per material. Coordinates are local to the object the mesh is built under. Vertex colours are white
    /// (Sprites/Default tinting needs them on some graphics APIs). Built meshes stay readable, so they can
    /// be static-batched at runtime.
    /// </summary>
    internal class Parts
    {
        public static int TotalTriangles;

        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> norms = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Material> mats = new List<Material>();
        readonly List<List<int>> tris = new List<List<int>>();

        public bool Empty { get { return verts.Count == 0; } }

        List<int> Sub(Material m)
        {
            int i = mats.IndexOf(m);
            if (i < 0) { mats.Add(m); tris.Add(new List<int>()); i = mats.Count - 1; }
            return tris[i];
        }

        int V(Vector3 p, Vector3 n, Vector2 uv) { verts.Add(p); norms.Add(n); uvs.Add(uv); return verts.Count - 1; }

        /// <summary>Adds a triangle facing along n (winding fixed automatically for Unity's clockwise front faces).</summary>
        void Tri(List<int> t, int a, int b, int c, Vector3 n)
        {
            if (Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), n) < 0f) { int k = b; b = c; c = k; }
            t.Add(a); t.Add(b); t.Add(c);
        }

        /// <summary>Quad p0..p3 (convex, in order). UVs: p0 (0,0), p1 (0,v), p2 (u,v), p3 (u,0).</summary>
        public void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, Material m, Vector2 uvMax)
        {
            var t = Sub(m);
            int a = V(p0, n, Vector2.zero), b = V(p1, n, new Vector2(0f, uvMax.y)), c = V(p2, n, uvMax), d = V(p3, n, new Vector2(uvMax.x, 0f));
            Tri(t, a, b, c, n);
            Tri(t, a, c, d, n);
        }

        /// <summary>Centred quad with half-extent vectors hu, hv, facing n; UVs 0..1.</summary>
        public void QuadC(Vector3 c, Vector3 hu, Vector3 hv, Vector3 n, Material m)
        {
            Quad(c - hu - hv, c - hu + hv, c + hu + hv, c + hu - hv, n, m, Vector2.one);
        }

        /// <summary>Horizontal quad facing up (contact shadows, ground paint).</summary>
        public void QuadH(Vector3 c, float sx, float sz, Material m)
        {
            QuadC(c, new Vector3(sx * 0.5f, 0, 0), new Vector3(0, 0, sz * 0.5f), Vector3.up, m);
        }

        static readonly Vector3[] FaceN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] FaceV = { Vector3.up, Vector3.up, Vector3.forward, Vector3.forward, Vector3.up, Vector3.up };

        static float Ext(Vector3 a, Vector3 h) { return Mathf.Abs(a.x) * h.x + Mathf.Abs(a.y) * h.y + Mathf.Abs(a.z) * h.z; }

        public void Box(Vector3 c, Vector3 size, Material m) { Box(c, size, m, Quaternion.identity, 1f); }

        /// <summary>Box (24 verts, 12 tris). UVs are in metres / tile, so shared textured materials tile at world scale.</summary>
        public void Box(Vector3 c, Vector3 size, Material m, Quaternion r, float tile = 1f)
        {
            var h = size * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 N = FaceN[f], Vv = FaceV[f], U = Vector3.Cross(N, Vv);
                float en = Ext(N, h), eu = Ext(U, h), ev = Ext(Vv, h);
                if (eu < 1e-5f || ev < 1e-5f) continue;
                Vector3 cn = c + r * (N * en), du = r * (U * eu), dv = r * (Vv * ev);
                Quad(cn - du - dv, cn - du + dv, cn + du + dv, cn + du - dv, r * N, m, new Vector2(2f * eu / tile, 2f * ev / tile));
            }
        }

        /// <summary>Low-poly (optionally tapered) cylinder along the local Y axis of r, centred at c.</summary>
        public void Cyl(Vector3 c, Quaternion r, float rBottom, float rTop, float height, int sides, Material m, bool caps = true)
        {
            var t = Sub(m);
            int start = verts.Count;
            float hh = height * 0.5f;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var n = r * dir;
                V(c + r * (dir * rBottom + Vector3.down * hh), n, new Vector2((float)i / sides, 0f));
                V(c + r * (dir * rTop + Vector3.up * hh), n, new Vector2((float)i / sides, 1f));
            }
            for (int i = 0; i < sides; i++)
            {
                float am = (i + 0.5f) * Mathf.PI * 2f / sides;
                var fn = r * new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am));
                int b0 = start + 2 * i, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                if (rTop > 1e-5f && rBottom > 1e-5f) { Tri(t, b0, t0, t1, fn); Tri(t, b0, t1, b1, fn); }
                else if (rTop > 1e-5f) Tri(t, b0, t0, t1, fn);   // apex at the bottom
                else Tri(t, b0, t1, b1, fn);                       // apex at the top
            }
            if (!caps) return;
            for (int s = 0; s < 2; s++)
            {
                float rad = s == 0 ? rTop : rBottom;
                if (rad < 1e-5f) continue;
                var up = s == 0 ? Vector3.up : Vector3.down;
                var n = r * up;
                int ci = V(c + r * (up * hh), n, new Vector2(0.5f, 0.5f));
                int ring = verts.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    V(c + r * (dir * rad + up * hh), n, new Vector2(0.5f + 0.5f * dir.x, 0.5f + 0.5f * dir.z));
                }
                for (int i = 0; i < sides; i++) Tri(t, ci, ring + i, ring + (i + 1) % sides, n);
            }
        }

        /// <summary>Low-poly ellipsoid (UV sphere) with smooth normals.</summary>
        public void Sphere(Vector3 c, Vector3 radii, int lon, int lat, Material m)
        {
            var t = Sub(m);
            int start = verts.Count;
            for (int j = 0; j <= lat; j++)
            {
                float th = Mathf.PI * j / lat;
                for (int i = 0; i <= lon; i++)
                {
                    float ph = Mathf.PI * 2f * i / lon;
                    var u = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    var n = new Vector3(u.x / radii.x, u.y / radii.y, u.z / radii.z).normalized;
                    V(c + Vector3.Scale(u, radii), n, new Vector2((float)i / lon, 1f - (float)j / lat));
                }
            }
            for (int j = 0; j < lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    int a = start + j * (lon + 1) + i, b = a + lon + 1, cc = b + 1, d = a + 1;
                    var fn = (verts[a] + verts[cc]) * 0.5f - c;
                    if (j > 0) Tri(t, b, a, d, fn);
                    if (j < lat - 1) Tri(t, b, d, cc, fn);
                }
        }

        /// <summary>Flat ring in the XZ plane facing up.</summary>
        public void Annulus(Vector3 c, float rIn, float rOut, int seg, Material m)
        {
            var t = Sub(m);
            int start = verts.Count;
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                V(c + dir * rIn, Vector3.up, new Vector2((float)i / seg, 0f));
                V(c + dir * rOut, Vector3.up, new Vector2((float)i / seg, 1f));
            }
            for (int i = 0; i < seg; i++)
            {
                int a = start + 2 * i;
                Tri(t, a, a + 1, a + 3, Vector3.up);
                Tri(t, a, a + 3, a + 2, Vector3.up);
            }
        }

        /// <summary>
        /// Triangular prism: base along local z (width), apex up (height), extruded along local x (depth).
        /// baseCentre is the middle of the base edge, at mid depth.
        /// </summary>
        public void Gable(Vector3 baseCentre, Quaternion r, float width, float height, float depth, Material m, float tile = 1f)
        {
            float hw = width * 0.5f, hd = depth * 0.5f;
            for (int s = -1; s <= 1; s += 2)
            {
                var off = new Vector3(s * hd, 0, 0);
                Vector3 a = baseCentre + r * (off + new Vector3(0, 0, -hw)), b = baseCentre + r * (off + new Vector3(0, 0, hw)), c = baseCentre + r * (off + new Vector3(0, height, 0));
                var n = r * new Vector3(s, 0, 0);
                var tl = Sub(m);
                int ia = V(a, n, new Vector2(0, 0)), ib = V(b, n, new Vector2(width / tile, 0)), ic = V(c, n, new Vector2(hw / tile, height / tile));
                Tri(tl, ia, ib, ic, n);
            }
            Vector3 A0 = baseCentre + r * new Vector3(-hd, 0, -hw), A1 = baseCentre + r * new Vector3(hd, 0, -hw);
            Vector3 B0 = baseCentre + r * new Vector3(-hd, 0, hw), B1 = baseCentre + r * new Vector3(hd, 0, hw);
            Vector3 C0 = baseCentre + r * new Vector3(-hd, height, 0), C1 = baseCentre + r * new Vector3(hd, height, 0);
            float sl = Mathf.Sqrt(hw * hw + height * height);
            Quad(A0, A1, B1, B0, r * Vector3.down, m, new Vector2(depth / tile, width / tile));
            Quad(A0, A1, C1, C0, r * new Vector3(0, hw, -height).normalized, m, new Vector2(depth / tile, sl / tile));
            Quad(B0, B1, C1, C0, r * new Vector3(0, hw, height).normalized, m, new Vector2(depth / tile, sl / tile));
        }

        public GameObject Build(Transform parent, string name)
        {
            if (verts.Count == 0) return null;
            var mesh = new Mesh { name = "MM806_" + name };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            var cols = new Color32[verts.Count];
            for (int i = 0; i < cols.Length; i++) cols[i] = new Color32(255, 255, 255, 255);
            mesh.colors32 = cols;
            mesh.subMeshCount = mats.Count;
            int count = 0;
            for (int i = 0; i < mats.Count; i++) { mesh.SetTriangles(tris[i], i); count += tris[i].Count / 3; }
            mesh.RecalculateBounds();
            TotalTriangles += count;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats.ToArray();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }
    }

    public static class HouseDetail
    {
        internal static MaterialLibrary lib;
        internal static AssetCatalog cat;
        static float H = 2.6f, T = 0.15f;
        const float DH = HouseBuilder.DoorHeight;
        static readonly Vector3 HouseCentre = new Vector3(6f, 0f, 4.5f);

        internal static readonly Color TrimWhite = new Color(0.93f, 0.92f, 0.88f);
        internal static readonly Color Steel = new Color(0.72f, 0.73f, 0.75f);
        internal static readonly Color Nickel = new Color(0.66f, 0.66f, 0.68f);
        internal static readonly Color Dark = new Color(0.1f, 0.1f, 0.11f);
        internal static readonly Color WarmShade = new Color(1f, 0.88f, 0.66f);
        static readonly Color DoorWood = new Color(0.47f, 0.31f, 0.18f);
        static readonly Color BackDoorTrim = new Color(0.22f, 0.37f, 0.28f);
        static readonly Color Walnut = new Color(0.33f, 0.22f, 0.14f);

        // ---------- shared materials ----------
        /// <summary>Shared lit colour, quantised to 1/20 steps so near-identical colours share one material (fewer draw calls).</summary>
        internal static Material M(Color c)
        {
            return lib.LitColor(new Color(Mathf.Round(c.r * 20f) / 20f, Mathf.Round(c.g * 20f) / 20f, Mathf.Round(c.b * 20f) / 20f, 1f));
        }
        internal static Material Or(Material tex, Color c) { return tex != null ? tex : lib.LitColor(c); }

        static readonly Dictionary<Color32, Material> unlitCache = new Dictionary<Color32, Material>();
        static readonly Dictionary<Color32, Material> glassCache = new Dictionary<Color32, Material>();

        /// <summary>Shared unlit colour (glowing windows, lamp lenses, ground paint).</summary>
        internal static Material Unlit(Color c)
        {
            var key = (Color32)c;
            Material m;
            if (unlitCache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(lib.unlit) { name = "MM806_Unlit_" + key.r + "_" + key.g + "_" + key.b };
            m.color = c;
            unlitCache[key] = m;
            return m;
        }

        /// <summary>Shared transparent tint (window panes).</summary>
        internal static Material Glass(Color c)
        {
            var key = (Color32)c;
            Material m;
            if (glassCache.TryGetValue(key, out m) && m != null) return m;
            m = new Material(lib.transparent) { name = "MM806_Glass_" + key.r + "_" + key.g + "_" + key.b + "_" + key.a };
            m.color = c;
            glassCache[key] = m;
            return m;
        }

        static Material shadowMat, stripMat;
        static Texture2D gradientTex;

        /// <summary>One shared soft-dot contact-shadow material (black, alpha 0.45) so every blob batches.</summary>
        internal static Material ShadowMat()
        {
            if (shadowMat != null) return shadowMat;
            shadowMat = new Material(lib.transparent) { name = "MM806_ContactShadow" };
            shadowMat.mainTexture = MaterialLibrary.SoftDot();
            shadowMat.color = new Color(0f, 0f, 0f, 0.45f);
            return shadowMat;
        }

        /// <summary>Floor-wall darkening strip: alpha falls off from the wall (v = 0) into the room (v = 1).</summary>
        static Material StripMat()
        {
            if (stripMat != null) return stripMat;
            if (gradientTex == null)
            {
                gradientTex = new Texture2D(2, 32, TextureFormat.RGBA32, false) { name = "MM806_WallGradient", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[64];
                for (int y = 0; y < 32; y++)
                {
                    float v = y / 31f;
                    byte a = (byte)(255f * (1f - v) * (1f - v));
                    px[y * 2] = px[y * 2 + 1] = new Color32(255, 255, 255, a);
                }
                gradientTex.SetPixels32(px);
                gradientTex.Apply();
            }
            stripMat = new Material(lib.transparent) { name = "MM806_WallStrip" };
            stripMat.mainTexture = gradientTex;
            stripMat.color = new Color(0f, 0f, 0f, 0.25f);
            return stripMat;
        }

        static Material TrimMat() { return Or(cat != null ? cat.paintedWood : null, TrimWhite); }

        // ---------- model helpers ----------
        internal static bool WorldBounds(GameObject go, out Bounds b)
        {
            b = new Bounds();
            if (go == null) return false;
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return false;
            b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return true;
        }

        /// <summary>Uniformly shrinks a placed model so its footprint fits maxX x maxZ, keeping its base centre.</summary>
        internal static void FitFootprint(GameObject go, float maxX, float maxZ)
        {
            Bounds b;
            if (!WorldBounds(go, out b) || b.size.x < 1e-4f || b.size.z < 1e-4f) return;
            float k = Mathf.Min(1f, Mathf.Min(maxX / b.size.x, maxZ / b.size.z));
            if (k >= 0.999f) return;
            var anchor = new Vector3(b.center.x, b.min.y, b.center.z);
            go.transform.localScale *= k;
            WorldBounds(go, out b);
            go.transform.position += anchor - new Vector3(b.center.x, b.min.y, b.center.z);
        }

        /// <summary>Moves a wall-mounted model so its back sits `gap` in front of a wall face (normal = axis-aligned room-facing direction).</summary>
        internal static void AgainstWall(GameObject go, Vector3 normal, float face, float gap = 0.02f)
        {
            Bounds b;
            if (!WorldBounds(go, out b)) return;
            var p = go.transform.position;
            if (normal.x > 0.5f) p.x += face + gap - b.min.x;
            else if (normal.x < -0.5f) p.x += face - gap - b.max.x;
            else if (normal.z > 0.5f) p.z += face + gap - b.min.z;
            else if (normal.z < -0.5f) p.z += face - gap - b.max.z;
            go.transform.position = p;
        }

        static GameObject Place(Transform parent, string key, float x, float z, float yaw, float height, float y = 0f)
        {
            return HouseBuilder.PlaceGo(cat, parent, key, x, z, yaw, height, y);
        }

        static Vector3 Abs(Vector3 v) { return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)); }

        /// <summary>Box size from an along axis, a height and a perpendicular axis (axis-aligned walls).</summary>
        static Vector3 Sz(Vector3 along, float a, float y, Vector3 perp, float p) { return Abs(along) * a + Vector3.up * y + Abs(perp) * p; }

        static readonly List<Vector4> shadowRects = new List<Vector4>();
        static void Shadow(float cx, float cz, float sx, float sz) { shadowRects.Add(new Vector4(cx, cz, sx, sz)); }

        internal static void Begin(MaterialLibrary l, AssetCatalog c, float wallHeight, float wallThickness)
        {
            lib = l; cat = c; H = wallHeight; T = wallThickness;
            shadowRects.Clear();
        }

        // =====================================================================================
        // Door leaves (children of the door pivot, so DoorView swings them; one merged mesh per leaf)
        // =====================================================================================

        internal static void DoorLeaf(LayoutDoor d, Transform pivot, bool backDoor)
        {
            bool alongX = d.axis == "x";
            Vector3 along = alongX ? Vector3.right : Vector3.forward, perp = alongX ? Vector3.forward : Vector3.right;
            var open = Quaternion.Euler(0f, 90f * d.swing, 0f) * along;
            var swingSide = perp * Mathf.Sign(Vector3.Dot(open, perp));
            var p = new Parts();
            Material wood = backDoor ? M(BackDoorTrim) : Or(cat != null ? cat.door : null, DoorWood * 0.85f);
            Material metal = backDoor ? M(new Color(0.25f, 0.22f, 0.2f)) : M(Nickel);
            LeafDetail(p, Vector3.zero, along, perp, d.width, 0.025f, backDoor, wood, metal, 3, swingSide);
            p.Build(pivot, "LeafDetail");
        }

        /// <summary>Four-panel moulding, glass frame and muntins (back door), knob with rose on each face, hinges.</summary>
        static void LeafDetail(Parts p, Vector3 o, Vector3 along, Vector3 perp, float w, float halfT, bool glass, Material wood, Material metal, int faceMask, Vector3 swingSide)
        {
            float lw = w - 0.04f, a0 = 0.02f, stile = 0.11f, mid = 0.1f;
            float pw = (lw - 2f * stile - mid) / 2f;
            const float sw = 0.022f, proud = 0.008f;
            for (int s = -1; s <= 1; s += 2)
            {
                if ((faceMask & (s > 0 ? 1 : 2)) == 0) continue;
                float off = halfT + proud * 0.5f;
                for (int col = 0; col < 2; col++)
                {
                    float ac0 = a0 + stile + col * (pw + mid), ac1 = ac0 + pw;
                    int rows = glass ? 1 : 2;
                    for (int row = 0; row < rows; row++)
                    {
                        float y0 = row == 0 ? 0.2f : 1.07f, y1 = row == 0 ? 0.88f : 1.93f;
                        var cpos = o + perp * (s * off);
                        p.Box(cpos + along * ((ac0 + ac1) / 2f) + Vector3.up * (y0 + sw / 2f), Sz(along, pw, sw, perp, proud), wood);
                        p.Box(cpos + along * ((ac0 + ac1) / 2f) + Vector3.up * (y1 - sw / 2f), Sz(along, pw, sw, perp, proud), wood);
                        p.Box(cpos + along * (ac0 + sw / 2f) + Vector3.up * ((y0 + y1) / 2f), Sz(along, sw, y1 - y0, perp, proud), wood);
                        p.Box(cpos + along * (ac1 - sw / 2f) + Vector3.up * ((y0 + y1) / 2f), Sz(along, sw, y1 - y0, perp, proud), wood);
                    }
                }
                if (glass)
                {
                    // glass pane box in HouseBuilder: centre (w/2, 1.45), 0.6 w x 0.6 m, 0.07 thick
                    float gw = w * 0.6f, gz = 0.035f + 0.006f, fw = 0.04f;
                    var gc = o + along * (w / 2f) + Vector3.up * 1.45f + perp * (s * gz);
                    p.Box(gc + Vector3.up * (0.3f + fw / 2f), Sz(along, gw + 2f * fw, fw, perp, 0.012f), wood);
                    p.Box(gc - Vector3.up * (0.3f + fw / 2f), Sz(along, gw + 2f * fw, fw, perp, 0.012f), wood);
                    p.Box(gc + along * (gw / 2f + fw / 2f), Sz(along, fw, 0.6f, perp, 0.012f), wood);
                    p.Box(gc - along * (gw / 2f + fw / 2f), Sz(along, fw, 0.6f, perp, 0.012f), wood);
                    p.Box(gc, Sz(along, 0.025f, 0.6f, perp, 0.01f), wood);          // muntins
                    p.Box(gc, Sz(along, gw, 0.025f, perp, 0.01f), wood);
                }
                // knob: rose, neck and ball
                var n = perp * s;
                var rot = Quaternion.FromToRotation(Vector3.up, n);
                var kb = o + along * (w - 0.08f) + Vector3.up * 1.0f;
                float face = halfT;
                p.Cyl(kb + n * (face + 0.005f), rot, 0.032f, 0.032f, 0.01f, 10, metal);
                p.Cyl(kb + n * (face + 0.01f + 0.0175f), rot, 0.009f, 0.011f, 0.035f, 6, metal);
                p.Sphere(kb + n * (face + 0.045f + 0.022f), new Vector3(0.028f, 0.028f, 0.028f), 8, 6, metal);
            }
            if (swingSide != Vector3.zero)
                for (int k = 0; k < 2; k++)
                {
                    var hc = o + along * 0.085f + Vector3.up * (k == 0 ? 0.28f : 1.78f) + swingSide * (halfT + 0.003f);
                    p.Box(hc, Sz(along, 0.03f, 0.1f, swingSide, 0.006f), metal);
                    p.Cyl(o + along * 0.072f + Vector3.up * (k == 0 ? 0.28f : 1.78f) + swingSide * (halfT + 0.008f), Quaternion.identity, 0.008f, 0.008f, 0.1f, 6, metal);
                }
        }

        // =====================================================================================
        // Interior detail (all static, built under staticRoot/Detail)
        // =====================================================================================

        public static void BuildInterior(BuiltHouse h, HouseLayout layout, Transform furniture)
        {
            var root = new GameObject("Detail").transform;
            root.SetParent(h.staticRoot, false);
            var lampsRoot = new GameObject("Lamps").transform;
            lampsRoot.SetParent(h.root, false);

            var trim = new Parts();    // mouldings, casings, window frames
            var misc = new Parts();    // everything else, one sub-mesh per colour
            var shadows = new Parts(); // contact shadows and floor-wall strips (two shared transparent materials)

            Mouldings(layout, trim);
            DoorFrames(layout, trim, misc);
            Windows(h, root, trim, misc);
            Lamps(h, root, lampsRoot, misc);
            Switches(misc);
            Kitchen(furniture, misc);
            Laundry(furniture, misc);
            Mudroom(furniture, misc);
            Living(furniture, misc);
            Hallway(furniture, misc);
            Bedroom(furniture, misc);
            Bathroom(misc);

            FurnitureShadows(h.root, furniture);
            foreach (var r in shadowRects) shadows.QuadH(new Vector3(r.x, 0.026f, r.y), r.z, r.w, ShadowMat());
            FloorStrips(layout, shadows);

            trim.Build(root, "Trim");
            misc.Build(root, "Props");
            shadows.Build(root, "ContactShadows");
        }

        static bool IsExterior(LayoutWall w)
        {
            return (w.x1 == 0f && w.x2 == 0f) || (w.x1 == 12f && w.x2 == 12f) || (w.z1 == 0f && w.z2 == 0f) || (w.z1 == 9f && w.z2 == 9f);
        }

        // ---------- skirting and crown ----------
        static void Mouldings(HouseLayout layout, Parts trim)
        {
            var m = TrimMat();
            foreach (var w in layout.walls)
                WallTrim(trim, m, new Vector3(w.x1, 0, w.z1), new Vector3(w.x2, 0, w.z2), IsExterior(w), true);
            foreach (var d in layout.doors)
            {
                if (d.tutorial) continue;
                bool alongX = d.axis == "x";
                var a = new Vector3(d.hinge_x, 0, d.hinge_z);
                var b = a + (alongX ? Vector3.right : Vector3.forward) * d.width;
                bool ext = alongX ? (d.hinge_z == 0f || d.hinge_z == 9f) : (d.hinge_x == 0f || d.hinge_x == 12f);
                WallTrim(trim, m, a, b, ext, false);
            }
        }

        static void WallTrim(Parts p, Material m, Vector3 a, Vector3 b, bool ext, bool skirting)
        {
            float len = Vector3.Distance(a, b);
            if (len < 0.01f) return;
            var dir = (b - a) / len;
            var n = Vector3.Cross(Vector3.up, dir);
            var mid = (a + b) * 0.5f;
            var rot = Quaternion.LookRotation(dir);
            float L = len + T;
            for (int s = -1; s <= 1; s += 2)
            {
                var nn = n * s;
                if (ext && Vector3.Dot(nn, HouseCentre - mid) < 0f) continue;
                if (skirting)
                {
                    p.Box(mid + nn * (T / 2f + 0.006f) + Vector3.up * 0.07f, new Vector3(0.012f, 0.1f, L), m, rot);
                    p.Box(mid + nn * (T / 2f + 0.008f) + Vector3.up * 0.123f, new Vector3(0.016f, 0.012f, L), m, rot);   // top bead
                }
                p.Box(mid + nn * (T / 2f + 0.015f) + Vector3.up * (H - 0.025f), new Vector3(0.03f, 0.05f, L), m, rot);
                p.Box(mid + nn * (T / 2f + 0.024f) + Vector3.up * (H - 0.008f), new Vector3(0.048f, 0.016f, L), m, rot);
            }
        }

        // ---------- door casings ----------
        static void DoorFrames(HouseLayout layout, Parts trim, Parts misc)
        {
            var m = TrimMat();
            foreach (var d in layout.doors)
            {
                bool alongX = d.axis == "x";
                Vector3 along = alongX ? Vector3.right : Vector3.forward, perp = alongX ? Vector3.forward : Vector3.right;
                var hinge = new Vector3(d.hinge_x, 0, d.hinge_z);
                if (d.tutorial) { ClosetTrim(trim, d, m); continue; }
                bool ext = alongX ? (d.hinge_z == 0f || d.hinge_z == 9f) : (d.hinge_x == 0f || d.hinge_x == 12f);
                float outSign = ext ? Mathf.Sign(Vector3.Dot(perp, hinge - HouseCentre)) : 0f;
                float start = T / 2f, end = d.width - T / 2f;
                for (int s = -1; s <= 1; s += 2)
                {
                    float face = T / 2f + (ext && s == (int)outSign ? 0.04f : 0f);
                    Casing(trim, m, hinge, along, perp * s, face, start, end);
                }
                // jamb linings on the reveal of the opening (also reads as a door stop around the closed leaf)
                float depth = T + (ext ? 0.04f : 0f);
                var pc = perp * (ext ? outSign * 0.02f : 0f);
                trim.Box(hinge + along * (start + 0.006f) + Vector3.up * (DH / 2f) + pc, Sz(along, 0.012f, DH, perp, depth), m);
                trim.Box(hinge + along * (end - 0.006f) + Vector3.up * (DH / 2f) + pc, Sz(along, 0.012f, DH, perp, depth), m);
            }
            // painted (not openable) bathroom door on the hallway side of wall x = 7, z 2.05-2.95
            Casing(trim, m, new Vector3(7f, 0f, 2.05f - T / 2f), Vector3.forward, Vector3.left, T / 2f, T / 2f, 0.9f + T / 2f);
            LeafDetail(misc, new Vector3(6.92f, 0f, 2.05f - 0.02f), Vector3.forward, Vector3.right, 0.94f, 0.01f, false,
                Or(cat != null ? cat.door : null, DoorWood * 0.7f), M(Nickel), 2, Vector3.zero);
        }

        /// <summary>Two legs and a head, cw wide, 2 cm proud, on the face at distance `face` along `n`.</summary>
        static void Casing(Parts p, Material m, Vector3 hinge, Vector3 along, Vector3 n, float face, float start, float end)
        {
            const float cw = 0.075f, depth = 0.02f;
            var basePerp = n * (face + depth / 2f);
            float hLeg = DH + cw - 0.01f;
            p.Box(hinge + along * (start - cw / 2f + 0.01f) + Vector3.up * (hLeg / 2f) + basePerp, Sz(along, cw, hLeg, n, depth), m);
            p.Box(hinge + along * (end + cw / 2f - 0.01f) + Vector3.up * (hLeg / 2f) + basePerp, Sz(along, cw, hLeg, n, depth), m);
            p.Box(hinge + along * ((start + end) / 2f) + Vector3.up * (DH + cw / 2f - 0.01f) + basePerp, Sz(along, end - start + 2f * cw - 0.02f, cw, n, depth), m);
            // plinth blocks
            p.Box(hinge + along * (start - cw / 2f + 0.01f) + Vector3.up * 0.075f + n * (face + 0.014f), Sz(along, cw + 0.01f, 0.15f, n, 0.028f), m);
            p.Box(hinge + along * (end + cw / 2f - 0.01f) + Vector3.up * 0.075f + n * (face + 0.014f), Sz(along, cw + 0.01f, 0.15f, n, 0.028f), m);
        }

        /// <summary>Wardrobe surround around the practice closet door (bedroom east wall).</summary>
        static void ClosetTrim(Parts p, LayoutDoor d, Material m)
        {
            float z0 = d.hinge_z, z1 = d.hinge_z + d.width, xf = 11.77f, xw = 12f - T / 2f;
            float dx = xw - xf, cx = (xf + xw) / 2f;
            p.Box(new Vector3(cx, 1.08f, z0 - 0.04f), new Vector3(dx, 2.16f, 0.07f), m);
            p.Box(new Vector3(cx, 1.08f, z1 + 0.04f), new Vector3(dx, 2.16f, 0.07f), m);
            p.Box(new Vector3(cx, 2.105f, (z0 + z1) / 2f), new Vector3(dx, 0.11f, z1 - z0 + 0.15f), m);
            p.Box(new Vector3(xw - (dx + 0.03f) / 2f, 2.18f, (z0 + z1) / 2f), new Vector3(dx + 0.03f, 0.04f, z1 - z0 + 0.24f), m);   // cornice
            p.Box(new Vector3(cx, 0.05f, (z0 + z1) / 2f), new Vector3(dx, 0.1f, z1 - z0 + 0.15f), M(TrimWhite * 0.9f));            // kick
        }

        // ---------- windows (frame, sill, two panes and a mullion on BOTH faces; no holes are cut) ----------
        static void Windows(BuiltHouse h, Transform root, Parts trim, Parts misc)
        {
            Window(h, root, trim, misc, false, 12f, 6.2f, 1.2f, 1.2f, 2.15f, +1f, false, "Bedroom_E");
            Window(h, root, trim, misc, true, 9f, 9.7f, 1.3f, 1.0f, 2.1f, +1f, false, "Bedroom_N");
            Window(h, root, trim, misc, true, 0f, 0.75f, 1.0f, 0.9f, 2.05f, -1f, false, "Living_S1");
            Window(h, root, trim, misc, true, 0f, 3.85f, 1.1f, 0.9f, 2.05f, -1f, false, "Living_S2");
            Window(h, root, trim, misc, false, 0f, 1.7f, 1.4f, 0.9f, 2.05f, -1f, false, "Living_W");
            Window(h, root, trim, misc, false, 0f, 6.35f, 0.7f, 1.12f, 2.0f, -1f, false, "Kitchen_W");
            Window(h, root, trim, misc, true, 0f, 9.6f, 0.8f, 1.45f, 2.05f, -1f, true, "Bathroom_S");
            Window(h, root, trim, misc, false, 12f, 3.0f, 0.8f, 1.45f, 2.05f, +1f, true, "Bathroom_E");
            Window(h, root, trim, misc, true, 9f, 3.05f, 0.55f, 1.4f, 1.95f, +1f, false, "Laundry_N");
        }

        static void Window(BuiltHouse h, Transform root, Parts trim, Parts misc, bool alongX, float wallCoord, float centre, float width,
            float sill, float top, float outSign, bool frosted, string name)
        {
            Vector3 along = alongX ? Vector3.right : Vector3.forward;
            Vector3 nOut = (alongX ? Vector3.forward : Vector3.right) * outSign;
            var basePos = alongX ? new Vector3(centre, 0, wallCoord) : new Vector3(wallCoord, 0, centre);
            float hgt = top - sill, ym = (sill + top) / 2f;
            const float fw = 0.06f, mw = 0.04f, fd = 0.035f;
            var frame = TrimMat();
            for (int k = 0; k < 2; k++)
            {
                bool outside = k == 1;
                var n = outside ? nOut : -nOut;
                float face = T / 2f + (outside ? 0.04f : 0f);
                var c = basePos + n * face + Vector3.up * ym;
                misc.Box(c + n * 0.004f, Sz(along, width, hgt, n, 0.008f), M(outside ? new Color(0.12f, 0.09f, 0.06f) : new Color(0.03f, 0.035f, 0.05f)));
                trim.Box(c + n * (fd / 2f) + Vector3.up * (hgt / 2f - fw / 2f), Sz(along, width, fw, n, fd), frame);
                trim.Box(c + n * (fd / 2f) - Vector3.up * (hgt / 2f - fw / 2f), Sz(along, width, fw, n, fd), frame);
                trim.Box(c + n * (fd / 2f) + along * (width / 2f - fw / 2f), Sz(along, fw, hgt - 2f * fw, n, fd), frame);
                trim.Box(c + n * (fd / 2f) - along * (width / 2f - fw / 2f), Sz(along, fw, hgt - 2f * fw, n, fd), frame);
                trim.Box(c + n * 0.0125f, Sz(along, mw, hgt - 2f * fw, n, 0.025f), frame);
                float sd = outside ? 0.09f : 0.07f;
                trim.Box(basePos + n * (face + sd / 2f) + Vector3.up * (sill - 0.018f), Sz(along, width + 0.1f, 0.036f, n, sd), frame);
                if (!outside) trim.Box(basePos + n * (face + 0.008f) + Vector3.up * (sill - 0.066f), Sz(along, width, 0.06f, n, 0.016f), frame);
                else trim.Box(basePos + n * (face + 0.01f) + Vector3.up * (top + 0.04f), Sz(along, width + 0.12f, 0.08f, n, 0.02f), frame);   // head trim

                var g = new Parts();
                float pw = (width - 2f * fw - mw) / 2f, ph = hgt - 2f * fw;
                Color gc = outside
                    ? (frosted ? new Color(1f, 0.9f, 0.74f, 0.9f) : new Color(1f, 0.8f, 0.52f, 0.88f))
                    : (frosted ? new Color(0.72f, 0.76f, 0.8f, 0.92f) : new Color(0.1f, 0.13f, 0.19f, 0.82f));
                var gm = Glass(gc);
                for (int s = -1; s <= 1; s += 2)
                    g.QuadC(c + n * 0.012f + along * (s * (mw / 2f + pw / 2f)), along * (pw / 2f), Vector3.up * (ph / 2f), n, gm);
                var go = g.Build(root, "Window_" + name + (outside ? "_GlassOut" : "_GlassIn"));
                if (go != null) h.windowGlass.Add(go.GetComponent<Renderer>());
            }
        }

        // ---------- ceiling fixtures ----------
        static readonly string[] LampRooms = { "Bedroom", "Bathroom", "Hallway", "Hallway", "Living room", "Kitchen", "Mudroom", "Laundry" };
        static readonly float[] LampX = { 9.8f, 9.5f, 6.0f, 6.0f, 2.0f, 1.5f, 0.55f, 4.0f };
        static readonly float[] LampZ = { 7.4f, 2.5f, 1.6f, 5.0f, 3.0f, 6.2f, 8.2f, 8.0f };

        static void Lamps(BuiltHouse h, Transform staticParent, Transform lampsRoot, Parts misc)
        {
            for (int i = 0; i < LampRooms.Length; i++)
            {
                float x = LampX[i], z = LampZ[i], bulbY;
                var sp = new Parts();
                var model = Place(staticParent, "modern_ceiling_lamp_01", x, z, 0f, 0.3f, H - 0.3f);   // v4 review: 0.42 m hung at eye level
                Bounds b;
                if (model != null && WorldBounds(model, out b))
                {
                    if (b.max.y > H + 0.005f) model.transform.position += Vector3.down * (b.max.y - H);
                    WorldBounds(model, out b);
                    float r = Mathf.Max(0.04f, 0.3f * Mathf.Min(b.size.x, b.size.z));
                    sp.Sphere(new Vector3(x, b.min.y + 0.02f, z), new Vector3(r, 0.03f, r), 10, 4, lib.unlit);
                    bulbY = Mathf.Min(H - 0.25f, b.min.y + 0.06f);
                }
                else
                {
                    misc.Cyl(new Vector3(x, H - 0.01f, z), Quaternion.identity, 0.2f, 0.2f, 0.02f, 14, M(TrimWhite));
                    misc.Cyl(new Vector3(x, H - 0.105f, z), Quaternion.identity, 0.035f, 0.035f, 0.02f, 8, M(Nickel));   // finial
                    sp.Sphere(new Vector3(x, H - 0.02f, z), new Vector3(0.19f, 0.085f, 0.19f), 12, 6, lib.unlit);
                    bulbY = H - 0.25f;
                }
                var go = sp.Build(lampsRoot, "LampShade_" + LampRooms[i] + "_" + i);
                var rend = go.GetComponent<Renderer>();
                MaterialLibrary.SetColor(rend, WarmShade);
                h.lamps.Add(new RoomLamp { room = LampRooms[i], bulb = h.root.TransformPoint(new Vector3(x, bulbY, z)), shade = rend });
            }
        }

        // ---------- switch plates and sockets ----------
        static void Switches(Parts p)
        {
            Plate(p, new Vector3(7f - T / 2f, 0, 7.75f), Vector3.left, false);      // hallway, bedroom door (shoe cabinet below)
            Plate(p, new Vector3(7f + T / 2f, 0, 7.75f), Vector3.right, true);     // bedroom side
            Plate(p, new Vector3(2.55f, 0, 7.4f - T / 2f), Vector3.back, true);    // kitchen, between mudroom and laundry doors
            Plate(p, new Vector3(1.35f, 0, 7.4f + T / 2f), Vector3.forward, true); // mudroom
            Plate(p, new Vector3(3.85f, 0, 7.4f + T / 2f), Vector3.forward, true); // laundry
            Plate(p, new Vector3(3.15f, 0, 5f + T / 2f), Vector3.forward, true);   // kitchen, living-room door
            Plate(p, new Vector3(3.15f, 0, 5f - T / 2f), Vector3.back, false);     // living room, same door
            Plate(p, new Vector3(2.1f, 0, 9f - T / 2f), Vector3.back, false);      // mudroom, back door (bench below)
            Plate(p, new Vector3(2.95f, 0, T / 2f), Vector3.forward, true);        // living room, front door
        }

        static void Plate(Parts p, Vector3 face, Vector3 n, bool socket)
        {
            var along = Vector3.Cross(Vector3.up, n);
            var white = M(new Color(0.95f, 0.95f, 0.93f));
            p.Box(face + n * 0.005f + Vector3.up * 1.2f, Sz(along, 0.08f, 0.12f, n, 0.01f), white);
            p.Box(face + n * 0.012f + Vector3.up * 1.2f, Sz(along, 0.024f, 0.045f, n, 0.006f), M(new Color(0.88f, 0.88f, 0.86f)));
            if (!socket) return;
            p.Box(face + n * 0.005f + Vector3.up * 0.3f, Sz(along, 0.075f, 0.11f, n, 0.01f), white);
            for (int k = -1; k <= 1; k += 2)
                p.Box(face + n * 0.0105f + Vector3.up * (0.3f + k * 0.025f), Sz(along, 0.012f, 0.008f, n, 0.002f), M(Dark));
        }

        // ---------- kitchen ----------
        static void Kitchen(Transform furniture, Parts p)
        {
            var cab = Or(cat != null ? cat.paintedWood : null, new Color(0.86f, 0.85f, 0.8f));
            var seam = M(new Color(0.25f, 0.24f, 0.22f));
            var steel = M(Steel);
            // base cabinet fronts (counter body x 0.075-0.725, z 5.9-7.2)
            p.Box(new Vector3(0.728f, 0.43f, 6.55f), new Vector3(0.006f, 0.72f, 0.008f), seam);
            p.Box(new Vector3(0.728f, 0.72f, 6.55f), new Vector3(0.006f, 0.008f, 1.3f), seam);
            p.Box(new Vector3(0.727f, 0.05f, 6.55f), new Vector3(0.006f, 0.1f, 1.3f), M(new Color(0.18f, 0.17f, 0.16f)));
            for (int k = 0; k < 2; k++)
            {
                float zc = k == 0 ? 6.47f : 6.63f;
                p.Box(new Vector3(0.745f, 0.62f, zc), new Vector3(0.014f, 0.14f, 0.014f), steel);
                p.Box(new Vector3(0.745f, 0.79f, k == 0 ? 6.2f : 6.9f), new Vector3(0.014f, 0.014f, 0.16f), steel);   // drawer pulls
            }
            // upper cabinets either side of the window, range hood over the stove
            UpperCabinet(p, cab, seam, steel, 5.6f, 0.7f);
            UpperCabinet(p, cab, seam, steel, 7.0f, 0.5f);
            p.Box(new Vector3(0.29f, 1.405f, 5.55f), new Vector3(0.43f, 0.09f, 0.62f), steel);
            p.Box(new Vector3(0.49f, 1.37f, 5.55f), new Vector3(0.03f, 0.02f, 0.5f), M(Dark));
            // sink basin and tap (counter top at y 0.91)
            p.Box(new Vector3(0.42f, 0.913f, 6.35f), new Vector3(0.42f, 0.006f, 0.44f), steel);
            p.Box(new Vector3(0.42f, 0.916f, 6.35f), new Vector3(0.34f, 0.004f, 0.36f), M(new Color(0.32f, 0.33f, 0.35f)));
            p.Cyl(new Vector3(0.17f, 0.91f + 0.13f, 6.35f), Quaternion.identity, 0.018f, 0.014f, 0.26f, 8, steel);
            p.Box(new Vector3(0.26f, 1.16f, 6.35f), new Vector3(0.2f, 0.022f, 0.022f), steel);
            p.Box(new Vector3(0.355f, 1.135f, 6.35f), new Vector3(0.022f, 0.05f, 0.022f), steel);
            p.Box(new Vector3(0.17f, 1.08f, 6.43f), new Vector3(0.016f, 0.016f, 0.08f), steel);
            // tea towel over the oven handle
            p.Box(new Vector3(0.72f, 0.66f, 5.62f), new Vector3(0.012f, 0.3f, 0.18f), M(new Color(0.75f, 0.2f, 0.18f)));
            p.Box(new Vector3(0.723f, 0.62f, 5.62f), new Vector3(0.008f, 0.03f, 0.18f), M(new Color(0.95f, 0.93f, 0.88f)));
            // kettle on the cooktop, cutting board beside the sink
            float cook = 0.86f;
            var stove = furniture.Find("electric_stove");
            Bounds sb;
            if (stove != null && WorldBounds(stove.gameObject, out sb)) cook = sb.max.y > 0.95f ? 0.9f : sb.max.y;
            if (Place(furniture, "vintage_electric_kettle", 0.3f, 5.42f, 90f, 0.24f, cook) == null)
            {
                p.Cyl(new Vector3(0.3f, cook + 0.09f, 5.42f), Quaternion.identity, 0.09f, 0.07f, 0.18f, 10, M(new Color(0.75f, 0.12f, 0.1f)));
                p.Box(new Vector3(0.3f, cook + 0.2f, 5.42f), new Vector3(0.03f, 0.03f, 0.12f), M(Dark));
            }
            if (Place(furniture, "wooden_cutting_board", 0.42f, 6.02f, 90f, 0.025f, 0.91f) == null)
                p.Box(new Vector3(0.42f, 0.922f, 6.02f), new Vector3(0.3f, 0.022f, 0.2f), M(new Color(0.62f, 0.45f, 0.28f)));
            // pantry fronts (x 4.32 face), fridge doors (x 4.295 face)
            p.Box(new Vector3(4.318f, 1.05f, 5.62f), new Vector3(0.008f, 2.0f, 0.008f), seam);
            p.Box(new Vector3(4.31f, 1.05f, 5.54f), new Vector3(0.016f, 0.16f, 0.016f), steel);
            p.Box(new Vector3(4.31f, 1.05f, 5.70f), new Vector3(0.016f, 0.16f, 0.016f), steel);
            p.Box(new Vector3(4.318f, 0.05f, 5.62f), new Vector3(0.01f, 0.1f, 1.08f), M(new Color(0.2f, 0.19f, 0.18f)));
            var fridgeDoor = M(new Color(0.95f, 0.95f, 0.96f));
            p.Box(new Vector3(4.282f, 1.515f, 7.0f), new Vector3(0.026f, 0.5f, 0.57f), fridgeDoor);
            p.Box(new Vector3(4.282f, 0.66f, 7.0f), new Vector3(0.026f, 1.16f, 0.57f), fridgeDoor);
            p.Box(new Vector3(4.29f, 1.255f, 7.0f), new Vector3(0.02f, 0.015f, 0.6f), M(new Color(0.45f, 0.45f, 0.47f)));
            p.Box(new Vector3(4.24f, 1.45f, 6.76f), new Vector3(0.02f, 0.3f, 0.025f), steel);
            p.Box(new Vector3(4.24f, 0.95f, 6.76f), new Vector3(0.02f, 0.45f, 0.025f), steel);
            for (int k = 0; k < 4; k++)
                p.Box(new Vector3(4.257f, k < 2 ? (k == 0 ? 1.32f : 1.58f) : (k == 2 ? 0.75f : 1.15f), 6.76f), new Vector3(0.026f, 0.02f, 0.02f), steel);
            p.Box(new Vector3(4.3f, 0.04f, 7.0f), new Vector3(0.02f, 0.08f, 0.56f), M(new Color(0.15f, 0.15f, 0.16f)));
            p.Box(new Vector3(4.6f, 1.81f, 7.0f), new Vector3(0.6f, 0.02f, 0.56f), M(new Color(0.85f, 0.85f, 0.86f)));   // rounded-top lip
            // a few things on top of the fridge and a magnet note
            p.Box(new Vector3(4.6f, 1.88f, 7.1f), new Vector3(0.3f, 0.14f, 0.22f), M(new Color(0.55f, 0.42f, 0.28f)));
            p.Box(new Vector3(4.268f, 1.0f, 7.08f), new Vector3(0.002f, 0.1f, 0.08f), M(new Color(0.98f, 0.9f, 0.45f)));
        }

        static void UpperCabinet(Parts p, Material body, Material seam, Material handle, float zc, float len)
        {
            const float x0 = 0.075f, depth = 0.35f, y0 = 1.45f, y1 = 2.15f;
            p.Box(new Vector3(x0 + depth / 2f, (y0 + y1) / 2f, zc), new Vector3(depth, y1 - y0, len), body);
            p.Box(new Vector3(x0 + depth + 0.002f, (y0 + y1) / 2f, zc), new Vector3(0.006f, y1 - y0 - 0.02f, 0.008f), seam);
            p.Box(new Vector3(x0 + depth + 0.012f, y0 + 0.12f, zc - 0.04f), new Vector3(0.014f, 0.12f, 0.014f), handle);
            p.Box(new Vector3(x0 + depth + 0.012f, y0 + 0.12f, zc + 0.04f), new Vector3(0.014f, 0.12f, 0.014f), handle);
            p.Box(new Vector3(x0 + depth / 2f + 0.01f, y1 + 0.02f, zc), new Vector3(depth + 0.04f, 0.04f, len + 0.02f), body);   // crown cap
        }

        // ---------- laundry ----------
        static void Laundry(Transform furniture, Parts p)
        {
            Appliance(p, 4.6f, true);
            Appliance(p, 3.95f, false);
            // steel shelves on the east wall (x 4.575-4.925, z 7.5-8.2), clear of N15 (3.15, 8.1)
            var shelves = Place(furniture, "steel_frame_shelves_01", 4.74f, 7.84f, 90f, 1.8f);
            if (shelves != null) { FitFootprint(shelves, 0.38f, 0.72f); AgainstWall(shelves, Vector3.left, 5f - T / 2f, 0.01f); }
            else
            {
                var steel = M(new Color(0.3f, 0.31f, 0.33f));
                for (int k = 0; k < 4; k++)
                    p.Box(new Vector3(k % 2 == 0 ? 4.59f : 4.91f, 0.9f, k < 2 ? 7.5f : 8.18f), new Vector3(0.025f, 1.8f, 0.025f), steel);
                for (int k = 0; k < 4; k++)
                    p.Box(new Vector3(4.75f, 0.15f + k * 0.52f, 7.84f), new Vector3(0.34f, 0.02f, 0.7f), M(new Color(0.55f, 0.56f, 0.58f)));
                Shadow(4.75f, 7.84f, 0.45f, 0.85f);
                p.Box(new Vector3(4.74f, 0.32f, 7.72f), new Vector3(0.3f, 0.3f, 0.36f), M(new Color(0.55f, 0.42f, 0.28f)));
                p.Box(new Vector3(4.74f, 0.79f, 7.95f), new Vector3(0.28f, 0.22f, 0.3f), M(new Color(0.2f, 0.35f, 0.6f)));
            }
            // bottles and a box on the laundry shelf above the machines (top y 1.525)
            float sy = 1.525f;
            p.Box(new Vector3(3.55f, sy + 0.13f, 8.88f), new Vector3(0.12f, 0.26f, 0.09f), M(new Color(0.15f, 0.35f, 0.75f)));
            p.Box(new Vector3(3.55f, sy + 0.28f, 8.88f), new Vector3(0.04f, 0.04f, 0.04f), M(new Color(0.9f, 0.9f, 0.9f)));
            p.Box(new Vector3(3.75f, sy + 0.11f, 8.88f), new Vector3(0.11f, 0.22f, 0.08f), M(new Color(0.95f, 0.55f, 0.12f)));
            p.Cyl(new Vector3(3.92f, sy + 0.1f, 8.88f), Quaternion.identity, 0.045f, 0.045f, 0.2f, 8, M(new Color(0.92f, 0.92f, 0.9f)));
            p.Box(new Vector3(4.35f, sy + 0.08f, 8.88f), new Vector3(0.28f, 0.16f, 0.22f), M(new Color(0.85f, 0.82f, 0.75f)));
            // laundry basket with clothes on the dryer
            p.Cyl(new Vector3(3.95f, 0.9f + 0.125f, 8.6f), Quaternion.identity, 0.19f, 0.22f, 0.25f, 10, M(new Color(0.62f, 0.5f, 0.32f)), false);
            p.Cyl(new Vector3(3.95f, 0.905f, 8.6f), Quaternion.identity, 0.19f, 0.19f, 0.01f, 10, M(new Color(0.5f, 0.4f, 0.26f)));
            p.Sphere(new Vector3(3.95f, 1.14f, 8.6f), new Vector3(0.18f, 0.07f, 0.18f), 8, 4, M(new Color(0.75f, 0.78f, 0.86f)));
            if (Place(furniture, "trashbag", 2.9f, 8.72f, 20f, 0.55f) == null)
                p.Sphere(new Vector3(2.9f, 0.25f, 8.72f), new Vector3(0.22f, 0.26f, 0.2f), 8, 5, M(new Color(0.06f, 0.06f, 0.07f)));
        }

        /// <summary>Washer (front-loader) or dryer details on the -z front face (box front at z 8.24).</summary>
        static void Appliance(Parts p, float x, bool washer)
        {
            const float zf = 8.24f;
            var rot = Quaternion.Euler(90f, 0f, 0f);
            p.Box(new Vector3(x, 0.83f, zf - 0.005f), new Vector3(0.6f, 0.11f, 0.01f), M(new Color(0.82f, 0.83f, 0.85f)));
            p.Box(new Vector3(x - 0.18f, 0.83f, zf - 0.011f), new Vector3(0.16f, 0.05f, 0.004f), M(new Color(0.15f, 0.2f, 0.25f)));
            p.Cyl(new Vector3(x + 0.17f, 0.83f, zf - 0.02f), rot, 0.03f, 0.03f, 0.025f, 10, M(Steel));
            p.Box(new Vector3(x, 0.765f, zf - 0.002f), new Vector3(0.6f, 0.006f, 0.004f), M(new Color(0.55f, 0.55f, 0.57f)));
            p.Cyl(new Vector3(x, 0.42f, zf - 0.01f), rot, 0.215f, 0.215f, 0.02f, 16, M(Steel));
            p.Cyl(new Vector3(x, 0.42f, zf - 0.018f), rot, 0.165f, 0.165f, 0.012f, 16, M(washer ? new Color(0.07f, 0.08f, 0.1f) : new Color(0.2f, 0.21f, 0.23f)));
            p.Box(new Vector3(x + 0.2f, 0.42f, zf - 0.024f), new Vector3(0.03f, 0.08f, 0.016f), M(new Color(0.6f, 0.6f, 0.62f)));
            p.Box(new Vector3(x, 0.035f, zf - 0.003f), new Vector3(0.58f, 0.07f, 0.006f), M(new Color(0.7f, 0.7f, 0.72f)));
        }

        // ---------- mudroom and the coat cue on the kitchen side of the mudroom door ----------
        static void Mudroom(Transform furniture, Parts p)
        {
            var wood = M(new Color(0.35f, 0.25f, 0.16f));
            var brass = M(new Color(0.78f, 0.64f, 0.35f));
            // coat rail and hooks on the kitchen face of wall z 7.4 (face z 7.325), clearly visible from N08
            p.Box(new Vector3(1.0f, 1.74f, 7.305f), new Vector3(0.8f, 0.07f, 0.035f), wood);
            foreach (float hx in new[] { 0.78f, 1.0f, 1.2f })
            {
                p.Box(new Vector3(hx, 1.74f, 7.27f), new Vector3(0.025f, 0.025f, 0.05f), brass);
                p.Box(new Vector3(hx, 1.765f, 7.248f), new Vector3(0.025f, 0.04f, 0.012f), brass);
            }
            Coat(p, 0.78f, 1.72f, new Color(0.66f, 0.14f, 0.12f));
            Coat(p, 1.2f, 1.70f, new Color(0.16f, 0.26f, 0.45f));
            // rubber boots under the coats
            var boots = Place(furniture, "rubber_boots", 0.99f, 7.12f, 160f, 0.4f);
            if (boots != null) { FitFootprint(boots, 0.42f, 0.34f); AgainstWall(boots, Vector3.back, 7.4f - T / 2f, 0.02f); }
            else
            {
                var rubber = M(new Color(0.12f, 0.2f, 0.13f));
                foreach (float bx in new[] { 0.9f, 1.08f })
                {
                    p.Cyl(new Vector3(bx, 0.21f, 7.2f), Quaternion.identity, 0.06f, 0.065f, 0.34f, 8, rubber);
                    p.Box(new Vector3(bx, 0.04f, 7.14f), new Vector3(0.11f, 0.08f, 0.26f), rubber);
                    p.Box(new Vector3(bx, 0.015f, 7.14f), new Vector3(0.115f, 0.03f, 0.27f), M(Dark));
                }
            }
            // key hooks with keys above the bench (mudroom face of wall x 2.55 = 2.475)
            float xf = 2.55f - T / 2f;
            p.Box(new Vector3(xf - 0.01f, 1.55f, 8.2f), new Vector3(0.02f, 0.08f, 0.38f), wood);
            for (int k = 0; k < 4; k++)
            {
                float kz = 8.06f + k * 0.093f;
                p.Box(new Vector3(xf - 0.035f, 1.54f, kz), new Vector3(0.035f, 0.01f, 0.01f), brass);
                if (k == 1 || k == 2)
                {
                    p.Cyl(new Vector3(xf - 0.05f, 1.51f, kz), Quaternion.Euler(0, 0, 90f), 0.014f, 0.014f, 0.004f, 8, M(Steel));
                    p.Box(new Vector3(xf - 0.05f, 1.47f, kz), new Vector3(0.004f, 0.05f, 0.018f), k == 1 ? brass : M(Steel));
                }
            }
            // door mat inside the back door, umbrella stand by the bench
            p.Box(new Vector3(1.2f, 0.024f, 8.68f), new Vector3(0.9f, 0.008f, 0.45f), M(new Color(0.32f, 0.24f, 0.16f)));
            p.Cyl(new Vector3(0.2f, 0.22f, 7.62f), Quaternion.identity, 0.09f, 0.09f, 0.44f, 8, M(new Color(0.25f, 0.27f, 0.3f)), false);
            p.Cyl(new Vector3(0.22f, 0.55f, 7.63f), Quaternion.Euler(0, 0, -8f), 0.012f, 0.012f, 0.5f, 6, M(Dark));
        }

        /// <summary>Hanging coat: hood, sloped shoulders, torso that flares to the hem, sleeves, cuffs, zip and pockets.</summary>
        static void Coat(Parts p, float cx, float top, Color col)
        {
            const float zBack = 7.29f, depth = 0.14f;
            float zc = zBack - depth / 2f;
            var main = M(col);
            var shade = M(col * 0.78f);
            var light = M(Color.Lerp(col, Color.white, 0.15f));
            p.Sphere(new Vector3(cx, top - 0.06f, zc + 0.02f), new Vector3(0.1f, 0.09f, 0.075f), 8, 5, shade);   // hood
            p.Box(new Vector3(cx - 0.1f, top - 0.15f, zc), new Vector3(0.2f, 0.07f, depth), main, Quaternion.Euler(0, 0, 14f));
            p.Box(new Vector3(cx + 0.1f, top - 0.15f, zc), new Vector3(0.2f, 0.07f, depth), main, Quaternion.Euler(0, 0, -14f));
            p.Box(new Vector3(cx, top - 0.34f, zc), new Vector3(0.36f, 0.34f, depth), main);
            p.Box(new Vector3(cx, top - 0.66f, zc - 0.005f), new Vector3(0.39f, 0.32f, depth + 0.01f), light);
            p.Box(new Vector3(cx, top - 0.83f, zc - 0.007f), new Vector3(0.41f, 0.04f, depth + 0.016f), shade);
            for (int s = -1; s <= 1; s += 2)
            {
                p.Box(new Vector3(cx + s * 0.215f, top - 0.45f, zc), new Vector3(0.085f, 0.58f, 0.1f), shade, Quaternion.Euler(0, 0, s * 4f));
                p.Box(new Vector3(cx + s * 0.235f, top - 0.75f, zc), new Vector3(0.09f, 0.05f, 0.105f), M(col * 0.6f));
                p.Box(new Vector3(cx + s * 0.1f, top - 0.6f, zc - depth / 2f - 0.003f), new Vector3(0.11f, 0.08f, 0.006f), shade);   // pockets
            }
            p.Box(new Vector3(cx, top - 0.5f, zc - depth / 2f - 0.004f), new Vector3(0.012f, 0.66f, 0.006f), M(new Color(0.15f, 0.15f, 0.15f)));
        }

        // ---------- living room ----------
        static void Living(Transform furniture, Parts p)
        {
            // rug in front of the sofa (marker discs sit at y 0.03, rug top at 0.024)
            Rug(p, new Vector3(2.5f, 0f, 3.32f), 2.8f, 1.75f, new Color(0.55f, 0.36f, 0.3f));
            // throw pillows on the sofa
            Transform sofa = furniture.Find("sofa_03");
            if (sofa == null) sofa = furniture.Find("sofa_02");
            if (sofa == null) sofa = furniture.Find("Sofa");
            Bounds b;
            if (sofa != null && WorldBounds(sofa.gameObject, out b))
            {
                float seat = b.min.y + b.size.y * 0.5f, zp = b.min.z + Mathf.Min(0.32f, b.size.z * 0.35f);
                var pil = Place(furniture, "throw_pillows_01", b.min.x + 0.38f, zp, 0f, 0.36f, seat);
                if (pil != null) FitFootprint(pil, 0.6f, 0.4f);
                else p.Box(new Vector3(b.min.x + 0.35f, seat + 0.17f, zp), new Vector3(0.4f, 0.38f, 0.13f), M(new Color(0.85f, 0.65f, 0.2f)), Quaternion.Euler(-12f, 0, 8f));
                p.Box(new Vector3(b.max.x - 0.36f, seat + 0.17f, zp), new Vector3(0.4f, 0.38f, 0.13f), M(new Color(0.2f, 0.45f, 0.48f)), Quaternion.Euler(-12f, 0, -6f));
            }
            // side table with a table lamp
            var side = Place(furniture, "side_table_01", 1.12f, 1.85f, 0f, 0.55f);
            float sideTop = 0.55f;
            if (side != null) { FitFootprint(side, 0.5f, 0.5f); if (WorldBounds(side, out b)) sideTop = b.max.y; }
            else
            {
                p.Cyl(new Vector3(1.12f, 0.535f, 1.85f), Quaternion.identity, 0.24f, 0.24f, 0.03f, 12, M(Walnut));
                p.Cyl(new Vector3(1.12f, 0.26f, 1.85f), Quaternion.identity, 0.03f, 0.03f, 0.52f, 6, M(Walnut));
                p.Cyl(new Vector3(1.12f, 0.015f, 1.85f), Quaternion.identity, 0.16f, 0.16f, 0.03f, 10, M(Walnut));
            }
            TableLamp(p, new Vector3(1.12f, sideTop, 1.85f));
            // plant between the window and the bookshelf
            var plant = Place(furniture, "potted_plant_04", 0.4f, 2.62f, 0f, 0.95f);
            if (plant != null) FitFootprint(plant, 0.5f, 0.5f);
            // wall clock (east wall, face x 4.925) and pictures on the north wall (face z 4.925)
            WallModel(furniture, p, "wall_clock", new Vector3(4.925f, 1.75f, 1.6f), Vector3.left, 0.32f, -90f, true);
            WallModel(furniture, p, "fancy_picture_frame_01", new Vector3(1.0f, 1.3f, 4.925f), Vector3.back, 0.6f, 180f, false);
            WallModel(furniture, p, "hanging_picture_frame_02", new Vector3(3.7f, 1.3f, 4.925f), Vector3.back, 0.45f, 180f, false);
            // remote and mug on the coffee table
            var table = furniture.Find("coffee_table_round_01");
            if (table != null && WorldBounds(table.gameObject, out b))
            {
                p.Box(new Vector3(1.9f, b.max.y + 0.01f, 3.0f), new Vector3(0.05f, 0.02f, 0.17f), M(Dark), Quaternion.Euler(0, 25f, 0));
                p.Cyl(new Vector3(2.15f, b.max.y + 0.045f, 3.2f), Quaternion.identity, 0.04f, 0.04f, 0.09f, 8, M(new Color(0.9f, 0.88f, 0.82f)));
                p.Box(new Vector3(2.05f, b.max.y + 0.02f, 3.25f), new Vector3(0.22f, 0.04f, 0.16f), M(new Color(0.25f, 0.35f, 0.55f)), Quaternion.Euler(0, -10f, 0));
            }
        }

        static void TableLamp(Parts p, Vector3 top)
        {
            p.Cyl(top + Vector3.up * 0.015f, Quaternion.identity, 0.07f, 0.07f, 0.03f, 10, M(new Color(0.3f, 0.3f, 0.32f)));
            p.Cyl(top + Vector3.up * 0.15f, Quaternion.identity, 0.012f, 0.012f, 0.24f, 6, M(new Color(0.75f, 0.65f, 0.4f)));
            p.Cyl(top + Vector3.up * 0.32f, Quaternion.identity, 0.14f, 0.09f, 0.18f, 12, M(new Color(0.93f, 0.88f, 0.76f)));
        }

        /// <summary>Wall-mounted model (picture or clock) with its back 2 cm off the wall; primitive stand-in when missing.</summary>
        static void WallModel(Transform furniture, Parts p, string key, Vector3 at, Vector3 n, float height, float yaw, bool clock)
        {
            var go = Place(furniture, key, at.x + n.x * 0.05f, at.z + n.z * 0.05f, yaw, height, at.y);
            if (go != null)
            {
                float face = Mathf.Abs(n.x) > 0.5f ? at.x : at.z;
                AgainstWall(go, n, face, 0.02f);
                return;
            }
            var along = Vector3.Cross(Vector3.up, n);
            var c = at + Vector3.up * (height / 2f);
            if (clock)
            {
                var rot = Quaternion.FromToRotation(Vector3.up, n);
                p.Cyl(c + n * 0.04f, rot, height / 2f, height / 2f, 0.04f, 16, M(new Color(0.2f, 0.16f, 0.12f)));
                p.Cyl(c + n * 0.062f, rot, height / 2f - 0.025f, height / 2f - 0.025f, 0.004f, 16, M(new Color(0.95f, 0.94f, 0.9f)));
                p.Box(c + n * 0.066f + Vector3.up * 0.05f, Sz(along, 0.01f, 0.1f, n, 0.003f), M(Dark));
                p.Box(c + n * 0.067f + along * 0.04f, Sz(along, 0.08f, 0.008f, n, 0.003f), M(Dark));
                return;
            }
            float w = height * 0.78f;
            var frame = M(new Color(0.22f, 0.17f, 0.12f));
            p.Box(c + n * 0.035f, Sz(along, w, height, n, 0.03f), frame);
            p.Box(c + n * 0.051f, Sz(along, w - 0.1f, height - 0.1f, n, 0.004f), M(new Color(0.92f, 0.9f, 0.84f)));
            p.Box(c + n * 0.053f, Sz(along, w - 0.2f, height - 0.2f, n, 0.004f),
                M(key.Contains("02") ? new Color(0.3f, 0.45f, 0.55f) : new Color(0.55f, 0.42f, 0.28f)));
        }

        static void Rug(Parts p, Vector3 c, float sx, float sz, Color fallback)
        {
            p.Box(new Vector3(c.x, 0.022f, c.z), new Vector3(sx, 0.004f, sz), Or(cat != null ? cat.carpet : null, fallback), Quaternion.identity, 1.5f);
        }

        // ---------- hallway ----------
        static void Hallway(Transform furniture, Parts p)
        {
            Rug(p, new Vector3(6f, 0f, 4.6f), 0.75f, 7.6f, new Color(0.45f, 0.3f, 0.25f));
            // shoe cabinet north of the bedroom door (x 6.605-6.925, z 7.7-8.6), low and out of the N02-N03-N04 lines
            var cab = Or(cat != null ? cat.paintedWood : null, new Color(0.86f, 0.84f, 0.78f));
            float xc = 7f - T / 2f - 0.16f;
            p.Box(new Vector3(xc, 0.44f, 8.15f), new Vector3(0.32f, 0.8f, 0.9f), cab);
            p.Box(new Vector3(xc + 0.005f, 0.86f, 8.15f), new Vector3(0.34f, 0.04f, 0.94f), M(Walnut));
            p.Box(new Vector3(xc - 0.162f, 0.44f, 8.15f), new Vector3(0.006f, 0.76f, 0.008f), M(new Color(0.3f, 0.29f, 0.27f)));
            p.Box(new Vector3(xc - 0.17f, 0.62f, 8.08f), new Vector3(0.014f, 0.1f, 0.014f), M(Nickel));
            p.Box(new Vector3(xc - 0.17f, 0.62f, 8.22f), new Vector3(0.014f, 0.1f, 0.014f), M(Nickel));
            p.Box(new Vector3(xc, 0.02f, 8.15f), new Vector3(0.3f, 0.04f, 0.88f), M(Dark));
            p.Cyl(new Vector3(xc, 0.94f, 8.35f), Quaternion.identity, 0.08f, 0.05f, 0.12f, 10, M(new Color(0.75f, 0.7f, 0.6f)));
            Shadow(xc, 8.15f, 0.45f, 1.1f);
            // console table on the west hallway wall (face x 5.075), z 7.65-8.55
            float cx = 5f + T / 2f + 0.15f;
            p.Box(new Vector3(cx, 0.785f, 8.1f), new Vector3(0.3f, 0.03f, 0.9f), M(Walnut));
            p.Box(new Vector3(cx, 0.2f, 8.1f), new Vector3(0.26f, 0.02f, 0.84f), M(Walnut));
            for (int k = 0; k < 4; k++)
                p.Box(new Vector3(cx + (k % 2 == 0 ? -0.12f : 0.12f), 0.385f, k < 2 ? 7.68f : 8.52f), new Vector3(0.03f, 0.77f, 0.03f), M(Walnut));
            p.Cyl(new Vector3(cx, 0.9f, 7.85f), Quaternion.identity, 0.05f, 0.07f, 0.2f, 10, M(new Color(0.3f, 0.45f, 0.5f)));
            p.Cyl(new Vector3(cx, 0.825f, 8.3f), Quaternion.identity, 0.08f, 0.12f, 0.05f, 10, M(new Color(0.8f, 0.78f, 0.72f)));
            p.Box(new Vector3(cx, 0.255f, 8.3f), new Vector3(0.2f, 0.09f, 0.3f), M(new Color(0.45f, 0.35f, 0.25f)));
            Shadow(cx, 8.1f, 0.45f, 1.1f);
            WallModel(furniture, p, "fancy_picture_frame_01", new Vector3(5f + T / 2f, 1.25f, 8.1f), Vector3.right, 0.55f, 90f, false);
            WallModel(furniture, p, "hanging_picture_frame_01", new Vector3(7f - T / 2f, 1.3f, 4.0f), Vector3.left, 0.5f, -90f, false);
            WallModel(furniture, p, "hanging_picture_frame_01", new Vector3(5f + T / 2f, 1.3f, 1.3f), Vector3.right, 0.5f, 90f, false);
        }

        // ---------- bedroom ----------
        static void Bedroom(Transform furniture, Parts p)
        {
            // procedural double bed, headboard on the east wall (x 10.05-11.92, z 5.55-6.95); N01 (9.5, 6.5) stays 0.5 m clear
            var frame = M(Walnut);
            p.Box(new Vector3(10.95f, 0.17f, 6.25f), new Vector3(1.8f, 0.3f, 1.4f), frame);
            p.Box(new Vector3(11.89f, 0.62f, 6.25f), new Vector3(0.05f, 1.0f, 1.5f), frame);
            p.Box(new Vector3(11.86f, 1.11f, 6.25f), new Vector3(0.1f, 0.04f, 1.54f), frame);
            p.Box(new Vector3(10.95f, 0.42f, 6.25f), new Vector3(1.76f, 0.2f, 1.36f), M(new Color(0.92f, 0.92f, 0.9f)));
            var duvet = M(new Color(0.42f, 0.5f, 0.66f));
            p.Box(new Vector3(10.75f, 0.545f, 6.25f), new Vector3(1.44f, 0.05f, 1.46f), duvet);
            p.Box(new Vector3(10.75f, 0.42f, 5.52f), new Vector3(1.44f, 0.3f, 0.02f), duvet);
            p.Box(new Vector3(10.75f, 0.42f, 6.98f), new Vector3(1.44f, 0.3f, 0.02f), duvet);
            p.Box(new Vector3(10.03f, 0.42f, 6.25f), new Vector3(0.02f, 0.3f, 1.46f), duvet);
            p.Box(new Vector3(11.42f, 0.575f, 6.25f), new Vector3(0.22f, 0.03f, 1.47f), M(new Color(0.9f, 0.9f, 0.88f)));
            p.Box(new Vector3(10.35f, 0.58f, 6.25f), new Vector3(0.45f, 0.025f, 1.47f), M(new Color(0.3f, 0.36f, 0.5f)));   // throw
            var pillow = M(new Color(0.96f, 0.96f, 0.94f));
            p.Box(new Vector3(11.66f, 0.6f, 5.92f), new Vector3(0.34f, 0.12f, 0.58f), pillow, Quaternion.Euler(0, 0, -18f));
            p.Box(new Vector3(11.66f, 0.6f, 6.58f), new Vector3(0.34f, 0.12f, 0.58f), pillow, Quaternion.Euler(0, 0, -18f));
            Shadow(10.97f, 6.25f, 2.3f, 1.75f);
            // bedside lamp on the nightstand
            Transform ns = furniture.Find("ClassicNightstand_01");
            if (ns == null) ns = furniture.Find("Nightstand");
            Bounds b;
            if (ns != null && WorldBounds(ns.gameObject, out b))
            {
                TableLamp(p, new Vector3(b.center.x, b.max.y, b.center.z + 0.03f));
                p.Box(new Vector3(b.center.x - 0.1f, b.max.y + 0.015f, b.center.z - 0.08f), new Vector3(0.15f, 0.03f, 0.21f), M(new Color(0.6f, 0.2f, 0.18f)), Quaternion.Euler(0, 15f, 0));
            }
            Rug(p, new Vector3(9.05f, 0f, 7.0f), 1.9f, 1.4f, new Color(0.7f, 0.66f, 0.58f));
            WallModel(furniture, p, "hanging_picture_frame_02", new Vector3(8.1f, 1.35f, 9f - T / 2f), Vector3.back, 0.5f, 180f, false);
            // things on the drawer cabinet
            var dc = furniture.Find("drawer_cabinet");
            if (dc != null && WorldBounds(dc.gameObject, out b))
            {
                p.Box(new Vector3(b.center.x - 0.12f, b.max.y + 0.1f, b.center.z), new Vector3(0.14f, 0.2f, 0.03f), M(new Color(0.2f, 0.17f, 0.13f)), Quaternion.Euler(-8f, 0, 0));
                p.Cyl(new Vector3(b.center.x + 0.15f, b.max.y + 0.06f, b.center.z), Quaternion.identity, 0.06f, 0.04f, 0.12f, 8, M(new Color(0.85f, 0.8f, 0.72f)));
            }
        }

        // ---------- bathroom (behind the painted door: only glimpsed, so kept cheap) ----------
        static void Bathroom(Parts p)
        {
            var white = M(new Color(0.95f, 0.95f, 0.95f));
            // tub (box at 10.8, 1.2; 1.8 x 0.6 x 0.8): rim and recess
            p.Box(new Vector3(10.8f, 0.612f, 0.83f), new Vector3(1.84f, 0.025f, 0.08f), white);
            p.Box(new Vector3(10.8f, 0.612f, 1.57f), new Vector3(1.84f, 0.025f, 0.08f), white);
            p.Box(new Vector3(9.91f, 0.612f, 1.2f), new Vector3(0.08f, 0.025f, 0.66f), white);
            p.Box(new Vector3(11.69f, 0.612f, 1.2f), new Vector3(0.08f, 0.025f, 0.66f), white);
            p.Box(new Vector3(10.8f, 0.602f, 1.2f), new Vector3(1.64f, 0.004f, 0.62f), M(new Color(0.72f, 0.78f, 0.82f)));
            p.Box(new Vector3(11.62f, 0.7f, 1.2f), new Vector3(0.12f, 0.03f, 0.03f), M(Steel));
            // toilet against the north wall (face z 4.925)
            p.Box(new Vector3(8.0f, 0.62f, 4.83f), new Vector3(0.4f, 0.36f, 0.18f), white);
            p.Cyl(new Vector3(8.0f, 0.18f, 4.6f), Quaternion.identity, 0.12f, 0.15f, 0.36f, 10, white);
            p.Sphere(new Vector3(8.0f, 0.38f, 4.55f), new Vector3(0.19f, 0.06f, 0.24f), 10, 4, white);
            p.Box(new Vector3(8.0f, 0.43f, 4.55f), new Vector3(0.36f, 0.025f, 0.44f), white);
            // vanity, basin, mirror (unlit light grey-blue)
            p.Box(new Vector3(9.4f, 0.42f, 4.7f), new Vector3(0.8f, 0.84f, 0.45f), Or(cat != null ? cat.paintedWood : null, TrimWhite));
            p.Box(new Vector3(9.4f, 0.86f, 4.69f), new Vector3(0.84f, 0.04f, 0.48f), Or(cat != null ? cat.counterStone : null, new Color(0.85f, 0.85f, 0.83f)));
            p.Box(new Vector3(9.4f, 0.883f, 4.66f), new Vector3(0.4f, 0.006f, 0.3f), M(new Color(0.8f, 0.82f, 0.84f)));
            p.Box(new Vector3(9.4f, 1.5f, 4.918f), new Vector3(0.72f, 0.82f, 0.014f), M(Steel));
            p.Box(new Vector3(9.4f, 1.5f, 4.909f), new Vector3(0.68f, 0.78f, 0.004f), Unlit(new Color(0.64f, 0.7f, 0.76f)));
            // towel rail with towel (east wall face x 11.925), bath mat
            p.Cyl(new Vector3(11.87f, 1.12f, 4.25f), Quaternion.Euler(90f, 0, 0), 0.012f, 0.012f, 0.62f, 6, M(Steel));
            p.Box(new Vector3(11.9f, 1.12f, 3.96f), new Vector3(0.05f, 0.02f, 0.02f), M(Steel));
            p.Box(new Vector3(11.9f, 1.12f, 4.54f), new Vector3(0.05f, 0.02f, 0.02f), M(Steel));
            p.Box(new Vector3(11.87f, 0.9f, 4.25f), new Vector3(0.045f, 0.46f, 0.46f), M(new Color(0.25f, 0.55f, 0.55f)));
            p.Box(new Vector3(10.8f, 0.024f, 1.95f), new Vector3(0.8f, 0.008f, 0.5f), M(new Color(0.85f, 0.85f, 0.8f)));
        }

        // ---------- fake ambient occlusion ----------
        static void FurnitureShadows(Transform root, Transform furniture)
        {
            for (int i = 0; i < furniture.childCount; i++)
            {
                var go = furniture.GetChild(i).gameObject;
                Bounds b;
                if (!WorldBounds(go, out b)) continue;
                if (b.min.y > 0.1f || b.size.y < 0.25f || b.size.x * b.size.z < 0.04f) continue;
                var c = root.InverseTransformPoint(b.center);
                Shadow(c.x, c.z, b.size.x * 1.3f, b.size.z * 1.3f);
            }
        }

        static void FloorStrips(HouseLayout layout, Parts p)
        {
            var m = StripMat();
            const float w = 0.3f, y = 0.0215f;
            foreach (var r in layout.rooms)
            {
                float x0 = r.x1 + T / 2f, x1 = r.x2 - T / 2f, z0 = r.z1 + T / 2f, z1 = r.z2 - T / 2f;
                float lx = x1 - x0, lz = z1 - z0;
                // v = 0 on the wall side, 1 toward the room centre
                p.Quad(new Vector3(x0, y, z0), new Vector3(x0, y, z0 + w), new Vector3(x1, y, z0 + w), new Vector3(x1, y, z0), Vector3.up, m, new Vector2(lx, 1f));
                p.Quad(new Vector3(x0, y, z1), new Vector3(x0, y, z1 - w), new Vector3(x1, y, z1 - w), new Vector3(x1, y, z1), Vector3.up, m, new Vector2(lx, 1f));
                p.Quad(new Vector3(x0, y, z0), new Vector3(x0 + w, y, z0), new Vector3(x0 + w, y, z1), new Vector3(x0, y, z1), Vector3.up, m, new Vector2(lz, 1f));
                p.Quad(new Vector3(x1, y, z0), new Vector3(x1 - w, y, z0), new Vector3(x1 - w, y, z1), new Vector3(x1, y, z1), Vector3.up, m, new Vector2(lz, 1f));
            }
        }
    }
}
