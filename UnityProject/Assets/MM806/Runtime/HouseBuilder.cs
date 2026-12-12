// Builds the original grey-box house from house_layout.json with Unity primitives only
// (no third-party assets): walls, floors, door headers, hinged doors, furniture, yard,
// street, assembly-point sign and one teleport marker per graph node.
using System.Collections.Generic;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    public class BuiltHouse
    {
        public Transform root;
        public readonly Dictionary<string, DoorView> doors = new Dictionary<string, DoorView>();
        public readonly Dictionary<string, TeleportMarker> markers = new Dictionary<string, TeleportMarker>();
        public GameObject assemblySignText;
    }

    public static class HouseBuilder
    {
        const float DoorHeight = 2.05f;
        static readonly Color WallColor = new Color(0.88f, 0.86f, 0.82f);
        static readonly Color DoorColor = new Color(0.55f, 0.36f, 0.2f);
        static readonly Color BackDoorColor = new Color(0.25f, 0.42f, 0.32f);

        public static Vector3 NodePos(LayoutNode n) { return new Vector3(n.x, 0f, n.z); }

        static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Color color, MaterialLibrary lib, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = lib.lit;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            MaterialLibrary.SetColor(r, color);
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

        /// <summary>Places a CC0 model from the asset catalog: scaled to the given height, centred on (x, z), base at y.</summary>
        static bool Place(AssetCatalog cat, Transform parent, string key, float x, float z, float yaw, float height, float y = 0f)
        {
            var e = cat != null ? cat.Entry(key) : null;
            if (e == null) return false;
            var go = (GameObject)Object.Instantiate(e.prefab, parent);
            go.name = key;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { Object.Destroy(go); return false; }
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
            return true;
        }

        public static BuiltHouse Build(HouseLayout layout, MaterialLibrary lib, Transform parent)
        {
            var h = new BuiltHouse();
            h.root = new GameObject("House_" + layout.scenario_id).transform;
            h.root.SetParent(parent, false);
            var env = new GameObject("Environment").transform; env.SetParent(h.root, false);
            var walls = new GameObject("Walls").transform; walls.SetParent(h.root, false);
            var furniture = new GameObject("Furniture").transform; furniture.SetParent(h.root, false);
            float H = layout.wall_height, T = layout.wall_thickness;

            // ground, street, sidewalk, fence
            var cat = AssetCatalog.Load();
            var lawn = Box(env, "Lawn", new Vector3(5f, -0.05f, 4f), new Vector3(50f, 0.1f, 40f), new Color(0.36f, 0.55f, 0.3f), lib);
            var sidewalk = Box(env, "Sidewalk", new Vector3(5f, 0.005f, -5.2f), new Vector3(50f, 0.02f, 1.6f), new Color(0.7f, 0.7f, 0.68f), lib);
            var street = Box(env, "Street", new Vector3(5f, 0.002f, -9f), new Vector3(50f, 0.02f, 6f), new Color(0.22f, 0.22f, 0.24f), lib);
            if (cat != null)
            {
                Tex(lawn, cat.grass, 50f / 3f, 40f / 3f);
                Tex(sidewalk, cat.paving, 50f / 1.6f, 1f);
                Tex(street, cat.asphalt, 50f / 4f, 6f / 4f);
            }
            for (float x = -4f; x < 15f; x += 2f)
                Box(env, "Fence_N", new Vector3(x + 1f, 0.6f, 13.5f), new Vector3(2f, 1.2f, 0.06f), new Color(0.6f, 0.5f, 0.38f), lib);
            for (float z = -1f; z < 13.5f; z += 2f)
                Box(env, "Fence_E", new Vector3(14.5f, 0.6f, z + 1f), new Vector3(0.06f, 1.2f, 2f), new Color(0.6f, 0.5f, 0.38f), lib);
            var pathStones = Box(env, "PathStones", new Vector3(-2f, 0.01f, 4f), new Vector3(1.2f, 0.02f, 14f), new Color(0.62f, 0.6f, 0.55f), lib, false);
            var frontWalk = Box(env, "FrontWalk", new Vector3(2.1f, 0.01f, -2.4f), new Vector3(1.2f, 0.02f, 4.6f), new Color(0.62f, 0.6f, 0.55f), lib, false);
            if (cat != null) { Tex(pathStones, cat.paving, 0.8f, 9f); Tex(frontWalk, cat.paving, 0.8f, 3f); }

            // floors and ceiling
            foreach (var r in layout.rooms)
            {
                var floor = Box(h.root, "Floor_" + r.name, new Vector3((r.x1 + r.x2) / 2, 0.01f, (r.z1 + r.z2) / 2),
                    new Vector3(r.x2 - r.x1, 0.02f, r.z2 - r.z1), new Color(r.r, r.g, r.b), lib);
                if (cat == null) continue;
                bool tiled = r.name == "Kitchen" || r.name == "Bathroom" || r.name == "Mudroom" || r.name == "Laundry";
                Tex(floor, tiled ? cat.floorTile : cat.floorWood, (r.x2 - r.x1) / (tiled ? 1.2f : 2f), (r.z2 - r.z1) / (tiled ? 1.2f : 2f));
            }
            var ceiling = Box(h.root, "Ceiling", new Vector3(6f, H + 0.05f, 4.5f), new Vector3(12.2f, 0.1f, 9.2f), new Color(0.93f, 0.93f, 0.9f), lib);
            if (cat != null && cat.wallInterior != null) Tex(ceiling, cat.wallInterior, 12.2f / 2.5f, 9.2f / 2.5f);
            Box(h.root, "Roof", new Vector3(6f, H + 0.25f, 4.5f), new Vector3(12.8f, 0.3f, 9.8f), new Color(0.35f, 0.2f, 0.18f), lib);

            foreach (var w in layout.walls)
            {
                Segment(walls, "Wall", w.x1, w.z1, w.x2, w.z2, 0f, H, T, WallColor, lib);
                // brick veneer on the outside of the exterior walls
                if (cat == null || cat.wallExterior == null) continue;
                Vector3 outward = Vector3.zero;
                if (w.x1 == 0f && w.x2 == 0f) outward = Vector3.left;
                else if (w.x1 == 12f && w.x2 == 12f) outward = Vector3.right;
                else if (w.z1 == 0f && w.z2 == 0f) outward = Vector3.back;
                else if (w.z1 == 9f && w.z2 == 9f) outward = Vector3.forward;
                if (outward == Vector3.zero) continue;
                var off = outward * (T / 2f + 0.02f);
                var veneer = Segment(walls, "Brick", w.x1 + off.x, w.z1 + off.z, w.x2 + off.x, w.z2 + off.z, 0f, H + 0.05f, 0.04f, WallColor, lib);
                float len = Mathf.Sqrt((w.x2 - w.x1) * (w.x2 - w.x1) + (w.z2 - w.z1) * (w.z2 - w.z1));
                Tex(veneer, cat.wallExterior, len / 1.5f, H / 1.5f);
            }

            // doors: header above the opening + hinged panel
            foreach (var d in layout.doors)
            {
                bool alongX = d.axis == "x";
                float ex = alongX ? d.hinge_x + d.width : d.hinge_x;
                float ez = alongX ? d.hinge_z : d.hinge_z + d.width;
                if (!d.tutorial) Segment(walls, "Header_" + d.id, d.hinge_x, d.hinge_z, ex, ez, DoorHeight, H, T, WallColor, lib);

                var pivot = new GameObject("Door_" + d.id).transform;
                pivot.SetParent(h.root, false);
                pivot.localPosition = new Vector3(d.hinge_x, 0, d.hinge_z);
                var panelGo = Box(pivot, "Panel", Vector3.zero, Vector3.one, d.id == "D_BACK" ? BackDoorColor : DoorColor, lib);
                Vector3 along = alongX ? Vector3.right : Vector3.forward;
                panelGo.transform.localPosition = along * (d.width / 2) + Vector3.up * (DoorHeight / 2);
                panelGo.transform.localScale = alongX ? new Vector3(d.width - 0.04f, DoorHeight, 0.05f) : new Vector3(0.05f, DoorHeight, d.width - 0.04f);
                Box(pivot, "Handle", along * (d.width - 0.12f) + Vector3.up * 1.0f,
                    alongX ? new Vector3(0.1f, 0.04f, 0.14f) : new Vector3(0.14f, 0.04f, 0.1f), new Color(0.85f, 0.8f, 0.5f), lib, false);
                if (d.id == "D_BACK")
                {
                    // glass panel with daylight behind it: a readable "this leads outside" cue
                    var glass = Box(pivot, "Window", along * (d.width / 2) + Vector3.up * 1.45f,
                        alongX ? new Vector3(d.width * 0.6f, 0.6f, 0.07f) : new Vector3(0.07f, 0.6f, d.width * 0.6f), new Color(0.75f, 0.9f, 1f), lib, false);
                    glass.GetComponent<Renderer>().sharedMaterial = lib.unlit;
                    MaterialLibrary.SetColor(glass.GetComponent<Renderer>(), new Color(0.78f, 0.92f, 1f));
                }
                if (d.tutorial)
                    Box(h.root, "ClosetBack", new Vector3(d.hinge_x + 0.05f, DoorHeight / 2, d.hinge_z + d.width / 2), new Vector3(0.02f, DoorHeight, d.width), new Color(0.15f, 0.12f, 0.1f), lib, false);
                var view = panelGo.AddComponent<DoorView>();
                view.Init(d, pivot, panelGo.GetComponent<Renderer>(), d.id == "D_BACK" ? BackDoorColor : DoorColor);
                h.doors[d.id] = view;
            }

            // furniture: CC0 models when downloaded (MM806 > 7), otherwise simple recognisable volumes
            if (!Place(cat, furniture, "vintage_day_bed", 11.45f, 6.35f, -90f, 1.0f))
                Box(furniture, "Bed", new Vector3(10.6f, 0.3f, 6.2f), new Vector3(1.6f, 0.6f, 2.1f), new Color(0.45f, 0.5f, 0.75f), lib);
            if (!Place(cat, furniture, "ClassicNightstand_01", 10.6f, 5.35f, 0f, 0.7f))
                Box(furniture, "Nightstand", new Vector3(11.6f, 0.3f, 5.4f), new Vector3(0.5f, 0.6f, 0.5f), new Color(0.5f, 0.35f, 0.2f), lib);
            Place(cat, furniture, "drawer_cabinet", 8.4f, 5.35f, 0f, 1.6f);
            // kitchen (x 0-5, z 5-7.4): counter and stove on the west wall, a tall pantry beside the hallway opening
            // hides the three junction doors from the hallway (J1), so the choice is made in the kitchen (J2)
            var counterBody = Box(furniture, "KitchenCounter", new Vector3(0.4f, 0.43f, 6.55f), new Vector3(0.65f, 0.86f, 1.3f), new Color(0.86f, 0.85f, 0.8f), lib);
            Box(furniture, "CounterTop", new Vector3(0.4f, 0.885f, 6.55f), new Vector3(0.7f, 0.05f, 1.34f), new Color(0.25f, 0.25f, 0.27f), lib, false);
            if (cat != null && cat.floorWood != null) Tex(counterBody, cat.floorWood, 0.5f, 0.6f);
            if (!Place(cat, furniture, "electric_stove", 0.38f, 5.55f, 90f, 0.86f))
                Box(furniture, "Stove", new Vector3(0.38f, 0.43f, 5.55f), new Vector3(0.6f, 0.86f, 0.55f), new Color(0.85f, 0.85f, 0.85f), lib);
            Place(cat, furniture, "vintage_microwave", 0.45f, 6.85f, 90f, 0.35f, 0.91f);
            Box(furniture, "Pantry", new Vector3(4.62f, 1.05f, 5.62f), new Vector3(0.6f, 2.1f, 1.1f), new Color(0.82f, 0.8f, 0.74f), lib);
            Box(furniture, "Fridge", new Vector3(4.62f, 0.9f, 7.0f), new Vector3(0.65f, 1.8f, 0.6f), new Color(0.93f, 0.93f, 0.94f), lib);
            // mudroom (x 0-2.55, z 7.4-9): bench, coats and the extinguisher by the back door
            Box(furniture, "MudroomBench", new Vector3(2.2f, 0.22f, 8.2f), new Vector3(0.45f, 0.44f, 1.1f), new Color(0.5f, 0.36f, 0.22f), lib);
            Place(cat, furniture, "korean_fire_extinguisher_01", 0.25f, 8.6f, 90f, 0.6f);
            // cue on the kitchen side of the mudroom door (fair without the map): coat hooks with coats and boots
            Box(furniture, "CoatHookRail", new Vector3(1.0f, 1.72f, 7.28f), new Vector3(0.8f, 0.07f, 0.04f), new Color(0.35f, 0.25f, 0.16f), lib, false);
            Box(furniture, "CoatRed", new Vector3(0.78f, 1.32f, 7.2f), new Vector3(0.34f, 0.72f, 0.12f), new Color(0.66f, 0.14f, 0.12f), lib, false);
            Box(furniture, "CoatRedShoulders", new Vector3(0.78f, 1.64f, 7.21f), new Vector3(0.24f, 0.1f, 0.1f), new Color(0.6f, 0.12f, 0.1f), lib, false);
            Box(furniture, "CoatBlue", new Vector3(1.2f, 1.34f, 7.2f), new Vector3(0.32f, 0.68f, 0.12f), new Color(0.16f, 0.26f, 0.45f), lib, false);
            Box(furniture, "CoatBlueShoulders", new Vector3(1.2f, 1.64f, 7.21f), new Vector3(0.22f, 0.1f, 0.1f), new Color(0.14f, 0.22f, 0.4f), lib, false);
            Box(furniture, "BootL", new Vector3(0.88f, 0.13f, 7.14f), new Vector3(0.12f, 0.26f, 0.28f), new Color(0.15f, 0.13f, 0.12f), lib, false);
            Box(furniture, "BootR", new Vector3(1.06f, 0.13f, 7.14f), new Vector3(0.12f, 0.26f, 0.28f), new Color(0.15f, 0.13f, 0.12f), lib, false);
            Box(furniture, "Doormat", new Vector3(1.95f, 0.012f, 6.95f), new Vector3(0.85f, 0.02f, 0.5f), new Color(0.3f, 0.22f, 0.14f), lib, false);
            // laundry (x 2.55-5, z 7.4-9): dead end with no outside door
            Box(furniture, "Washer", new Vector3(4.6f, 0.45f, 8.55f), new Vector3(0.62f, 0.9f, 0.62f), new Color(0.95f, 0.95f, 0.96f), lib);
            Box(furniture, "Dryer", new Vector3(3.95f, 0.45f, 8.55f), new Vector3(0.62f, 0.9f, 0.62f), new Color(0.95f, 0.95f, 0.96f), lib);
            Box(furniture, "LaundryShelf", new Vector3(4.0f, 1.5f, 8.88f), new Vector3(1.4f, 0.05f, 0.3f), new Color(0.6f, 0.45f, 0.3f), lib, false);
            if (!Place(cat, furniture, "sofa_02", 2.6f, 1.9f, 0f, 0.72f))
                Box(furniture, "Sofa", new Vector3(2.6f, 0.4f, 1.9f), new Vector3(2.0f, 0.8f, 0.9f), new Color(0.3f, 0.15f, 0.1f), lib);
            Place(cat, furniture, "coffee_table_round_01", 2.0f, 3.1f, 0f, 0.45f);
            if (Place(cat, furniture, "small_wooden_table_01", 3.7f, 4.62f, 180f, 0.53f))
                Place(cat, furniture, "Television_01", 3.7f, 4.62f, 180f, 0.42f, 0.53f);
            else
                Box(furniture, "TVStand", new Vector3(0.35f, 0.3f, 3.2f), new Vector3(0.5f, 0.6f, 1.6f), new Color(0.2f, 0.2f, 0.22f), lib);
            Place(cat, furniture, "wooden_bookshelf_worn", 0.36f, 3.4f, 90f, 2.0f);
            Place(cat, furniture, "ArmChair_01", 4.15f, 1.0f, -40f, 1.0f);
            Place(cat, furniture, "potted_plant_02", 4.5f, 4.5f, 0f, 0.84f);
            Place(cat, furniture, "fire_alarm", 6.9f, 5.8f, -90f, 0.15f, 1.45f);
            Box(furniture, "Bathtub", new Vector3(10.8f, 0.3f, 1.2f), new Vector3(1.8f, 0.6f, 0.8f), Color.white, lib);
            Box(furniture, "BathroomDoorPainted", new Vector3(6.92f, DoorHeight / 2, 2.5f), new Vector3(0.02f, DoorHeight, 0.9f), DoorColor * 0.8f, lib, false);
            Place(cat, env, "fire_hydrant", 6.5f, -5.1f, 0f, 0.8f);
            Place(cat, env, "street_lamp_02", -3.6f, -4.9f, 0f, 2.6f);
            Place(cat, env, "planter_box_02", 3.7f, -0.6f, 0f, 0.45f);
            Place(cat, env, "planter_box_02", 0.6f, -0.6f, 0f, 0.45f);

            // assembly point sign
            var a = layout.Node(layout.assembly_node);
            var sign = new GameObject("AssemblySign").transform;
            sign.SetParent(env, false);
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

            // room lights (no shadows: mobile budget)
            AddLight(h.root, new Vector3(9.5f, 2.3f, 7f), new Color(1f, 0.95f, 0.85f), 7f, 0.9f);
            AddLight(h.root, new Vector3(6f, 2.3f, 5f), new Color(1f, 0.95f, 0.85f), 7f, 0.8f);
            AddLight(h.root, new Vector3(2.5f, 2.3f, 7f), new Color(1f, 0.95f, 0.85f), 7f, 0.8f);
            return h;
        }

        static void AddLight(Transform root, Vector3 pos, Color c, float range, float intensity)
        {
            var go = new GameObject("RoomLight");
            go.transform.SetParent(root, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }
    }
}
