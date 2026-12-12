// Builds the house from house_layout.json: walls, floors, door headers, hinged doors, furniture,
// assembly-point sign and one teleport marker per graph node. HouseDetail adds the interior detail
// layer and Exterior the roof, street and neighbourhood. Everything that never moves sits under
// staticRoot and is static-batched at the end; doors, markers, lamp shades, lights, the sign and
// the waving neighbour stay dynamic. CC0 models from the asset catalog are used when present,
// otherwise simple primitives.
using System.Collections.Generic;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    /// <summary>One ceiling fixture: bulb position (world) for a Light, and the glowing shade renderer (lib.unlit, tinted via SetColor).</summary>
    public class RoomLamp
    {
        public string room;
        public Vector3 bulb;
        public Renderer shade;
    }

    public class BuiltHouse
    {
        public Transform root;
        /// <summary>Parent of everything that never moves (static-batched at the end of Build).</summary>
        public Transform staticRoot;
        public readonly Dictionary<string, DoorView> doors = new Dictionary<string, DoorView>();
        public readonly Dictionary<string, TeleportMarker> markers = new Dictionary<string, TeleportMarker>();
        public GameObject assemblySignText;
        /// <summary>One ceiling fixture per room (two in the hallway). No Light components are added here.</summary>
        public readonly List<RoomLamp> lamps = new List<RoomLamp>();
        /// <summary>[0] street lamp by the assembly point, [1] street lamp east, [2] porch light, [3] back-door security light.</summary>
        public readonly List<Light> streetLights = new List<Light>();
        /// <summary>Every window pane renderer (inside panes dark blue-grey, outside panes warm "lit room").</summary>
        public readonly List<Renderer> windowGlass = new List<Renderer>();
        /// <summary>Neighbour on the sidewalk beyond the assembly sign; set waving = true to wave.</summary>
        public Waver neighbour;
    }

    public static class HouseBuilder
    {
        internal const float DoorHeight = 2.05f;
        static readonly Color WallColor = new Color(0.88f, 0.86f, 0.82f);
        static readonly Color DoorColor = new Color(0.55f, 0.36f, 0.2f);
        static readonly Color BackDoorColor = new Color(0.25f, 0.42f, 0.32f);
        static readonly Color DoorWoodTint = new Color(1f, 0.96f, 0.92f);
        static readonly Color BackDoorPaint = new Color(0.33f, 0.56f, 0.42f);

        public static Vector3 NodePos(LayoutNode n) { return new Vector3(n.x, 0f, n.z); }

        /// <summary>
        /// Cube primitive. Static geometry uses a shared per-colour lit material (batchable); tintable = true keeps
        /// the shared lit material with a property-block colour (door panels, which DoorView re-tints).
        /// </summary>
        internal static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Color color, MaterialLibrary lib, bool collider = true, bool tintable = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (tintable) { r.sharedMaterial = lib.lit; MaterialLibrary.SetColor(r, color); }
            else r.sharedMaterial = lib.LitColor(color);
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        static GameObject Segment(Transform parent, string name, float x1, float z1, float x2, float z2, float y0, float y1, float thick, Color c, MaterialLibrary lib)
        {
            var a = new Vector3(x1, 0, z1);
            var b = new Vector3(x2, 0, z2);
            float len = Vector3.Distance(a, b);
            if (len < 0.01f) return null;
            var go = Box(parent, name, (a + b) / 2 + Vector3.up * (y0 + y1) / 2, new Vector3(thick, y1 - y0, len + thick), c, lib);
            go.transform.localRotation = Quaternion.LookRotation(b - a);
            var cat = AssetCatalog.Load();
            if (cat != null && cat.wallInterior != null)
                MaterialLibrary.SetTextured(go.GetComponent<Renderer>(), cat.wallInterior, new Vector2((len + thick) / 2f, (y1 - y0) / 2f));
            return go;
        }

        static void Tex(GameObject go, Material m, float tilesX, float tilesY)
        {
            if (go != null && m != null) MaterialLibrary.SetTextured(go.GetComponent<Renderer>(), m, new Vector2(tilesX, tilesY));
        }

        /// <summary>Places a CC0 model from the asset catalog: scaled to the given height, centred on (x, z), base at y. False when missing.</summary>
        internal static bool Place(AssetCatalog cat, Transform parent, string key, float x, float z, float yaw, float height, float y = 0f)
        {
            return PlaceGo(cat, parent, key, x, z, yaw, height, y) != null;
        }

        // models whose file holds several items side by side (measured footprint 4-8 m): primitives are used instead
        static bool TooWide(string key, float wide)
        {
            return (key == "wooden_bookshelf_worn" || key == "steel_frame_shelves_01") && wide > 1.5f;
        }

        static readonly System.Text.StringBuilder placedLog = new System.Text.StringBuilder();
        /// <summary>Sizes of every placed model (diagnostics, logged once after the build).</summary>
        public static string PlacedLog { get { return placedLog.ToString(); } }

        /// <summary>As Place, returning the placed object (null when the model is missing).</summary>
        internal static GameObject PlaceGo(AssetCatalog cat, Transform parent, string key, float x, float z, float yaw, float height, float y = 0f)
        {
            var e = cat != null ? cat.Entry(key) : null;
            if (e == null) return null;
            var go = (GameObject)Object.Instantiate(e.prefab, parent);
            go.name = key;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { Object.Destroy(go); return null; }
            foreach (var r in rs)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (e.material != null) { mats[i] = e.material; continue; }
                    if (e.materials == null || mats[i] == null) continue;
                    string slot = mats[i].name.ToLowerInvariant();
                    foreach (var m in e.materials)
                    {
                        if (m == null) continue;
                        string stem = m.name.Substring(2).ToLowerInvariant();   // "M_" + texture stem
                        if (slot.Contains(stem) || stem.Contains(slot)) { mats[i] = m; break; }
                    }
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (var col in go.GetComponentsInChildren<Collider>()) Object.Destroy(col);
            var bnd = rs[0].bounds;
            foreach (var r in rs) bnd.Encapsulate(r.bounds);
            if (bnd.size.y > 1e-4f) go.transform.localScale *= height / bnd.size.y;
            bnd = rs[0].bounds;
            foreach (var r in rs) bnd.Encapsulate(r.bounds);
            go.transform.position += new Vector3(x - bnd.center.x, y - bnd.min.y, z - bnd.center.z);
            float wide = Mathf.Max(bnd.size.x, bnd.size.z);
            long tris = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) for (int k = 0; k < mf.sharedMesh.subMeshCount; k++) tris += mf.sharedMesh.GetIndexCount(k) / 3;
            // phone budget: very dense scans (hydrant 86k, plant 70k triangles) give way to primitives
            long cap = Quality.High ? 40000 : 12000;
            if (tris > cap) { Debug.Log("[MM806] model " + key + " skipped: " + tris + " triangles > " + cap); Object.DestroyImmediate(go); return null; }
            if (wide > height * 5f + 1f || Mathf.Max(wide, bnd.size.y) < 0.06f || TooWide(key, wide))
            {
                // a model authored lying flat (thin in Y) would be blown up to many metres: drop it, the caller's stand-in is used
                Debug.LogWarning("[MM806] model " + key + " rejected: " + bnd.size + " for height " + height);
                Object.DestroyImmediate(go);
                return null;
            }
            placedLog.Append(key).Append(' ').Append(bnd.size.ToString("F2")).Append(" tris=").Append(tris).Append("; ");
            return go;
        }

        public static BuiltHouse Build(HouseLayout layout, MaterialLibrary lib, Transform parent)
        {
            var h = new BuiltHouse();
            h.root = new GameObject("House_" + layout.scenario_id).transform;
            h.root.SetParent(parent, false);
            h.staticRoot = new GameObject("Static").transform;
            h.staticRoot.SetParent(h.root, false);
            var env = new GameObject("Environment").transform; env.SetParent(h.staticRoot, false);
            var walls = new GameObject("Walls").transform; walls.SetParent(h.staticRoot, false);
            var furniture = new GameObject("Furniture").transform; furniture.SetParent(h.staticRoot, false);
            float H = layout.wall_height, T = layout.wall_thickness;
            var cat = AssetCatalog.Load();
            Parts.TotalTriangles = 0;
            HouseDetail.Begin(lib, cat, H, T);

            // ground (the street, sidewalks and driveway are built by Exterior); paths to the assembly point
            var lawn = Box(env, "Lawn", new Vector3(5f, -0.05f, 4f), new Vector3(400f, 0.1f, 400f), new Color(0.2f, 0.3f, 0.16f), lib);
            var pathStones = Box(env, "PathStones", new Vector3(-2f, 0.01f, 4f), new Vector3(1.2f, 0.02f, 14f), new Color(0.62f, 0.6f, 0.55f), lib, false);
            if (cat != null) { Tex(lawn, cat.grass, 400f / 3f, 400f / 3f); Tex(pathStones, cat.paving, 0.8f, 9f); }

            // floors and ceiling
            foreach (var r in layout.rooms)
            {
                var floor = Box(h.staticRoot, "Floor_" + r.name, new Vector3((r.x1 + r.x2) / 2, 0.01f, (r.z1 + r.z2) / 2),
                    new Vector3(r.x2 - r.x1, 0.02f, r.z2 - r.z1), new Color(r.r, r.g, r.b), lib);
                if (cat == null) continue;
                bool tiled = r.name == "Kitchen" || r.name == "Bathroom" || r.name == "Mudroom" || r.name == "Laundry";
                Tex(floor, tiled ? cat.floorTile : cat.floorWood, (r.x2 - r.x1) / (tiled ? 1.2f : 2f), (r.z2 - r.z1) / (tiled ? 1.2f : 2f));
            }
            var ceiling = Box(h.staticRoot, "Ceiling", new Vector3(6f, H + 0.05f, 4.5f), new Vector3(12.2f, 0.1f, 9.2f), new Color(0.93f, 0.93f, 0.9f), lib);
            if (cat != null && cat.wallInterior != null) Tex(ceiling, cat.wallInterior, 12.2f / 2.5f, 9.2f / 2.5f);

            // walls; siding veneer on the outside of the exterior walls (bricks if siding is missing)
            var sidingMat = cat != null ? (cat.siding != null ? cat.siding : cat.wallExterior) : null;
            foreach (var w in layout.walls)
            {
                Segment(walls, "Wall", w.x1, w.z1, w.x2, w.z2, 0f, H, T, WallColor, lib);
                Vector3 outward = Vector3.zero;
                if (w.x1 == 0f && w.x2 == 0f) outward = Vector3.left;
                else if (w.x1 == 12f && w.x2 == 12f) outward = Vector3.right;
                else if (w.z1 == 0f && w.z2 == 0f) outward = Vector3.back;
                else if (w.z1 == 9f && w.z2 == 9f) outward = Vector3.forward;
                if (outward == Vector3.zero) continue;
                var off = outward * (T / 2f + 0.02f);
                var veneer = Segment(walls, "Siding", w.x1 + off.x, w.z1 + off.z, w.x2 + off.x, w.z2 + off.z, 0f, H + 0.05f, 0.04f, new Color(0.7f, 0.73f, 0.7f), lib);
                float len = Mathf.Sqrt((w.x2 - w.x1) * (w.x2 - w.x1) + (w.z2 - w.z1) * (w.z2 - w.z1));
                if (sidingMat != null) Tex(veneer, sidingMat, len / 1.5f, H / 1.5f);
                else if (veneer != null)
                {
                    var vr = veneer.GetComponent<Renderer>();
                    vr.SetPropertyBlock(null);   // drop the interior-plaster tiling block from Segment
                    vr.sharedMaterial = lib.LitColor(new Color(0.7f, 0.73f, 0.7f));
                }
            }

            // doors: header above the opening + hinged panel (tinted by DoorView) + panelled leaf detail
            foreach (var d in layout.doors)
            {
                bool alongX = d.axis == "x";
                float ex = alongX ? d.hinge_x + d.width : d.hinge_x;
                float ez = alongX ? d.hinge_z : d.hinge_z + d.width;
                if (!d.tutorial) Segment(walls, "Header_" + d.id, d.hinge_x, d.hinge_z, ex, ez, DoorHeight, H, T, WallColor, lib);

                bool back = d.id == "D_BACK";
                var pivot = new GameObject("Door_" + d.id).transform;
                pivot.SetParent(h.root, false);
                pivot.localPosition = new Vector3(d.hinge_x, 0, d.hinge_z);
                Color tint = back ? BackDoorColor : DoorColor;
                var panelGo = Box(pivot, "Panel", Vector3.zero, Vector3.one, tint, lib, true, true);
                Vector3 along = alongX ? Vector3.right : Vector3.forward;
                panelGo.transform.localPosition = along * (d.width / 2) + Vector3.up * (DoorHeight / 2);
                panelGo.transform.localScale = alongX ? new Vector3(d.width - 0.04f, DoorHeight, 0.05f) : new Vector3(0.05f, DoorHeight, d.width - 0.04f);
                var panelRenderer = panelGo.GetComponent<Renderer>();
                var leafTex = cat != null ? (back ? cat.paintedWood : cat.door) : null;
                if (leafTex != null)
                {
                    MaterialLibrary.SetTextured(panelRenderer, leafTex, new Vector2(d.width, DoorHeight / 2f));
                    tint = back ? BackDoorPaint : DoorWoodTint;
                    MaterialLibrary.SetColor(panelRenderer, tint);
                }
                if (back)
                {
                    // glass panel with light behind it: a readable "this leads outside" cue
                    var glass = Box(pivot, "Window", along * (d.width / 2) + Vector3.up * 1.45f,
                        alongX ? new Vector3(d.width * 0.6f, 0.6f, 0.07f) : new Vector3(0.07f, 0.6f, d.width * 0.6f), new Color(0.75f, 0.9f, 1f), lib, false, true);
                    glass.GetComponent<Renderer>().sharedMaterial = lib.unlit;
                    MaterialLibrary.SetColor(glass.GetComponent<Renderer>(), new Color(0.3f, 0.38f, 0.5f));   // night outside: dim blue, a little lighter than the walls
                }
                if (d.tutorial)
                    Box(walls, "ClosetBack", new Vector3(d.hinge_x + 0.05f, DoorHeight / 2, d.hinge_z + d.width / 2), new Vector3(0.02f, DoorHeight, d.width), new Color(0.15f, 0.12f, 0.1f), lib, false);
                HouseDetail.DoorLeaf(d, pivot, back);
                var view = panelGo.AddComponent<DoorView>();
                view.Init(d, pivot, panelRenderer, tint);
                h.doors[d.id] = view;
            }

            // furniture: CC0 models when downloaded (MM806 > 7), otherwise simple recognisable volumes.
            // The bed is procedural (HouseDetail), headboard on the east wall; the nightstand sits beside its head.
            var nightstand = PlaceGo(cat, furniture, "ClassicNightstand_01", 11.62f, 5.32f, 0f, 0.6f);
            if (nightstand != null) HouseDetail.FitFootprint(nightstand, 0.45f, 0.42f);
            else Box(furniture, "Nightstand", new Vector3(11.62f, 0.3f, 5.32f), new Vector3(0.45f, 0.6f, 0.42f), new Color(0.5f, 0.35f, 0.2f), lib);
            Place(cat, furniture, "drawer_cabinet", 8.4f, 5.35f, 0f, 1.6f);
            // kitchen (x 0-5, z 5-7.4): counter and stove on the west wall, a tall pantry beside the hallway opening
            // hides the three junction doors from the hallway (J1), so the choice is made in the kitchen (J2)
            var counterBody = Box(furniture, "KitchenCounter", new Vector3(0.4f, 0.43f, 6.55f), new Vector3(0.65f, 0.86f, 1.3f), new Color(0.86f, 0.85f, 0.8f), lib);
            var counterTop = Box(furniture, "CounterTop", new Vector3(0.4f, 0.885f, 6.55f), new Vector3(0.7f, 0.05f, 1.34f), new Color(0.25f, 0.25f, 0.27f), lib, false);
            if (cat != null)
            {
                Tex(counterBody, cat.paintedWood != null ? cat.paintedWood : cat.floorWood, 0.5f, 0.6f);
                Tex(counterTop, cat.counterStone, 0.7f, 1.34f);
            }
            if (!Place(cat, furniture, "electric_stove", 0.38f, 5.55f, 90f, 0.86f))
                Box(furniture, "Stove", new Vector3(0.38f, 0.43f, 5.55f), new Vector3(0.6f, 0.86f, 0.55f), new Color(0.85f, 0.85f, 0.85f), lib);
            Place(cat, furniture, "vintage_microwave", 0.45f, 6.85f, 90f, 0.35f, 0.91f);
            var pantry = Box(furniture, "Pantry", new Vector3(4.62f, 1.05f, 5.62f), new Vector3(0.6f, 2.1f, 1.1f), new Color(0.82f, 0.8f, 0.74f), lib);
            if (cat != null) Tex(pantry, cat.paintedWood, 0.6f, 2.1f);
            Box(furniture, "Fridge", new Vector3(4.62f, 0.9f, 7.0f), new Vector3(0.65f, 1.8f, 0.6f), new Color(0.9f, 0.9f, 0.91f), lib);
            // mudroom (x 0-2.55, z 7.4-9): bench and the extinguisher by the back door; the coat-and-boots cue on the
            // kitchen side of the mudroom door is built by HouseDetail
            Box(furniture, "MudroomBench", new Vector3(2.2f, 0.22f, 8.2f), new Vector3(0.45f, 0.44f, 1.1f), new Color(0.5f, 0.36f, 0.22f), lib);
            Place(cat, furniture, "korean_fire_extinguisher_01", 0.25f, 8.6f, 90f, 0.6f);
            Box(furniture, "Doormat", new Vector3(1.95f, 0.022f, 6.95f), new Vector3(0.85f, 0.008f, 0.5f), new Color(0.3f, 0.22f, 0.14f), lib, false);
            // laundry (x 2.55-5, z 7.4-9): dead end with no outside door
            Box(furniture, "Washer", new Vector3(4.6f, 0.45f, 8.55f), new Vector3(0.62f, 0.9f, 0.62f), new Color(0.95f, 0.95f, 0.96f), lib);
            Box(furniture, "Dryer", new Vector3(3.95f, 0.45f, 8.55f), new Vector3(0.62f, 0.9f, 0.62f), new Color(0.95f, 0.95f, 0.96f), lib);
            Box(furniture, "LaundryShelf", new Vector3(4.0f, 1.5f, 8.88f), new Vector3(1.4f, 0.05f, 0.3f), new Color(0.6f, 0.45f, 0.3f), lib, false);
            // living room: the fire burns on the sofa at (2.6, 1.9), top ~0.85 m
            // sofa_02 stays: sofa_03 was tried in v4 but its fringe needs an opacity map and rendered as a solid slab
            if (!Place(cat, furniture, "sofa_02", 2.6f, 1.9f, 0f, 0.72f))
                Box(furniture, "Sofa", new Vector3(2.6f, 0.4f, 1.9f), new Vector3(2.0f, 0.8f, 0.9f), new Color(0.3f, 0.15f, 0.1f), lib);
            Place(cat, furniture, "coffee_table_round_01", 2.0f, 3.1f, 0f, 0.45f);
            if (Place(cat, furniture, "small_wooden_table_01", 3.7f, 4.62f, 180f, 0.53f))
            {
                if (!Place(cat, furniture, "television_02", 3.7f, 4.62f, 180f, 0.5f, 0.53f))
                    Place(cat, furniture, "Television_01", 3.7f, 4.62f, 180f, 0.42f, 0.53f);
            }
            else
                Box(furniture, "TVStand", new Vector3(0.35f, 0.3f, 3.2f), new Vector3(0.5f, 0.6f, 1.6f), new Color(0.2f, 0.2f, 0.22f), lib);
            if (!Place(cat, furniture, "wooden_bookshelf_worn", 0.36f, 3.4f, 90f, 2.0f))
            {
                Box(furniture, "Bookshelf", new Vector3(0.24f, 0.95f, 3.4f), new Vector3(0.32f, 1.9f, 0.9f), new Color(0.42f, 0.28f, 0.16f), lib, false);
                for (int i = 0; i < 4; i++)
                    Box(furniture, "Books", new Vector3(0.3f, 0.32f + i * 0.45f, 3.4f), new Vector3(0.22f, 0.24f, 0.78f), i % 2 == 0 ? new Color(0.5f, 0.2f, 0.18f) : new Color(0.2f, 0.3f, 0.42f), lib, false);
            }
            Place(cat, furniture, "ArmChair_01", 4.15f, 1.0f, -40f, 1.0f);
            if (!Place(cat, furniture, "potted_plant_02", 4.5f, 4.5f, 0f, 0.84f)) Place(cat, furniture, "potted_plant_04", 4.5f, 4.5f, 0f, 0.8f);
            Place(cat, furniture, "fire_alarm", 6.9f, 5.8f, -90f, 0.15f, 1.45f);
            Box(furniture, "Bathtub", new Vector3(10.8f, 0.3f, 1.2f), new Vector3(1.8f, 0.6f, 0.8f), Color.white, lib);
            Box(furniture, "BathroomDoorPainted", new Vector3(6.92f, DoorHeight / 2, 2.5f), new Vector3(0.02f, DoorHeight, 0.9f), DoorColor * 0.8f, lib, false);
            if (!Place(cat, env, "fire_hydrant", 6.5f, -5.1f, 0f, 0.8f, 0.1f))
            {
                var red = new Color(0.72f, 0.1f, 0.08f);
                Box(env, "Hydrant", new Vector3(6.5f, 0.42f, -5.1f), new Vector3(0.24f, 0.64f, 0.24f), red, lib, false);
                Box(env, "HydrantCap", new Vector3(6.5f, 0.78f, -5.1f), new Vector3(0.18f, 0.1f, 0.18f), red, lib, false);
                Box(env, "HydrantNozzles", new Vector3(6.5f, 0.56f, -5.1f), new Vector3(0.42f, 0.09f, 0.09f), new Color(0.6f, 0.08f, 0.06f), lib, false);
            }
            Place(cat, env, "planter_box_02", 3.7f, -0.6f, 0f, 0.45f);
            Place(cat, env, "planter_box_02", 0.6f, -0.6f, 0f, 0.45f);

            // detail layer (trims, windows, fixtures, props, contact shadows) and the neighbourhood
            HouseDetail.BuildInterior(h, layout, furniture);
            Exterior.Build(h, layout, lib, cat, env);

            // assembly point sign
            var a = layout.Node(layout.assembly_node);
            var sign = new GameObject("AssemblySign").transform;
            sign.SetParent(h.root, false);   // dynamic: its text is toggled at runtime
            sign.localPosition = new Vector3(a.x - 0.9f, 0, a.z - 0.4f);
            sign.localRotation = Quaternion.Euler(0, 200f, 0);   // text faces north, toward people arriving from the house
            Box(sign, "Pole", new Vector3(0, 1.1f, 0), new Vector3(0.08f, 2.2f, 0.08f), new Color(0.7f, 0.7f, 0.7f), lib);
            var board = Box(sign, "Board", new Vector3(0, 2.0f, -0.05f), new Vector3(1.1f, 0.6f, 0.04f), new Color(0.1f, 0.6f, 0.2f), lib);
            board.GetComponent<Renderer>().sharedMaterial = lib.unlit;
            MaterialLibrary.SetColor(board.GetComponent<Renderer>(), new Color(0.1f, 0.6f, 0.2f));
            var text = MaterialLibrary.MakeText(sign, "SignText", "ASSEMBLY\nPOINT", new Vector3(0, 2.0f, -0.08f), 0.18f, Color.white);
            h.assemblySignText = text.gameObject;

            // teleport markers
            var markers = new GameObject("TeleportMarkers").transform; markers.SetParent(h.root, false);
            foreach (var n in layout.nodes)
            {
                var m = new GameObject("Marker_" + n.id);
                m.transform.SetParent(markers, false);
                m.transform.localPosition = NodePos(n);
                var col = m.AddComponent<BoxCollider>();
                col.isTrigger = true;
                col.center = new Vector3(0, 0.35f, 0);
                col.size = new Vector3(0.9f, 0.7f, 0.9f);
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.name = "Disc";
                Object.Destroy(disc.GetComponent<Collider>());
                disc.transform.SetParent(m.transform, false);
                disc.transform.localPosition = new Vector3(0, 0.03f, 0);
                disc.transform.localScale = new Vector3(0.6f, 0.01f, 0.6f);
                disc.GetComponent<Renderer>().sharedMaterial = lib.unlit;
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "Beam";
                Object.Destroy(beam.GetComponent<Collider>());
                beam.transform.SetParent(m.transform, false);
                beam.transform.localPosition = new Vector3(0, 0.6f, 0);
                beam.transform.localScale = new Vector3(0.12f, 0.6f, 0.12f);
                beam.GetComponent<Renderer>().sharedMaterial = lib.transparent;
                var tm = m.AddComponent<TeleportMarker>();
                tm.Init(n.id, disc.GetComponent<Renderer>(), beam.GetComponent<Renderer>());
                h.markers[n.id] = tm;
                m.SetActive(false);
            }

            // room lights are added by EvacuationGame from h.lamps (one per fixture)
            Debug.Log("[MM806] placed models: " + PlacedLog);
#if UNITY_EDITOR
            if (!UnityEditor.SessionState.GetBool("MM806_NoBatch", false))   // perf comparison runs only
#endif
            CombineStatic(h);
            return h;
        }

        /// <summary>
        /// Static-batches every readable mesh under staticRoot. Imported model meshes without Read/Write enabled
        /// are skipped (StaticBatchingUtility cannot read them at runtime) and stay as ordinary renderers.
        /// </summary>
        static void CombineStatic(BuiltHouse h)
        {
            var filters = h.staticRoot.GetComponentsInChildren<MeshFilter>();
            var gos = new List<GameObject>(filters.Length);
            int skipped = 0;
            foreach (var f in filters)
            {
                var r = f.GetComponent<MeshRenderer>();
                if (r == null || f.sharedMesh == null) continue;
                if (!f.sharedMesh.isReadable) { skipped++; continue; }
                gos.Add(f.gameObject);
            }
            StaticBatchingUtility.Combine(gos.ToArray(), h.staticRoot.gameObject);
            Debug.Log("[MM806] House static renderers: " + filters.Length + " under staticRoot, " + gos.Count + " static-batched, "
                + skipped + " skipped (mesh not readable); procedural detail triangles: " + Parts.TotalTriangles);
        }
    }
}
