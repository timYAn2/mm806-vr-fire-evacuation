// Night-time suburban surroundings of the runtime-built house (pure visuals, no colliders):
// gable roof, porch, house number, mailbox, back landing, driveway with a covered car, side-yard
// clutter, fences, low-poly trees and shrubs, street with sidewalks and lit street lamps, a
// neighbour house, a ring of distant house silhouettes, the assembly-point ground ring and a
// waving neighbour. Outside nodes N07, N10-N14 keep a clear corridor; the west strip x -3.5..-0.5 stays open.
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    /// <summary>Swings an arm pivot +-amplitude degrees about its local Z at `frequency` Hz while `waving` is true.</summary>
    public class Waver : MonoBehaviour
    {
        public bool waving;
        public float amplitude = 35f;
        public float frequency = 1f;
        Transform arm;
        Quaternion rest;
        float phase;
        bool atRest = true;

        public void Init(Transform armPivot)
        {
            arm = armPivot;
            rest = armPivot.localRotation;
        }

        void Update()
        {
            if (arm == null) return;
            if (!waving)
            {
                if (!atRest) { arm.localRotation = rest; atRest = true; phase = 0f; }
                return;
            }
            atRest = false;
            phase += Time.unscaledDeltaTime * frequency * 2f * Mathf.PI;
            if (phase > 2f * Mathf.PI) phase -= 2f * Mathf.PI;
            arm.localRotation = rest * Quaternion.Euler(0f, 0f, amplitude * Mathf.Sin(phase));
        }
    }

    public static class Exterior
    {
        static AssetCatalog cat;
        static readonly Color SidingColor = new Color(0.7f, 0.73f, 0.7f);
        static readonly Color BrickColor = new Color(0.5f, 0.3f, 0.24f);
        static readonly Color LampGlow = new Color(1f, 0.85f, 0.55f);

        static Material M(Color c) { return HouseDetail.M(c); }
        static Material Or(Material m, Color c) { return HouseDetail.Or(m, c); }
        static Material Unlit(Color c) { return HouseDetail.Unlit(c); }
        static Material Concrete() { return Or(cat != null ? cat.concrete : null, new Color(0.62f, 0.62f, 0.6f)); }
        static Material Siding() { return Or(cat != null ? (cat.siding != null ? cat.siding : cat.wallExterior) : null, SidingColor); }
        static Material Bricks() { return Or(cat != null ? cat.wallExterior : null, BrickColor); }
        static Material RoofMat() { return Or(cat != null ? cat.roof : null, new Color(0.2f, 0.19f, 0.19f)); }
        static Material Trim() { return M(HouseDetail.TrimWhite); }

        public static void Build(BuiltHouse h, HouseLayout layout, MaterialLibrary lib, AssetCatalog c, Transform env)
        {
            cat = c;
            float H = layout.wall_height;
            var lights = new GameObject("OutdoorLights").transform;
            lights.SetParent(h.root, false);

            var ground = new Parts();
            var build = new Parts();
            var veg = new Parts();
            var far = new Parts();
            var shadows = new Parts();

            Ground(ground);
            Roof(build, H);
            Porch(h, build, lights);
            Yard(h, build, shadows, env, lights);
            Fences(build);
            Vegetation(veg, env);
            StreetLamps(h, build, lights);
            Neighbours(build, far);
            Assembly(h, build, layout);

            ground.Build(env, "Ground");
            build.Build(env, "ExteriorProps");
            veg.Build(env, "Vegetation");
            far.Build(env, "DistantHouses");
            shadows.Build(env, "ExteriorShadows");
        }

        static Light AddLight(Transform parent, string name, Vector3 pos, Color c, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }

        static void ModelShadow(Parts p, GameObject go, float y)
        {
            Bounds b;
            if (!HouseDetail.WorldBounds(go, out b)) return;
            p.QuadH(new Vector3(b.center.x, y, b.center.z), b.size.x * 1.3f, b.size.z * 1.3f, HouseDetail.ShadowMat());
        }

        // ---------- street, sidewalks, driveway, paths ----------
        static void Ground(Parts p)
        {
            var asphalt = Or(cat != null ? cat.asphalt : null, new Color(0.2f, 0.2f, 0.22f));
            var concrete = Concrete();
            p.Box(new Vector3(5f, -0.009f, -9f), new Vector3(200f, 0.042f, 6f), asphalt, Quaternion.identity, 4f);
            var paint = M(new Color(0.78f, 0.66f, 0.3f));
            for (float x = -95f; x < 105f; x += 4f)
                p.Box(new Vector3(x, 0.0125f, -9f), new Vector3(1.8f, 0.003f, 0.12f), paint);
            // sidewalks (top 0.1) and curbs on both sides of the street
            p.Box(new Vector3(5f, 0.04f, -5.2f), new Vector3(200f, 0.12f, 1.6f), concrete, Quaternion.identity, 1.5f);
            p.Box(new Vector3(5f, 0.05f, -6.06f), new Vector3(200f, 0.13f, 0.12f), M(new Color(0.66f, 0.66f, 0.64f)));
            p.Box(new Vector3(5f, 0.04f, -12.8f), new Vector3(200f, 0.12f, 1.6f), concrete, Quaternion.identity, 1.5f);
            p.Box(new Vector3(5f, 0.05f, -11.94f), new Vector3(200f, 0.13f, 0.12f), M(new Color(0.66f, 0.66f, 0.64f)));
            // driveway on the east side, front walk, back landing (flush, top 0.02) and stepping stones to the west path
            p.Box(new Vector3(14f, 0f, 1.1f), new Vector3(3f, 0.04f, 11f), asphalt, Quaternion.identity, 3f);
            p.Box(new Vector3(2.1f, 0f, -2.71f), new Vector3(1.2f, 0.04f, 3.38f), concrete, Quaternion.identity, 1.2f);
            p.Box(new Vector3(1.2f, 0f, 10.03f), new Vector3(2.2f, 0.04f, 1.83f), concrete, Quaternion.identity, 1.2f);
            var paving = Or(cat != null ? cat.paving : null, new Color(0.6f, 0.58f, 0.54f));
            for (int i = 0; i < 3; i++)
                p.Box(new Vector3(-1.12f + i * 0.47f, 0f, 10.45f), new Vector3(0.4f, 0.04f, 0.5f), paving);
        }

        // ---------- gable roof (ridge along x), fascia, rakes, gable siding, chimney ----------
        static void Roof(Parts p, float H)
        {
            float htop = H + 0.1f;
            GableRoof(p, new Vector3(6f, htop, 4.5f), Quaternion.identity, 12f, 9f, 25f, 0.45f, 0.3f, 0.12f, 0.115f, 0.05f, RoofMat(), Siding(), Trim());
            // siding above the two exterior doors (headers have no veneer of their own)
            p.Box(new Vector3(2.1f, (HouseBuilder.DoorHeight + H + 0.05f) / 2f, -0.095f), new Vector3(1.2f, H + 0.05f - HouseBuilder.DoorHeight, 0.04f), Siding(), Quaternion.identity, 1.5f);
            p.Box(new Vector3(1.2f, (HouseBuilder.DoorHeight + H + 0.05f) / 2f, 9.095f), new Vector3(1.2f, H + 0.05f - HouseBuilder.DoorHeight, 0.04f), Siding(), Quaternion.identity, 1.5f);
            // corner boards
            foreach (var cx in new[] { -0.125f, 12.125f })
                foreach (var cz in new[] { -0.125f, 9.125f })
                    p.Box(new Vector3(cx, (H + 0.05f) / 2f, cz), new Vector3(0.1f, H + 0.05f, 0.1f), Trim());
            // brick chimney through the north slope
            p.Box(new Vector3(9.6f, 3.8f, 6.9f), new Vector3(0.7f, 2.2f, 0.6f), Bricks(), Quaternion.identity, 1f);
            p.Box(new Vector3(9.6f, 4.93f, 6.9f), new Vector3(0.8f, 0.06f, 0.7f), M(new Color(0.25f, 0.25f, 0.26f)));
            p.Cyl(new Vector3(9.6f, 5.05f, 6.9f), Quaternion.identity, 0.09f, 0.09f, 0.18f, 8, M(new Color(0.2f, 0.2f, 0.21f)));
        }

        /// <summary>
        /// Gable roof in a local frame (ridge along local x, slopes toward +-z) placed at c with rotation yaw.
        /// The underside passes through y = 0 at the wall lines z = +-span/2; gable triangles fill the ends,
        /// starting `drop` below that plane and `wallOut` outside the wall line.
        /// </summary>
        internal static void GableRoof(Parts p, Vector3 c, Quaternion yaw, float length, float span, float pitch, float eave, float gableOver,
            float th, float wallOut, float drop, Material roof, Material gable, Material trim)
        {
            float a = pitch * Mathf.Deg2Rad, tn = Mathf.Tan(a), cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            float half = span / 2f, rise = half * tn, L = length + 2f * gableOver;
            float zm = (half + eave) / 2f, ym = (half - zm) * tn;
            float ls = (half + eave) / cs + 0.03f;
            for (int s = -1; s <= 1; s += 2)
            {
                var n = new Vector3(0f, cs, s * sn);
                var r = yaw * Quaternion.Euler(s * pitch, 0f, 0f);
                var ctr = new Vector3(0f, ym, s * zm) + n * (th / 2f);
                p.Box(c + yaw * ctr, new Vector3(L, th, ls), roof, r, 1.5f);
                float ye = -eave * tn;
                p.Box(c + yaw * new Vector3(0f, ye, s * (half + eave + 0.015f)), new Vector3(L + 0.03f, 0.22f, 0.03f), trim, yaw);
                for (int e = -1; e <= 1; e += 2)
                    p.Box(c + yaw * (new Vector3(e * (L / 2f + 0.015f), ym, s * zm) + n * (th / 2f)), new Vector3(0.03f, th + 0.1f, ls), trim, r);
            }
            p.Box(c + yaw * new Vector3(0f, rise + th / cs + 0.01f, 0f), new Vector3(L + 0.04f, 0.06f, 0.26f), M(new Color(0.14f, 0.13f, 0.13f)), yaw);
            float depth = Mathf.Max(wallOut, 0.05f);
            for (int e = -1; e <= 1; e += 2)
                p.Gable(c + yaw * new Vector3(e * (length / 2f + wallOut - depth / 2f), -drop, 0f), yaw, span + 2f * wallOut, rise + drop, depth, gable, 1.5f);
        }

        // ---------- front porch, porch light, house number, mailbox ----------
        static void Porch(BuiltHouse h, Parts p, Transform lights)
        {
            var concrete = Concrete();
            // flush landing (top 0.025): the blocked-door approach marker for N07 -> N05 sits at (2.1, -0.75) at y 0.03,
            // so a raised slab or steps here would bury its disc; a thin border reads as the slab edge
            p.Box(new Vector3(2.1f, 0.0025f, -0.5575f), new Vector3(2.1f, 0.045f, 0.885f), concrete, Quaternion.identity, 1f);
            p.Box(new Vector3(2.1f, 0.003f, -1.0f), new Vector3(2.14f, 0.046f, 0.06f), M(new Color(0.5f, 0.5f, 0.49f)));
            // canopy on two posts
            var trim = Trim();
            p.Box(new Vector3(1.12f, 1.09f, -0.76f), new Vector3(0.1f, 2.08f, 0.1f), trim);
            p.Box(new Vector3(3.08f, 1.09f, -0.76f), new Vector3(0.1f, 2.08f, 0.1f), trim);
            p.Box(new Vector3(1.12f, 0.06f, -0.76f), new Vector3(0.16f, 0.1f, 0.16f), trim);
            p.Box(new Vector3(3.08f, 0.06f, -0.76f), new Vector3(0.16f, 0.1f, 0.16f), trim);
            p.Box(new Vector3(2.1f, 2.18f, -0.76f), new Vector3(2.1f, 0.1f, 0.1f), trim);
            p.Box(new Vector3(2.1f, 2.3f, -0.53f), new Vector3(2.3f, 0.08f, 0.86f), RoofMat(), Quaternion.Euler(-8.2f, 0f, 0f), 1.5f);
            // wall lantern east of the door
            var dark = M(new Color(0.08f, 0.08f, 0.09f));
            p.Box(new Vector3(2.92f, 1.9f, -0.125f), new Vector3(0.1f, 0.2f, 0.02f), dark);
            p.Box(new Vector3(2.92f, 1.97f, -0.17f), new Vector3(0.03f, 0.03f, 0.08f), dark);
            p.Box(new Vector3(2.92f, 2.04f, -0.23f), new Vector3(0.17f, 0.03f, 0.17f), dark);
            p.Box(new Vector3(2.92f, 1.79f, -0.23f), new Vector3(0.14f, 0.03f, 0.14f), dark);
            for (int k = 0; k < 4; k++)
                p.Box(new Vector3(2.92f + (k % 2 == 0 ? -0.06f : 0.06f), 1.915f, -0.23f + (k < 2 ? -0.06f : 0.06f)), new Vector3(0.015f, 0.22f, 0.015f), dark);
            p.Box(new Vector3(2.92f, 1.915f, -0.23f), new Vector3(0.11f, 0.22f, 0.11f), Unlit(LampGlow));
            porchLight = AddLight(lights, "PorchLight", new Vector3(2.92f, 1.85f, -0.5f), new Color(1f, 0.82f, 0.55f), 5f, 1.2f);
            // house number "806" above the door
            p.Box(new Vector3(2.1f, 2.215f, -0.125f), new Vector3(0.36f, 0.17f, 0.02f), M(new Color(0.12f, 0.12f, 0.13f)));
            var brass = M(new Color(0.8f, 0.66f, 0.36f));
            Digit(p, 8, new Vector3(1.99f, 2.215f, -0.137f), brass);
            Digit(p, 0, new Vector3(2.1f, 2.215f, -0.137f), brass);
            Digit(p, 6, new Vector3(2.21f, 2.215f, -0.137f), brass);
            // mailbox on a post by the sidewalk
            var post = M(new Color(0.3f, 0.24f, 0.18f));
            p.Box(new Vector3(3.3f, 0.55f, -4.15f), new Vector3(0.08f, 1.1f, 0.08f), post);
            var box = M(new Color(0.1f, 0.13f, 0.12f));
            p.Box(new Vector3(3.3f, 1.19f, -4.15f), new Vector3(0.2f, 0.18f, 0.46f), box);
            p.Cyl(new Vector3(3.3f, 1.28f, -4.15f), Quaternion.Euler(90f, 0f, 0f), 0.1f, 0.1f, 0.46f, 10, box);
            var red = M(new Color(0.7f, 0.1f, 0.08f));
            p.Box(new Vector3(3.41f, 1.3f, -4.02f), new Vector3(0.01f, 0.16f, 0.03f), red);
            p.Box(new Vector3(3.41f, 1.36f, -3.97f), new Vector3(0.01f, 0.05f, 0.1f), red);
        }

        static Light porchLight;

        /// <summary>Seven-segment digit built from small boxes, facing -z (the street).</summary>
        static void Digit(Parts p, int d, Vector3 c, Material m)
        {
            // segments a b c d e f g
            int[] masks = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
            int mask = masks[d];
            const float wd = 0.075f, hd = 0.13f, t = 0.015f, dz = 0.006f;
            if ((mask & 0x01) != 0) p.Box(c + new Vector3(0, hd / 2f - t / 2f, 0), new Vector3(wd, t, dz), m);
            if ((mask & 0x02) != 0) p.Box(c + new Vector3(wd / 2f - t / 2f, hd / 4f, 0), new Vector3(t, hd / 2f, dz), m);
            if ((mask & 0x04) != 0) p.Box(c + new Vector3(wd / 2f - t / 2f, -hd / 4f, 0), new Vector3(t, hd / 2f, dz), m);
            if ((mask & 0x08) != 0) p.Box(c + new Vector3(0, -hd / 2f + t / 2f, 0), new Vector3(wd, t, dz), m);
            if ((mask & 0x10) != 0) p.Box(c + new Vector3(-wd / 2f + t / 2f, -hd / 4f, 0), new Vector3(t, hd / 2f, dz), m);
            if ((mask & 0x20) != 0) p.Box(c + new Vector3(-wd / 2f + t / 2f, hd / 4f, 0), new Vector3(t, hd / 2f, dz), m);
            if ((mask & 0x40) != 0) p.Box(c, new Vector3(wd, t, dz), m);
        }

        // ---------- back door light, hose, side yard, driveway car, patio ----------
        static Light securityLight;

        static void Yard(BuiltHouse h, Parts p, Parts shadows, Transform env, Transform lights)
        {
            const float back = 9f + 0.115f;   // outer face of the siding on the back wall
            var sec = HouseBuilder.PlaceGo(cat, env, "security_light", 1.2f, 9.2f, 0f, 0.22f, 2.22f);
            if (sec != null) HouseDetail.AgainstWall(sec, Vector3.forward, back, 0.005f);
            else
            {
                var grey = M(new Color(0.22f, 0.22f, 0.23f));
                p.Box(new Vector3(1.2f, 2.33f, back + 0.01f), new Vector3(0.14f, 0.1f, 0.02f), grey);
                p.Box(new Vector3(1.2f, 2.31f, back + 0.06f), new Vector3(0.03f, 0.03f, 0.08f), grey);
                var tilt = Quaternion.Euler(30f, 0f, 0f);
                p.Box(new Vector3(1.2f, 2.28f, back + 0.13f), new Vector3(0.22f, 0.1f, 0.1f), grey, tilt);
                p.Box(new Vector3(1.2f, 2.25f, back + 0.15f), new Vector3(0.19f, 0.02f, 0.07f), Unlit(new Color(1f, 0.95f, 0.85f)), tilt);
            }
            securityLight = AddLight(lights, "BackDoorSecurityLight", new Vector3(1.2f, 2.2f, 9.55f), new Color(0.95f, 0.93f, 0.85f), 3f, 1.4f);   // 3 m: lights pass through walls, keep it outside

            var hose = HouseBuilder.PlaceGo(cat, env, "garden_hose_wall_mounted_01", 4.1f, 9.25f, 0f, 0.5f, 0.35f);
            if (hose != null) HouseDetail.AgainstWall(hose, Vector3.forward, back, 0.005f);
            else
            {
                p.Box(new Vector3(4.1f, 0.62f, back + 0.02f), new Vector3(0.1f, 0.2f, 0.04f), M(new Color(0.3f, 0.3f, 0.32f)));
                p.Cyl(new Vector3(4.1f, 0.6f, back + 0.09f), Quaternion.Euler(90f, 0f, 0f), 0.18f, 0.18f, 0.1f, 12, M(new Color(0.15f, 0.4f, 0.18f)));
            }
            var planter = HouseBuilder.PlaceGo(cat, env, "planter_box_01", 6.2f, 9.45f, 0f, 0.45f);
            if (planter != null) HouseDetail.FitFootprint(planter, 1.0f, 0.45f);

            var patio = HouseBuilder.PlaceGo(cat, env, "outdoor_table_chair_set_01", 7.8f, 11.6f, 20f, 0.95f);
            if (patio != null) { HouseDetail.FitFootprint(patio, 2.2f, 2.2f); ModelShadow(shadows, patio, 0.006f); }
            else
            {
                var wood = M(new Color(0.4f, 0.3f, 0.2f));
                p.Cyl(new Vector3(7.8f, 0.72f, 11.6f), Quaternion.identity, 0.5f, 0.5f, 0.04f, 14, wood);
                p.Cyl(new Vector3(7.8f, 0.36f, 11.6f), Quaternion.identity, 0.04f, 0.04f, 0.72f, 6, wood);
                p.Box(new Vector3(7.1f, 0.22f, 11.6f), new Vector3(0.45f, 0.44f, 0.45f), wood);
                p.Box(new Vector3(8.5f, 0.22f, 11.6f), new Vector3(0.45f, 0.44f, 0.45f), wood);
                shadows.QuadH(new Vector3(7.8f, 0.006f, 11.6f), 2.2f, 1.4f, HouseDetail.ShadowMat());
            }

            // east side: aircon, trash can, covered car on the driveway
            const float east = 12f + 0.115f;
            var ac = HouseBuilder.PlaceGo(cat, env, "exterior_aircon_unit", 12.5f, 7.4f, 90f, 0.75f);
            if (ac != null) { HouseDetail.FitFootprint(ac, 0.55f, 1.0f); HouseDetail.AgainstWall(ac, Vector3.right, east, 0.05f); ModelShadow(shadows, ac, 0.006f); }
            else
            {
                p.Box(new Vector3(12.47f, 0.04f, 7.4f), new Vector3(0.6f, 0.08f, 1.0f), Concrete());
                p.Box(new Vector3(12.43f, 0.43f, 7.4f), new Vector3(0.4f, 0.7f, 0.85f), M(new Color(0.75f, 0.75f, 0.73f)));
                p.Cyl(new Vector3(12.635f, 0.45f, 7.4f), Quaternion.Euler(0f, 0f, 90f), 0.25f, 0.25f, 0.01f, 14, M(new Color(0.15f, 0.15f, 0.16f)));
                shadows.QuadH(new Vector3(12.45f, 0.086f, 7.4f), 0.7f, 1.2f, HouseDetail.ShadowMat());
            }
            var can = HouseBuilder.PlaceGo(cat, env, "metal_trash_can", 12.45f, 8.45f, 0f, 0.9f);
            if (can != null) { HouseDetail.FitFootprint(can, 0.6f, 0.6f); HouseDetail.AgainstWall(can, Vector3.right, east, 0.05f); ModelShadow(shadows, can, 0.006f); }
            else
            {
                p.Cyl(new Vector3(12.45f, 0.42f, 8.45f), Quaternion.identity, 0.24f, 0.27f, 0.84f, 12, M(new Color(0.45f, 0.46f, 0.47f)));
                p.Cyl(new Vector3(12.45f, 0.87f, 8.45f), Quaternion.identity, 0.29f, 0.25f, 0.06f, 12, M(new Color(0.4f, 0.41f, 0.42f)));
                shadows.QuadH(new Vector3(12.45f, 0.006f, 8.45f), 0.75f, 0.75f, HouseDetail.ShadowMat());
            }
            var car = HouseBuilder.PlaceGo(cat, env, "covered_car", 14f, 1.6f, 0f, 1.45f, 0.02f);
            if (car != null) { HouseDetail.FitFootprint(car, 2.1f, 4.8f); ModelShadow(shadows, car, 0.026f); }
            else
            {
                var cover = M(new Color(0.3f, 0.33f, 0.38f));
                p.Box(new Vector3(14f, 0.55f, 1.6f), new Vector3(1.8f, 0.7f, 4.4f), cover);
                p.Box(new Vector3(14f, 1.1f, 1.45f), new Vector3(1.5f, 0.42f, 2.3f), cover);
                p.Box(new Vector3(14f, 0.21f, 1.6f), new Vector3(1.86f, 0.06f, 4.46f), M(new Color(0.24f, 0.26f, 0.3f)));
                shadows.QuadH(new Vector3(14f, 0.026f, 1.6f), 2.4f, 5.0f, HouseDetail.ShadowMat());
            }
        }

        // ---------- fences ----------
        static void Fences(Parts p)
        {
            var wood = M(new Color(0.42f, 0.33f, 0.24f));
            var post = M(new Color(0.34f, 0.26f, 0.19f));
            Fence(p, new Vector3(-4.6f, 0, -1f), new Vector3(-4.6f, 0, 13.5f), wood, post);
            Fence(p, new Vector3(-4.6f, 0, 13.5f), new Vector3(16f, 0, 13.5f), wood, post);
            Fence(p, new Vector3(16f, 0, -3.5f), new Vector3(16f, 0, 13.5f), wood, post);
            Fence(p, new Vector3(12.2f, 0, 8.8f), new Vector3(16f, 0, 8.8f), wood, post);
        }

        static void Fence(Parts p, Vector3 a, Vector3 b, Material wood, Material post)
        {
            float len = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 2.4f));
            var dir = (b - a) / len;
            var rot = Quaternion.LookRotation(dir);
            float seg = len / n;
            for (int i = 0; i <= n; i++)
                p.Box(a + dir * (i * seg) + Vector3.up * 0.8f, new Vector3(0.1f, 1.6f, 0.1f), post);
            for (int i = 0; i < n; i++)
            {
                var c = a + dir * ((i + 0.5f) * seg);
                p.Box(c + Vector3.up * 0.78f, new Vector3(0.025f, 1.4f, seg - 0.1f), wood, rot, 1.2f);
                p.Box(c + Vector3.up * 1.5f, new Vector3(0.07f, 0.03f, seg), post, rot);
            }
        }

        // ---------- trees and shrubs (procedural low-poly; shrub_03 model at the front when available) ----------
        static readonly float[] TreeData =
        {
            9.2f, -2.8f, 5.5f,   10.8f, 11.8f, 6f,   3.0f, 12.3f, 5f,   14.3f, 11.6f, 4.8f,
            -6.2f, 11.0f, 6f,   -6.0f, -2.2f, 4.5f,  -18f, -15.5f, 6f,  -8f, -15.5f, 5.5f,
            2f, -15.5f, 6.5f,   12f, -15.5f, 5.5f,  22f, -15.5f, 6f,   0f, 17.5f, 7f,
            7f, 18.5f, 6.5f,    14f, 17f, 7f,       -10f, 16f, 6.5f,   18f, 11.5f, 5.5f,
        };

        static void Vegetation(Parts p, Transform env)
        {
            for (int i = 0; i < TreeData.Length; i += 3) Tree(p, TreeData[i], TreeData[i + 1], TreeData[i + 2], i / 3);
            float[] front = { 5.2f, 6.9f, 8.4f };
            int models = 0;
            foreach (var x in front)
            {
                var s = models < 3 ? HouseBuilder.PlaceGo(cat, env, "shrub_03", x, -0.6f, x * 40f, 0.8f) : null;
                if (s != null) { HouseDetail.FitFootprint(s, 1.0f, 0.8f); models++; }
                else Shrub(p, x, -0.55f, 0.8f);
            }
            Shrub(p, 11.2f, -0.55f, 0.75f);
            Shrub(p, 7.6f, 9.55f, 0.8f);
            Shrub(p, 11.0f, 9.55f, 0.9f);
            Shrub(p, 15.4f, 7.5f, 1.0f);
        }

        internal static void Tree(Parts p, float x, float z, float h, int variant)
        {
            var trunk = M(new Color(0.24f, 0.18f, 0.12f));
            var leaf = M(variant % 2 == 0 ? new Color(0.13f, 0.24f, 0.11f) : new Color(0.16f, 0.27f, 0.12f));
            var leaf2 = M(new Color(0.1f, 0.2f, 0.09f));
            float k = h / 5f, r = 0.3f * h;
            p.Cyl(new Vector3(x, h * 0.25f, z), Quaternion.identity, 0.11f * k, 0.07f * k, h * 0.5f, 7, trunk, false);
            p.Sphere(new Vector3(x, h * 0.64f, z), new Vector3(r, r * 0.8f, r), 8, 5, leaf);
            p.Sphere(new Vector3(x + r * 0.45f, h * 0.52f, z - r * 0.3f), new Vector3(r * 0.7f, r * 0.55f, r * 0.7f), 8, 5, leaf2);
            p.Sphere(new Vector3(x - r * 0.4f, h * 0.8f, z + r * 0.25f), new Vector3(r * 0.65f, r * 0.55f, r * 0.65f), 8, 5, leaf);
        }

        static void Shrub(Parts p, float x, float z, float h)
        {
            var a = M(new Color(0.12f, 0.23f, 0.1f));
            var b = M(new Color(0.16f, 0.28f, 0.12f));
            p.Sphere(new Vector3(x, h * 0.45f, z), new Vector3(h * 0.55f, h * 0.48f, h * 0.45f), 7, 4, a);
            p.Sphere(new Vector3(x + h * 0.35f, h * 0.35f, z + 0.05f), new Vector3(h * 0.38f, h * 0.36f, h * 0.36f), 7, 4, b);
            p.Sphere(new Vector3(x - h * 0.33f, h * 0.32f, z - 0.03f), new Vector3(h * 0.36f, h * 0.33f, h * 0.34f), 7, 4, b);
        }

        // ---------- street lamps: two lit ones (assembly side and east), unlit glowing heads further away ----------
        static void StreetLamps(BuiltHouse h, Parts p, Transform lights)
        {
            var a = LampPost(p, lights, 0.6f, -5.85f, -1f, true);
            var b = LampPost(p, lights, 11.0f, -5.85f, -1f, true);
            h.streetLights.Add(a);
            h.streetLights.Add(b);
            h.streetLights.Add(porchLight);
            h.streetLights.Add(securityLight);
            foreach (var x in new[] { -60f, -30f, 30f, 60f }) LampPost(p, lights, x, -5.85f, -1f, false);
            foreach (var x in new[] { -45f, -15f, 18f, 45f }) LampPost(p, lights, x, -12.15f, 1f, false);
        }

        static Light LampPost(Parts p, Transform lights, float x, float z, float dirZ, bool lit)
        {
            var pole = M(new Color(0.2f, 0.21f, 0.22f));
            const float baseY = 0.1f;
            p.Cyl(new Vector3(x, baseY + 0.2f, z), Quaternion.identity, 0.12f, 0.1f, 0.4f, 8, pole);
            p.Cyl(new Vector3(x, baseY + 2.4f, z), Quaternion.identity, 0.07f, 0.05f, 4.0f, 8, pole, false);
            float top = baseY + 4.4f;
            p.Box(new Vector3(x, top, z + dirZ * 0.5f), new Vector3(0.06f, 0.06f, 1.0f), pole);
            var hc = new Vector3(x, top - 0.02f, z + dirZ * 1.05f);
            p.Box(hc, new Vector3(0.26f, 0.1f, 0.5f), pole);
            p.Box(hc + Vector3.down * 0.06f, new Vector3(0.2f, 0.02f, 0.42f), Unlit(LampGlow));
            if (!lit) return null;
            return AddLight(lights, "StreetLight", hc + Vector3.down * 0.25f, new Color(0.9f, 0.75f, 0.5f), 12f, 1.6f);
        }

        // ---------- neighbour house to the west, an east neighbour, rows along the street and a distant ring ----------
        static void Neighbours(Parts p, Parts far)
        {
            var bricks = Bricks();
            var warm = Unlit(new Color(1f, 0.78f, 0.45f));
            var warm2 = Unlit(new Color(0.85f, 0.62f, 0.35f));
            var trim = Trim();
            // west neighbour (x -16..-7.5, z -0.5..8.5), gable toward the street, beyond the fence at x -4.6
            p.Box(new Vector3(-11.75f, 1.35f, 4f), new Vector3(8.5f, 2.7f, 9f), bricks, Quaternion.identity, 1.2f);
            GableRoof(p, new Vector3(-11.75f, 2.7f, 4f), Quaternion.Euler(0f, 90f, 0f), 9f, 8.5f, 30f, 0.4f, 0.3f, 0.12f, 0f, 0f, RoofMat(), bricks, trim);
            foreach (var z in new[] { 1.5f, 5.5f })
            {
                p.Box(new Vector3(-7.49f, 1.5f, z), new Vector3(0.02f, 1.15f, 1.25f), trim);
                p.QuadC(new Vector3(-7.475f, 1.5f, z), new Vector3(0, 0, 0.55f), new Vector3(0, 0.5f, 0), Vector3.right, z < 3f ? warm : warm2);
                p.Box(new Vector3(-7.47f, 1.5f, z), new Vector3(0.02f, 1.0f, 0.04f), trim);
            }
            foreach (var x in new[] { -14f, -9.5f })
            {
                p.Box(new Vector3(x, 1.5f, -0.51f), new Vector3(1.2f, 1.15f, 0.02f), trim);
                p.QuadC(new Vector3(x, 1.5f, -0.525f), new Vector3(0.52f, 0, 0), new Vector3(0, 0.5f, 0), Vector3.back, x < -10f ? warm : warm2);
                p.Box(new Vector3(x, 1.5f, -0.53f), new Vector3(0.04f, 1.0f, 0.02f), trim);
            }
            p.Box(new Vector3(-11.75f, 1.0f, -0.515f), new Vector3(1.0f, 2.0f, 0.03f), M(new Color(0.3f, 0.12f, 0.1f)));
            p.Box(new Vector3(-11.0f, 1.9f, -0.56f), new Vector3(0.1f, 0.16f, 0.1f), Unlit(LampGlow));
            p.Box(new Vector3(-11.75f, 0f, -2.6f), new Vector3(1.1f, 0.04f, 4.2f), Concrete(), Quaternion.identity, 1.2f);

            var rnd = new System.Random(806);
            var bodies = new[] { M(new Color(0.17f, 0.16f, 0.15f)), M(new Color(0.2f, 0.18f, 0.16f)), M(new Color(0.15f, 0.16f, 0.18f)) };
            var roof = M(new Color(0.09f, 0.09f, 0.1f));
            var lit = new[] { warm, warm2, Unlit(new Color(0.55f, 0.62f, 0.9f)) };
            // east neighbour (mid-ground, beyond the east fence)
            SimpleHouse(p, new Vector3(23f, 0f, 3.5f), Quaternion.Euler(0f, 180f, 0f), 8f, 8.5f, 2.7f, bodies[1], roof, lit, rnd);
            // rows along both sides of the street, facing it
            foreach (var x in new[] { -30f, -43f, -56f, 36f, 49f, 62f })
            {
                SimpleHouse(far, new Vector3(x + (float)rnd.NextDouble() * 2f, 0f, 3.5f), Quaternion.Euler(0f, 180f, 0f), 8f + (float)rnd.NextDouble() * 2f, 8f, rnd.NextDouble() < 0.3 ? 5.3f : 2.7f, bodies[rnd.Next(3)], roof, lit, rnd);
                Tree(far, x + 6f, 0.5f, 5f + (float)rnd.NextDouble() * 2f, rnd.Next(2));
            }
            foreach (var x in new[] { -24f, -37f, -50f, 28f, 41f, 54f, -11f, 0f, 11f, 22f })
                SimpleHouse(far, new Vector3(x + (float)rnd.NextDouble() * 2f, 0f, -22f), Quaternion.identity, 8f + (float)rnd.NextDouble() * 2f, 8f, rnd.NextDouble() < 0.3 ? 5.3f : 2.7f, bodies[rnd.Next(3)], roof, lit, rnd);
            // ring of silhouettes 38-56 m out behind the house and beyond the far row, so there is no world edge
            var centre = new Vector3(5f, 0f, 3f);
            const int count = 30;
            for (int i = 0; i < count; i++)
            {
                float ang = (i + (float)rnd.NextDouble() * 0.5f) * 360f / count;
                float r = 38f + (float)rnd.NextDouble() * 18f;
                var pos = centre + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * r;
                if (pos.z > -30f && pos.z < 10f) continue;   // the street rows cover this band
                var yaw = Quaternion.Euler(0f, ang + 180f, 0f);  // local +z faces the house
                SimpleHouse(far, pos, yaw, 7f + (float)rnd.NextDouble() * 3f, 7f + (float)rnd.NextDouble() * 2f, rnd.NextDouble() < 0.3 ? 5.3f : 2.7f, bodies[rnd.Next(3)], roof, lit, rnd);
                if (rnd.NextDouble() < 0.6)
                {
                    var tp = pos + yaw * new Vector3(6.5f, 0f, 1f);
                    Tree(far, tp.x, tp.z, 5f + (float)rnd.NextDouble() * 3f, i);
                }
            }
        }

        /// <summary>Box house with a gable roof and a few windows on its local +z face (some lit).</summary>
        static void SimpleHouse(Parts p, Vector3 pos, Quaternion yaw, float w, float d, float wallH, Material body, Material roof, Material[] lit, System.Random rnd)
        {
            p.Box(pos + Vector3.up * (wallH / 2f), new Vector3(w, wallH, d), body, yaw);
            GableRoof(p, pos + Vector3.up * wallH, yaw, w, d, 28f, 0.35f, 0.2f, 0.15f, 0f, 0f, roof, body, roof);
            int n = 2 + rnd.Next(3);
            int floors = wallH > 4f ? 2 : 1;
            for (int f = 0; f < floors; f++)
                for (int k = 0; k < n; k++)
                {
                    if (rnd.NextDouble() > 0.6) continue;
                    float wx = -w / 2f + (k + 0.5f) * w / n;
                    var c = pos + yaw * new Vector3(wx, 1.45f + f * 2.6f, d / 2f + 0.02f);
                    p.QuadC(c, yaw * new Vector3(0.45f, 0, 0), new Vector3(0, 0.5f, 0), yaw * Vector3.forward, lit[rnd.Next(lit.Length)]);
                }
        }

        // ---------- assembly point: painted ring around N14 and the waving neighbour ----------
        static void Assembly(BuiltHouse h, Parts p, HouseLayout layout)
        {
            var a = layout.Node(layout.assembly_node);
            if (a == null) return;
            var c = new Vector3(a.x, 0.03f, a.z);
            var paint = Unlit(new Color(0.95f, 0.85f, 0.25f));
            p.Annulus(c, 0.78f, 0.9f, 40, paint);
            // four short ticks outside the ring
            for (int k = 0; k < 4; k++)
            {
                var dir = Quaternion.Euler(0f, 45f + 90f * k, 0f) * Vector3.forward;
                p.Box(c + dir * 1.02f, new Vector3(0.08f, 0.002f, 0.08f), paint, Quaternion.LookRotation(dir));
            }
            // neighbour on the sidewalk ~2.5 m beyond the sign (sign at N14 + (-0.9, -0.4)), facing the house
            h.neighbour = Person(h.root, new Vector3(a.x - 2.6f, 0.1f, a.z - 2.1f), 45f);
        }

        static Waver Person(Transform parent, Vector3 pos, float yaw)
        {
            var root = new GameObject("WavingNeighbour").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var trousers = M(new Color(0.1f, 0.1f, 0.12f));
            var jacket = M(new Color(0.16f, 0.19f, 0.24f));
            var skin = M(new Color(0.7f, 0.55f, 0.45f));
            var hair = M(new Color(0.12f, 0.09f, 0.07f));
            var shoe = M(new Color(0.06f, 0.06f, 0.06f));
            var b = new Parts();
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(new Vector3(s * 0.1f, 0.44f, 0f), new Vector3(0.14f, 0.8f, 0.16f), trousers);
                b.Box(new Vector3(s * 0.1f, 0.035f, 0.04f), new Vector3(0.13f, 0.07f, 0.26f), shoe);
            }
            b.Box(new Vector3(0f, 0.88f, 0f), new Vector3(0.38f, 0.14f, 0.22f), trousers);
            b.Box(new Vector3(0f, 1.18f, 0f), new Vector3(0.44f, 0.5f, 0.25f), jacket);
            b.Box(new Vector3(0f, 1.42f, 0f), new Vector3(0.4f, 0.08f, 0.23f), jacket);
            b.Cyl(new Vector3(0f, 1.5f, 0f), Quaternion.identity, 0.05f, 0.05f, 0.1f, 6, skin);
            b.Sphere(new Vector3(0f, 1.65f, 0f), new Vector3(0.1f, 0.12f, 0.11f), 8, 6, skin);
            b.Sphere(new Vector3(0f, 1.7f, -0.015f), new Vector3(0.105f, 0.09f, 0.11f), 8, 4, hair);
            b.Box(new Vector3(-0.27f, 1.12f, 0f), new Vector3(0.1f, 0.58f, 0.11f), jacket, Quaternion.Euler(0f, 0f, -4f));
            b.Sphere(new Vector3(-0.29f, 0.8f, 0f), new Vector3(0.045f, 0.05f, 0.045f), 6, 4, skin);
            b.Build(root, "Body");
            var pivot = new GameObject("ArmPivot").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0.24f, 1.4f, 0f);
            pivot.localRotation = Quaternion.Euler(0f, 0f, -20f);
            var arm = new Parts();
            arm.Box(new Vector3(0f, 0.28f, 0f), new Vector3(0.1f, 0.56f, 0.11f), jacket);
            arm.Sphere(new Vector3(0f, 0.61f, 0f), new Vector3(0.045f, 0.055f, 0.045f), 6, 4, skin);
            arm.Build(pivot, "Arm");
            var w = root.gameObject.AddComponent<Waver>();
            w.Init(pivot);
            return w;
        }
    }
}
