// Fire, smoke, alarm and procedurally generated sound. Nothing here decides reachability:
// the blocked edge in the layout does. All audio is synthesised at start-up, so the project
// carries no third-party sound assets.
//
// Smoke follows the instructor's phone-budget advice (2026-11-25): distance fog whose density
// rises as the viewer approaches a smoke zone, plus a few cheap smoke cards, instead of large
// overlapping transparent particles. Alarm sound comes from the smoke detectors (3D sources).
// Hot doors (layout "hot": true) show a glow and wisps of smoke at the gap under the door,
// and have a hiss behind them; opening one releases smoke into the room in front of it.
using System.Collections.Generic;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    public class HazardEffects : MonoBehaviour
    {
        public float smokeScale = 1f;            // performance knob: multiplies smoke card counts
        public Transform viewer;                 // the participant's head (set by EvacuationGame)
        public float maxFogDensity = 0.30f;      // exponential-squared density inside the thickest smoke
        public float fogReach = 1.5f;            // metres outside a smoke zone where fog starts to thicken (fog ignores walls, keep short)
        public float fogRampSeconds = 8f;        // smoke builds up after the alarm
        public bool viewerLow;                   // STAY LOW: the viewer's eyes are below the smoke layer (fog x 0.4)
        public float timeRemaining = -1f;        // seconds left (heartbeat in the last 30 s); < 0 = unknown
        public SceneLighting lighting;           // optional: glow sprites are billboarded by it

        static readonly Color FogColor = new Color(0.30f, 0.30f, 0.31f);

        readonly List<ParticleSystem> systems = new List<ParticleSystem>();
        readonly List<ParticleSystem> preAlarm = new List<ParticleSystem>();
        readonly List<Light> fireLights = new List<Light>();
        readonly List<Light> doorGlows = new List<Light>();
        readonly List<Transform> fireGlows = new List<Transform>();
        readonly List<AudioSource> alarms = new List<AudioSource>();
        readonly List<AudioSource> crackles = new List<AudioSource>();
        readonly List<AudioSource> hisses = new List<AudioSource>();
        readonly List<Rect> smokeRects = new List<Rect>();
        readonly List<float> smokeDensity = new List<float>();
        readonly Dictionary<string, int> doorSmokeIndex = new Dictionary<string, int>();   // hot door -> released-smoke zone index
        readonly Dictionary<string, ParticleSystem> doorPuffs = new Dictionary<string, ParticleSystem>();
        readonly List<bool> zoneActive = new List<bool>();
        Light strobe;
        bool running;

        // v4: smoke layer under the ceiling of every room, descending over time (closer to the fire = faster)
        class SmokeLayer { public string room; public Rect rect; public Transform a, b; public Renderer ra, rb; public float delay, duration, minH, progress, rate = 1f; }
        readonly List<SmokeLayer> layers = new List<SmokeLayer>();
        float ceiling = 2.6f;
        // v4: sound behind closed doors is muffled (occlusion ray from the listener to each source)
        readonly List<AudioSource> occluded = new List<AudioSource>();
        readonly List<AudioLowPassFilter> lowPass = new List<AudioLowPassFilter>();
        readonly List<float> cutoffTarget = new List<float>();
        static readonly RaycastHit[] occlusionHits = new RaycastHit[8];
        float nextOcclusionAt;
        // v4: what a person would hear and feel
        AudioSource body, heart, sirenSrc, fireOneShots;
        AudioClip[] coughClips;
        AudioClip glassClip, thudClip;
        float nextBodyAt, nextFireEventAt;
        readonly List<Light> sirenLights = new List<Light>();
        bool sirenOn;
        float sirenSince;
        readonly System.Random rng = new System.Random(806);
        static readonly Color FogEarly = new Color(0.42f, 0.42f, 0.43f);
        static readonly Color FogLate = new Color(0.20f, 0.185f, 0.17f);
        readonly List<Renderer> gapStrips = new List<Renderer>();
        float volume = 0.8f;
        float runningSince;
        float fogNow;

        public float Volume { get { return volume; } }
        public float FogDensity { get { return fogNow; } }

        public string DebugSummary()
        {
            var parts = new List<string>();
            foreach (var ps in systems) parts.Add(ps.name + "=" + ps.particleCount + (ps.isPlaying ? "" : "(stopped)"));
            parts.Add("fog=" + fogNow.ToString("0.000"));
            return string.Join(", ", parts.ToArray());
        }

        public void Build(HouseLayout layout, MaterialLibrary lib, Transform root)
        {
            var cat = AssetCatalog.Load();
            var smokeMat = MaterialLibrary.WithTexture(lib.particleAlpha, MaterialLibrary.SmokeTexture());
            var fireMat = MaterialLibrary.WithTexture(lib.particleAdditive, cat != null && cat.flameSprite != null ? (Texture)cat.flameSprite : MaterialLibrary.FlameTexture());
            // Unity Labs CC0 flipbooks when downloaded (flames 16x4, wispy smoke 8x8); procedural sprites otherwise
            var flameSheetMat = cat != null && cat.flameSheet != null ? MaterialLibrary.WithTexture(lib.particleAlpha, cat.flameSheet) : null;
            var smokeSheetMat = cat != null && cat.smokeSheet != null ? MaterialLibrary.WithTexture(lib.particleAlpha, cat.smokeSheet) : null;
            ceiling = layout.wall_height;
            var crackleClip = ProceduralAudio.Crackle();
            var hissClip = ProceduralAudio.Hiss();
            var alarmClip = ProceduralAudio.SmokeAlarmT3();

            foreach (var f in layout.fires)
            {
                var pos = new Vector3(f.x, 0.85f, f.z);   // top of the burning sofa
                if (flameSheetMat != null)
                {
                    systems.Add(MakeSheetFlames(root, "FlamesCore", pos + Vector3.up * 0.3f, f.radius * 0.55f, flameSheetMat, 20, 0.7f, 1.05f, new Color(1f, 0.95f, 0.85f, 1f)));
                    systems.Add(MakeSheetFlames(root, "FlamesOuter", pos + Vector3.up * 0.45f, f.radius * 0.95f, flameSheetMat, 12, 0.7f, 1.1f, new Color(1f, 0.8f, 0.6f, 0.7f)));
                    systems.Add(MakeFlames(root, "FlamesBase", pos, f.radius * 0.7f, fireMat, 30, new Color(1f, 0.6f, 0.2f, 0.8f), new Color(0.9f, 0.3f, 0.06f, 0.8f), 0.4f, 0.8f));
                }
                else
                {
                    systems.Add(MakeFlames(root, "FlamesCore", pos, f.radius * 0.6f, fireMat, 80, new Color(1f, 0.9f, 0.45f, 1f), new Color(1f, 0.7f, 0.25f, 1f), 0.5f, 1.0f));
                    systems.Add(MakeFlames(root, "FlamesOuter", pos, f.radius, fireMat, 60, new Color(1f, 0.45f, 0.08f, 0.9f), new Color(0.9f, 0.25f, 0.05f, 0.9f), 0.8f, 1.6f));
                }
                systems.Add(MakeSparks(root, pos + Vector3.up * 0.3f, fireMat));
                systems.Add(MakeSmokeColumn(root, pos + Vector3.up * 0.7f, smokeSheetMat != null ? smokeSheetMat : smokeMat, smokeSheetMat != null));
                var lg = new GameObject("FireLight");
                lg.transform.SetParent(root, false);
                lg.transform.position = pos + Vector3.up * 0.8f;
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.55f, 0.2f);
                l.range = 6f;
                l.intensity = 0f;
                l.shadows = fireLights.Count == 0 ? LightShadows.Soft : LightShadows.None;   // the only real-time shadow in the scene
                l.shadowStrength = 0.75f;
                l.shadowNearPlane = 0.3f;
                l.renderMode = LightRenderMode.ForcePixel;
                fireLights.Add(l);
                var crackle = Source(lg, crackleClip, 1.5f, 14f);
                crackles.Add(crackle);
                Occlude(crackle);
                fireOneShots = Source(lg, null, 1.5f, 16f);
                fireOneShots.loop = false;
                Occlude(fireOneShots);
                var glowMat = MaterialLibrary.WithTexture(lib.particleAdditive, MaterialLibrary.SoftDot());
                if (glowMat.HasProperty("_TintColor")) glowMat.SetColor("_TintColor", new Color(0.7f, 0.35f, 0.1f, 0.5f));
                fireGlows.Add(GlowQuad(lg.transform, glowMat, 1.8f));
            }

            foreach (var s in layout.smoke)
            {
                AddSmokeZone(new Rect(Mathf.Min(s.x1, s.x2), Mathf.Min(s.z1, s.z2), Mathf.Abs(s.x2 - s.x1), Mathf.Abs(s.z2 - s.z1)), s.density, true);
                var card = MakeSmokeCards(root, s, layout.wall_height, smokeSheetMat != null ? smokeSheetMat : smokeMat, smokeSheetMat != null);
                systems.Add(card);
                preAlarm.Add(card);
            }

            // hot doors: glow and wisps at the gap under the door, a hiss behind it, smoke released when opened
            foreach (var d in layout.doors)
            {
                if (!d.hot) continue;
                bool alongX = d.axis == "x";
                var mid = alongX ? new Vector3(d.hinge_x + d.width / 2, 0, d.hinge_z) : new Vector3(d.hinge_x, 0, d.hinge_z + d.width / 2);
                var normal = alongX ? Vector3.forward : Vector3.right;
                var fire = layout.fires.Length > 0 ? new Vector3(layout.fires[0].x, 0, layout.fires[0].z) : mid;
                if (Vector3.Dot(fire - mid, normal) > 0) normal = -normal;   // points away from the fire side
                var cool = mid + normal * 0.25f;

                var gg = new GameObject("DoorGlow_" + d.id);
                gg.transform.SetParent(root, false);
                gg.transform.position = cool + Vector3.up * 0.08f;
                var gl = gg.AddComponent<Light>();
                gl.type = LightType.Point;
                gl.color = new Color(1f, 0.45f, 0.12f);
                gl.range = 1.4f;
                gl.intensity = 0f;
                gl.shadows = LightShadows.None;
                doorGlows.Add(gl);

                var wisps = MakeDoorWisps(root, "DoorWisps_" + d.id, cool + Vector3.up * 0.05f, alongX, d.width, smokeMat);
                systems.Add(wisps);

                var hg = new GameObject("DoorHiss_" + d.id);
                hg.transform.SetParent(root, false);
                hg.transform.position = mid - normal * 0.3f + Vector3.up * 1.0f;
                var hiss = Source(hg, hissClip, 0.6f, 6f);
                hisses.Add(hiss);
                Occlude(hiss);

                // orange light leaking under the door: a thin glowing strip on the floor of the cool side
                var stripMat = MaterialLibrary.WithTexture(lib.particleAdditive, MaterialLibrary.SoftDot());
                if (stripMat.HasProperty("_TintColor")) stripMat.SetColor("_TintColor", new Color(0.85f, 0.35f, 0.08f, 0.8f));
                var strip = MaterialLibrary.CreateQuad();
                strip.name = "DoorGapStrip_" + d.id;
                Destroy(strip.GetComponent<Collider>());
                strip.transform.SetParent(root, false);
                strip.transform.position = mid + normal * 0.2f + Vector3.up * 0.012f;
                strip.transform.rotation = Quaternion.LookRotation(Vector3.down, normal);
                strip.transform.localScale = new Vector3(d.width * 1.1f, 0.7f, 1f);
                var sr = strip.GetComponent<Renderer>();
                sr.sharedMaterial = stripMat;
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sr.enabled = false;
                gapStrips.Add(sr);

                var puff = MakeDoorPuff(root, "DoorPuff_" + d.id, mid + Vector3.up * 1.6f, normal, smokeMat);
                doorPuffs[d.id] = puff;

                // released smoke fills a 3 m x 3 m area on the cool side once the door is opened
                var c = mid + normal * 1.5f;
                doorSmokeIndex[d.id] = AddSmokeZone(new Rect(c.x - 1.5f, c.z - 1.5f, 3f, 3f), 0.75f, false);
            }

            // smoke detectors on the ceiling: alarm sound comes from them
            float ceil = layout.wall_height - 0.04f;
            var detectorSpots = new[] { new Vector3(9.5f, ceil, 7f), new Vector3(6f, ceil, 6f), new Vector3(2.5f, ceil, 6.2f) };
            foreach (var p in detectorSpots)
            {
                var det = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                det.name = "SmokeDetector";
                Destroy(det.GetComponent<Collider>());
                det.transform.SetParent(root, false);
                det.transform.position = p;
                det.transform.localScale = new Vector3(0.14f, 0.02f, 0.14f);
                det.GetComponent<Renderer>().sharedMaterial = lib.lit;
                MaterialLibrary.SetColor(det.GetComponent<Renderer>(), new Color(0.95f, 0.95f, 0.93f));
                var src = Source(det, alarmClip, 2.5f, 25f);
                src.spread = 60f;
                alarms.Add(src);
            }

            // visual alarm cue: a small red pulse at the hallway detector only (not a whole-house tint)
            var sg = new GameObject("AlarmStrobe");
            sg.transform.SetParent(root, false);
            sg.transform.position = detectorSpots[1] + Vector3.down * 0.15f;
            strobe = sg.AddComponent<Light>();
            strobe.type = LightType.Point;
            strobe.color = new Color(1f, 0.15f, 0.1f);
            strobe.range = 2.5f;
            strobe.intensity = 0f;
            strobe.shadows = LightShadows.None;

            // smoke layers: one per room (two sheets on High), parked under the ceiling until the alarm
            var layerMat = new Material(lib.transparent) { name = "MM806_SmokeLayer", mainTexture = TileableSmoke() };
            Vector3 fire0 = layout.fires.Length > 0 ? new Vector3(layout.fires[0].x, 0, layout.fires[0].z) : Vector3.zero;
            foreach (var room in layout.rooms)
            {
                var rect = new Rect(room.x1 + 0.08f, room.z1 + 0.08f, room.x2 - room.x1 - 0.16f, room.z2 - room.z1 - 0.16f);   // inset: no hard line through the walls
                float dist = Vector2.Distance(rect.center, new Vector2(fire0.x, fire0.z));
                bool fireRoom = rect.Contains(new Vector2(fire0.x, fire0.z));
                var L = new SmokeLayer
                {
                    room = room.name, rect = rect,
                    delay = fireRoom ? 0f : 3f + dist * 2.5f,
                    duration = fireRoom ? 40f : 45f + dist * 5f,
                    minH = fireRoom ? 1.15f : Mathf.Lerp(1.45f, 1.8f, Mathf.Clamp01(dist / 9f)),
                };
                L.a = LayerSheet(root, "SmokeLayer_" + room.name, rect, layerMat, new Color(0.15f, 0.145f, 0.14f, 0.8f), 0f, out L.ra);
                L.b = LayerSheet(root, "SmokeLayer2_" + room.name, rect, layerMat, new Color(0.2f, 0.19f, 0.18f, 0.6f), 0.37f, out L.rb);
                layers.Add(L);
            }

            // the body: coughing and laboured breathing in smoke, a heartbeat in the last 30 s (2D, on the listener)
            coughClips = new[] { ProceduralAudio.Cough(1), ProceduralAudio.Cough(2), ProceduralAudio.Wheeze() };
            glassClip = ProceduralAudio.GlassBreak();
            thudClip = ProceduralAudio.Thud();
            var bodyGo = new GameObject("BodyAudio");
            bodyGo.transform.SetParent(root, false);
            body = bodyGo.AddComponent<AudioSource>();
            body.spatialBlend = 0f; body.playOnAwake = false; body.loop = false;
            heart = bodyGo.AddComponent<AudioSource>();
            heart.clip = ProceduralAudio.Heartbeat();
            heart.spatialBlend = 0f; heart.playOnAwake = false; heart.loop = true; heart.volume = 0f;

            // arrival: a fire engine approaching down the street, red and blue lights far away
            var sirenGo = new GameObject("Siren");
            sirenGo.transform.SetParent(root, false);
            sirenGo.transform.position = new Vector3(40f, 1.5f, -9f);
            sirenSrc = sirenGo.AddComponent<AudioSource>();
            sirenSrc.clip = ProceduralAudio.Siren();
            sirenSrc.loop = true; sirenSrc.spatialBlend = 0.6f; sirenSrc.playOnAwake = false; sirenSrc.dopplerLevel = 0f;
            sirenSrc.minDistance = 10f; sirenSrc.maxDistance = 80f; sirenSrc.rolloffMode = AudioRolloffMode.Linear;
            for (int i = 0; i < 2; i++)
            {
                var lgo = new GameObject(i == 0 ? "SirenRed" : "SirenBlue");
                lgo.transform.SetParent(sirenGo.transform, false);
                lgo.transform.localPosition = new Vector3(0, 1.2f, i == 0 ? -0.6f : 0.6f);
                var sl = lgo.AddComponent<Light>();
                sl.type = LightType.Point; sl.range = 14f; sl.intensity = 0f; sl.shadows = LightShadows.None;
                sl.color = i == 0 ? new Color(1f, 0.1f, 0.08f) : new Color(0.15f, 0.3f, 1f);
                sirenLights.Add(sl);
            }

            RenderSettings.fog = true;                                   // always on, so fog shader variants are loaded up front
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogDensity = 0f;
            SetVolume(volume);
            StopAll();
        }

        int AddSmokeZone(Rect r, float density, bool active)
        {
            smokeRects.Add(r);
            smokeDensity.Add(density);
            zoneActive.Add(active);
            return smokeRects.Count - 1;
        }

        AudioSource Source(GameObject go, AudioClip clip, float minD, float maxD)
        {
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.spatialBlend = 1f;
            src.minDistance = minD;
            src.maxDistance = maxD;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.dopplerLevel = 0f;
            src.playOnAwake = false;
            return src;
        }

        void Occlude(AudioSource src)
        {
            var lp = src.gameObject.GetComponent<AudioLowPassFilter>();
            if (lp == null) lp = src.gameObject.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 22000f;
            lp.lowpassResonanceQ = 1f;
            occluded.Add(src);
            lowPass.Add(lp);
            cutoffTarget.Add(22000f);
        }

        Transform GlowQuad(Transform parent, Material m, float size)
        {
            var q = MaterialLibrary.CreateQuad();
            q.name = "Glow";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            q.SetActive(false);
            return q.transform;
        }


        /// <summary>A horizontal, double-sided smoke sheet the size of a room; UVs tile once per 2 m.</summary>
        Transform LayerSheet(Transform root, string name, Rect rect, Material mat, Color c, float uvOffset, out Renderer rend)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(rect.center.x, ceiling - 0.05f, rect.center.y);
            var mf = go.AddComponent<MeshFilter>();
            var m = new Mesh { name = name };
            float hx = rect.width / 2f, hz = rect.height / 2f, u = rect.width / 2f, v = rect.height / 2f;
            m.vertices = new[] { new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz) };
            m.uv = new[] { new Vector2(uvOffset, uvOffset), new Vector2(u + uvOffset, uvOffset), new Vector2(u + uvOffset, v + uvOffset), new Vector2(uvOffset, v + uvOffset) };
            m.colors = new[] { c, c, c, c };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            mf.sharedMesh = m;
            rend = go.AddComponent<MeshRenderer>();
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            rend.enabled = false;
            return go.transform;
        }

        static Texture2D tileSmoke;

        /// <summary>Seamlessly tiling smoke texture (periodic value noise, 4 octaves).</summary>
        static Texture2D TileableSmoke()
        {
            if (tileSmoke != null) return tileSmoke;
            const int n = 128;
            tileSmoke = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "MM806_SmokeLayer", wrapMode = TextureWrapMode.Repeat };
            var lattice = new float[16 * 16];
            var r = new System.Random(2606);
            for (int i = 0; i < lattice.Length; i++) lattice[i] = (float)r.NextDouble();
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float v = 0f, amp = 0.5f;
                    for (int o = 0, cells = 2; o < 4; o++, cells *= 2)
                    {
                        float fx = (float)x / n * cells, fy = (float)y / n * cells;
                        int x0 = (int)fx, y0 = (int)fy;
                        float tx = fx - x0, ty = fy - y0;
                        tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
                        float a = lattice[(y0 % cells) * 16 + (x0 % cells)], b = lattice[(y0 % cells) * 16 + ((x0 + 1) % cells)];
                        float c = lattice[((y0 + 1) % cells) * 16 + (x0 % cells)], d = lattice[((y0 + 1) % cells) * 16 + ((x0 + 1) % cells)];
                        v += amp * Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
                        amp *= 0.5f;
                    }
                    float alpha = Mathf.Clamp01(0.35f + (v - 0.45f) * 1.6f);
                    byte g = (byte)(200 + 55 * v);
                    px[y * n + x] = new Color32(g, g, g, (byte)(alpha * 255));
                }
            tileSmoke.SetPixels32(px);
            tileSmoke.Apply(true);
            return tileSmoke;
        }

        static ParticleSystem NewSystem(Transform root, string name, Vector3 pos, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.prewarm = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            return ps;
        }

        ParticleSystem MakeFlames(Transform root, string name, Vector3 pos, float radius, Material mat, int max, Color a, Color b, float minSize, float maxSize)
        {
            var ps = NewSystem(root, name, pos, mat);
            var main = ps.main;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.maxParticles = max;
            main.gravityModifier = -0.15f;
            var em = ps.emission;
            em.rateOverTime = max * 0.9f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 8f;
            sh.radius = radius;
            sh.rotation = new Vector3(-90f, 0, 0);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.3f, 0.1f), 1f) },
                      new[] { new GradientAlphaKey(0.0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.4f));
            return ps;
        }

        /// <summary>Flames from the 16x4 flipbook: few, large, upright particles; the motion is in the sheet.</summary>
        ParticleSystem MakeSheetFlames(Transform root, string name, Vector3 pos, float radius, Material mat, int max, float minSize, float maxSize, Color tint)
        {
            var ps = NewSystem(root, name, pos, mat);
            var main = ps.main;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            main.startColor = tint;
            main.maxParticles = max;
            main.gravityModifier = -0.04f;
            var em = ps.emission;
            em.rateOverTime = max / 1.2f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(radius * 2f, 0.05f, radius * 1.2f);
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.numTilesX = 16;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            tsa.cycleCount = 1;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            return ps;
        }

        static void SheetAnimation(ParticleSystem ps, int tiles)
        {
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.numTilesX = tiles;
            tsa.numTilesY = tiles;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            tsa.cycleCount = 1;
        }

        ParticleSystem MakeSparks(Transform root, Vector3 pos, Material mat)
        {
            var ps = NewSystem(root, "Embers", pos, mat);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.7f, 0.3f), new Color(1f, 0.9f, 0.5f));
            main.maxParticles = 30;
            main.gravityModifier = -0.05f;
            var em = ps.emission;
            em.rateOverTime = 16f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 25f;
            sh.radius = 0.5f;
            sh.rotation = new Vector3(-90f, 0, 0);
            return ps;
        }

        ParticleSystem MakeSmokeColumn(Transform root, Vector3 pos, Material mat, bool sheet)
        {
            var ps = NewSystem(root, "SmokeColumn", pos, mat);
            if (sheet) SheetAnimation(ps, 8);
            var main = ps.main;
            main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(sheet ? new Color(0.16f, 0.15f, 0.14f, 0.85f) : new Color(0.10f, 0.10f, 0.10f, 0.6f));
            main.maxParticles = Mathf.RoundToInt(24 * smokeScale);
            var em = ps.emission;
            em.rateOverTime = 7f * smokeScale;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 18f;
            sh.radius = 0.3f;
            sh.rotation = new Vector3(-90f, 0, 0);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            return ps;
        }

        /// <summary>A handful of large, slow, low-alpha cards under the ceiling of a smoke zone (cheap: few, non-overlapping).</summary>
        ParticleSystem MakeSmokeCards(Transform root, LayoutSmoke s, float height, Material mat, bool sheet)
        {
            var center = new Vector3((s.x1 + s.x2) / 2, height * 0.72f, (s.z1 + s.z2) / 2);
            var ps = NewSystem(root, "SmokeCards", center, mat);
            if (sheet) SheetAnimation(ps, 8);
            var main = ps.main;
            main.duration = 8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 10f);
            main.startSpeed = 0.04f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.8f, 2.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.16f, 0.16f, 0.16f, 0.35f * Mathf.Clamp01(s.density + 0.2f)));
            float area = Mathf.Abs((s.x2 - s.x1) * (s.z2 - s.z1));
            main.maxParticles = Mathf.Max(2, Mathf.RoundToInt(Mathf.Clamp(area / 4f * s.density, 2, 6) * smokeScale));
            var em = ps.emission;
            em.rateOverTime = main.maxParticles / 8f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(Mathf.Abs(s.x2 - s.x1) * 0.8f, height * 0.15f, Mathf.Abs(s.z2 - s.z1) * 0.8f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
            return ps;
        }

        ParticleSystem MakeDoorWisps(Transform root, string name, Vector3 pos, bool alongX, float width, Material mat)
        {
            var ps = NewSystem(root, name, pos, mat);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.2f, 0.2f, 0.2f, 0.45f));
            main.maxParticles = 10;
            main.gravityModifier = -0.04f;
            var em = ps.emission;
            em.rateOverTime = 4f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = alongX ? new Vector3(width * 0.8f, 0.02f, 0.05f) : new Vector3(0.05f, 0.02f, width * 0.8f);
            return ps;
        }

        ParticleSystem MakeDoorPuff(Transform root, string name, Vector3 pos, Vector3 dir, Material mat)
        {
            var ps = NewSystem(root, name, pos, mat);
            var main = ps.main;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.12f, 0.12f, 0.12f, 0.55f));
            main.maxParticles = 12;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 30f;
            sh.radius = 0.3f;
            ps.transform.rotation = Quaternion.LookRotation(dir);
            return ps;
        }

        /// <summary>Starts the slow smoke build-up a moment before the alarm so nothing is simulated in one frame.</summary>
        public void PrepareAlarm()
        {
            foreach (var ps in preAlarm) if (!ps.isPlaying) ps.Play(true);
        }

        bool sessionOver;

        public void StartAlarm()
        {
            sessionOver = false;
            running = true;
            runningSince = Time.unscaledTime;
            foreach (var ps in systems) if (!ps.isPlaying) ps.Play(true);
            foreach (var c in crackles) c.Play();
            foreach (var h in hisses) h.Play();
            foreach (var a in alarms) { a.volume = volume; a.Play(); }
            foreach (var g in fireGlows) g.gameObject.SetActive(Quality.High);
            foreach (var g in gapStrips) g.enabled = true;
            foreach (var L in layers) { L.progress = 0f; L.rate = 1f; L.ra.enabled = true; L.rb.enabled = Quality.High; }
            nextBodyAt = Time.unscaledTime + 6f;
            nextFireEventAt = Time.unscaledTime + 5f;
            if (lighting != null) foreach (var g in fireGlows) lighting.Track(g);
        }

        /// <summary>
        /// The participant closed a door behind them: in a real fire this slows the smoke that follows you.
        /// The smoke layer of the room they are now in descends at half speed from here on. Never scored.
        /// </summary>
        public void DoorClosedBehind(Vector3 viewerFloorPos)
        {
            foreach (var L in layers)
                if (L.rect.Contains(new Vector2(viewerFloorPos.x, viewerFloorPos.z))) L.rate = 0.5f;
        }

        /// <summary>Smoke-layer height (m) above a floor position, or the ceiling height outside the house.</summary>
        public float LayerHeightAt(Vector3 p)
        {
            foreach (var L in layers)
                if (L.rect.Contains(new Vector2(p.x, p.z))) return LayerHeight(L);
            return ceiling;
        }

        float LayerHeight(SmokeLayer L)
        {
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(L.progress));
            return Mathf.Lerp(ceiling - 0.08f, L.minH, k);
        }

        /// <summary>The participant reached the assembly point: sirens approach, red and blue lights down the street.</summary>
        public void Arrived()
        {
            sirenOn = true;
            sirenSince = Time.unscaledTime;
            sirenSrc.volume = 0f;
            sirenSrc.pitch = 0.92f;
            sirenSrc.Play();
            heart.Stop();
        }

        /// <summary>Called when a door opens or closes; a hot door releases smoke toward the viewer's side.</summary>
        public void DoorChanged(string doorId, bool open)
        {
            int idx;
            if (!doorSmokeIndex.TryGetValue(doorId, out idx)) return;
            if (open && running)
            {
                zoneActive[idx] = true;
                ParticleSystem puff;
                if (doorPuffs.TryGetValue(doorId, out puff)) { puff.Clear(true); puff.Play(true); }
            }
        }

        public void StopAll()
        {
            running = false;
            foreach (var ps in systems) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (var ps in doorPuffs.Values) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (var c in crackles) c.Stop();
            foreach (var h in hisses) h.Stop();
            foreach (var a in alarms) a.Stop();
            foreach (var l in fireLights) l.intensity = 0f;
            foreach (var l in doorGlows) l.intensity = 0f;
            if (strobe != null) strobe.intensity = 0f;
            foreach (var g in fireGlows) g.gameObject.SetActive(false);
            foreach (var g in gapStrips) g.enabled = false;
            foreach (var L in layers)
            {
                L.progress = 0f; L.rate = 1f;
                L.ra.enabled = L.rb.enabled = false;
                L.a.position = new Vector3(L.a.position.x, ceiling - 0.05f, L.a.position.z);
                L.b.position = new Vector3(L.b.position.x, ceiling - 0.05f, L.b.position.z);
            }
            if (body != null) body.Stop();
            if (heart != null) { heart.Stop(); heart.volume = 0f; }
            if (sirenSrc != null) sirenSrc.Stop();
            sirenOn = false;
            foreach (var sl in sirenLights) sl.intensity = 0f;
            timeRemaining = -1f;
            viewerLow = false;
            RenderSettings.fogColor = FogEarly;
            for (int i = 0; i < zoneActive.Count; i++) zoneActive[i] = i < smokeRects.Count && !doorSmokeIndex.ContainsValue(i);
            fogNow = 0f;
            RenderSettings.fogDensity = 0f;
        }

        /// <summary>Alarm keeps sounding at a lower level after the session ends so the end screen is readable.</summary>
        public void Quieten()
        {
            sessionOver = true;
            timeRemaining = -1f;
            foreach (var a in alarms) a.volume = volume * 0.25f;
            foreach (var c in crackles) c.volume = volume * 0.3f;
            if (heart != null) heart.Stop();
            if (body != null) body.Stop();
        }

        public void SetVolume(float v)
        {
            volume = Mathf.Clamp01(v);
            foreach (var a in alarms) a.volume = volume;
            foreach (var c in crackles) c.volume = volume;
            foreach (var h in hisses) h.volume = volume * 0.7f;
        }

        /// <summary>Renders every effect once at start-up (lights on, particles emitting) so shaders are ready before the alarm.</summary>
        public void SetWarmupVisible(bool on)
        {
            foreach (var ps in systems)
            {
                if (on) { ps.Play(true); ps.Simulate(0.3f, true, false); }
                else ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            foreach (var l in fireLights) l.intensity = on ? 0.2f : 0f;
            foreach (var l in doorGlows) l.intensity = on ? 0.2f : 0f;
            foreach (var g in fireGlows) g.gameObject.SetActive(on);
            foreach (var g in gapStrips) g.enabled = on;
            foreach (var L in layers) { L.ra.enabled = on; L.rb.enabled = on; }
            foreach (var sl in sirenLights) sl.intensity = on ? 0.2f : 0f;
            if (strobe != null) strobe.intensity = on ? 0.2f : 0f;
        }

        /// <summary>Fog density the viewer would see at a position (used per frame and by screenshots/tests).</summary>
        public float FogAt(Vector3 p)
        {
            float best = 0f;
            for (int i = 0; i < smokeRects.Count; i++)
            {
                if (!zoneActive[i]) continue;
                var r = smokeRects[i];
                float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax);
                float dz = Mathf.Max(r.yMin - p.z, 0f, p.z - r.yMax);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float k = 1f - Mathf.SmoothStep(0f, 1f, d / fogReach);
                best = Mathf.Max(best, smokeDensity[i] * k);
            }
            return best * maxFogDensity;
        }

        void Update()
        {
            if (sirenOn) UpdateSiren();
            if (!running) return;
            float t = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            float since = t - runningSince;
            // fire light: Perlin flicker at ~1.5-3 Hz, +-25 %, colour breathing between deep and bright orange
            float n1 = Mathf.PerlinNoise(t * 2.3f, 0.3f), n2 = Mathf.PerlinNoise(t * 4.1f, 5.7f);
            float flick = 1f + 0.25f * ((n1 * 0.7f + n2 * 0.3f) * 2f - 1f);
            for (int i = 0; i < fireLights.Count; i++)
            {
                fireLights[i].intensity = 2.6f * flick;
                fireLights[i].color = Color.Lerp(new Color(1f, 0.46f, 0.16f), new Color(1f, 0.64f, 0.3f), n2);
                fireLights[i].shadows = i == 0 && Quality.High ? LightShadows.Soft : LightShadows.None;
            }
            for (int i = 0; i < doorGlows.Count; i++) doorGlows[i].intensity = 0.9f + 0.4f * Mathf.PerlinNoise(t * 2.5f, i + 1.7f);
            // 1 Hz soft pulse at the detector: visual alarm cue well below photosensitivity limits (< 3 flashes/s)
            if (strobe != null) strobe.intensity = Mathf.Repeat(t, 1f) < 0.25f ? 0.8f : 0f;

            // smoke layers descend; closing a door behind you halves the rate of the room you are in
            for (int i = 0; i < layers.Count; i++)
            {
                var L = layers[i];
                if (since < L.delay) continue;
                L.progress += dt / L.duration * L.rate;
                float h = LayerHeight(L);
                var pa = L.a.position; pa.y = h; L.a.position = pa;
                var pb = L.b.position; pb.y = Mathf.Min(h + 0.22f, ceiling - 0.03f); L.b.position = pb;
            }
            // the smoke darkens and warms as the fire grows
            RenderSettings.fogColor = Color.Lerp(FogEarly, FogLate, Mathf.Clamp01(since / 90f));

            if (viewer != null)
            {
                float ramp = Mathf.Clamp01(since / fogRampSeconds);
                // eyes inside the descended smoke layer see less; staying low (below it) sees much more
                float layerH = LayerHeightAt(viewer.position);
                float inLayer = viewer.position.y > layerH - 0.1f ? 1.25f : 1f;
                float target = FogAt(viewer.position) * ramp * (viewerLow ? 0.4f : inLayer);
                fogNow = Mathf.MoveTowards(fogNow, target, dt * 0.12f);
                RenderSettings.fogDensity = fogNow;

                if (t >= nextOcclusionAt) UpdateOcclusion();
                for (int i = 0; i < lowPass.Count; i++)
                    lowPass[i].cutoffFrequency = Mathf.Lerp(lowPass[i].cutoffFrequency, cutoffTarget[i], 1f - Mathf.Exp(-dt * 6f));

                // body: a cough or a wheeze every 4-8 s in noticeable smoke (less when staying low)
                if (!sessionOver && fogNow > 0.05f && t >= nextBodyAt)
                {
                    body.PlayOneShot(coughClips[rng.Next(coughClips.Length)], volume * (viewerLow ? 0.35f : 0.6f));
                    nextBodyAt = t + 4f + (float)rng.NextDouble() * 4f;
                }
            }
            // heartbeat swells in the last 30 s
            if (!sessionOver && timeRemaining >= 0f && timeRemaining < 30f)
            {
                if (!heart.isPlaying) heart.Play();
                heart.volume = volume * 0.7f * Mathf.Clamp01((30f - timeRemaining) / 20f + 0.2f);
                heart.pitch = 1f + 0.25f * Mathf.Clamp01((30f - timeRemaining) / 30f);
            }
            else if (heart.isPlaying) heart.Stop();
            // the fire: now and then a window cracks or something falls
            if (fireOneShots != null && t >= nextFireEventAt)
            {
                fireOneShots.PlayOneShot(rng.NextDouble() < 0.5 ? glassClip : thudClip, volume * 0.9f);
                nextFireEventAt = t + 6f + (float)rng.NextDouble() * 8f;
            }
        }

        /// <summary>Counts walls and closed doors between the listener and each fire sound; each one muffles it.</summary>
        void UpdateOcclusion()
        {
            nextOcclusionAt = Time.unscaledTime + 0.15f;
            var from = viewer.position;
            for (int i = 0; i < occluded.Count; i++)
            {
                var to = occluded[i].transform.position;
                var d = to - from;
                float len = d.magnitude;
                if (len < 0.01f) { cutoffTarget[i] = 22000f; continue; }
                int n = Physics.RaycastNonAlloc(from, d / len, occlusionHits, len, ~0, QueryTriggerInteraction.Ignore);
                cutoffTarget[i] = n == 0 ? 22000f : n == 1 ? 2200f : 800f;
            }
        }

        void UpdateSiren()
        {
            float k = Time.unscaledTime - sirenSince;
            // approaching engine: louder and slightly higher pitched over ~12 s (a Doppler-like rise)
            sirenSrc.volume = volume * 0.55f * Mathf.Clamp01(k / 8f);
            sirenSrc.pitch = Mathf.Lerp(0.92f, 1.04f, Mathf.Clamp01(k / 12f));
            var sp = sirenSrc.transform.position;
            sp.x = Mathf.Lerp(40f, 22f, Mathf.Clamp01(k / 14f));
            sirenSrc.transform.position = sp;
            // red and blue alternate at 1.5 Hz (below the 3 Hz limit), small and far away
            bool red = Mathf.Repeat(k * 1.5f, 1f) < 0.5f;
            if (sirenLights.Count == 2)
            {
                float a = Mathf.Clamp01(k / 3f) * 3f;
                sirenLights[0].intensity = red ? a : 0f;
                sirenLights[1].intensity = red ? 0f : a;
            }
        }
    }

    public static class ProceduralAudio
    {
        const int Rate = 44100;

        /// <summary>Temporal-3 smoke alarm pattern: three 0.5 s beeps with 0.5 s gaps, then 1.5 s silence.</summary>
        public static AudioClip SmokeAlarmT3()
        {
            int n = Rate * 4;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                bool on = t < 2.5f && Mathf.Repeat(t, 1f) < 0.5f;
                if (!on) continue;
                float env = Mathf.Clamp01(Mathf.Min(Mathf.Repeat(t, 1f), 0.5f - Mathf.Repeat(t, 1f)) * 200f);
                data[i] = 0.6f * env * Mathf.Sin(2f * Mathf.PI * 3100f * t);
            }
            var clip = AudioClip.Create("SmokeAlarmT3", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip Crackle()
        {
            int n = Rate * 3;
            var data = new float[n];
            var rng = new System.Random(806);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float white = (float)(rng.NextDouble() * 2 - 1);
                low = low * 0.97f + white * 0.03f;                 // rumble
                float pop = rng.NextDouble() < 0.0008 ? (float)(rng.NextDouble() * 0.9) : 0f;
                data[i] = Mathf.Clamp(low * 2.5f + pop + white * 0.04f, -1f, 1f);
            }
            for (int i = 1; i < n; i++) if (data[i] == 0f && data[i - 1] > 0.1f) data[i] = data[i - 1] * 0.6f;
            var clip = AudioClip.Create("FireCrackle", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Soft broadband hiss with a slow swell: air and smoke pushing through a door gap.</summary>
        public static AudioClip Hiss()
        {
            int n = Rate * 2;
            var data = new float[n];
            var rng = new System.Random(4806);
            float hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float white = (float)(rng.NextDouble() * 2 - 1);
                hp = 0.9f * (hp + white - prev);                    // simple high-pass
                prev = white;
                float swell = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 0.5f * i / Rate);
                data[i] = 0.18f * hp * swell;
            }
            var clip = AudioClip.Create("DoorHiss", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
        static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A short dry cough: two noisy bursts through a resonant band around 500-700 Hz.</summary>
        public static AudioClip Cough(int variant)
        {
            int n = (int)(Rate * 0.75f);
            var d = new float[n];
            var r = new System.Random(77 + variant);
            float f = variant == 1 ? 520f : 650f;
            float y1 = 0, y2 = 0;
            float w = 2f * Mathf.PI * f / Rate, q = 0.92f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Burst(t, 0.0f, 0.22f) + 0.7f * Burst(t, 0.3f, 0.18f);
                float x = (float)(r.NextDouble() * 2 - 1) * env;
                float y = x + 2f * q * Mathf.Cos(w) * y1 - q * q * y2;   // two-pole resonator
                y2 = y1; y1 = y;
                d[i] = Mathf.Clamp(0.12f * y + 0.15f * x, -1f, 1f);
            }
            return Make("Cough" + variant, d);
        }

        static float Burst(float t, float start, float len)
        {
            float k = t - start;
            if (k < 0f || k > len) return 0f;
            return Mathf.Min(1f, k * 120f) * Mathf.Exp(-k * 9f);
        }

        /// <summary>Laboured breathing: a slow in-out of soft filtered noise.</summary>
        public static AudioClip Wheeze()
        {
            int n = (int)(Rate * 1.6f);
            var d = new float[n];
            var r = new System.Random(91);
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.7f)) * (t < 0.7f ? 1f : 0f) + 0.8f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - 0.8f) / 0.7f)) * (t > 0.8f ? 1f : 0f);
                lp = lp * 0.8f + (float)(r.NextDouble() * 2 - 1) * 0.2f;
                d[i] = 0.35f * lp * env + 0.02f * Mathf.Sin(2f * Mathf.PI * 900f * t) * env;
            }
            return Make("Wheeze", d);
        }

        /// <summary>Lub-dub at ~100 bpm (loops; the pitch is raised as time runs out).</summary>
        public static AudioClip Heartbeat()
        {
            int n = (int)(Rate * 0.6f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float a = Thump(t, 0f, 55f) + 0.7f * Thump(t, 0.17f, 48f);
                d[i] = 0.8f * a;
            }
            return Make("Heartbeat", d);
        }

        static float Thump(float t, float start, float f)
        {
            float k = t - start;
            if (k < 0f) return 0f;
            return Mathf.Sin(2f * Mathf.PI * f * k) * Mathf.Exp(-k * 28f) * Mathf.Min(1f, k * 400f);
        }

        /// <summary>A window cracking in the heat: a sharp bright burst with ringing high partials.</summary>
        public static AudioClip GlassBreak()
        {
            int n = (int)(Rate * 0.6f);
            var d = new float[n];
            var r = new System.Random(5);
            float hp = 0, prev = 0;
            float[] partials = { 3100f, 4270f, 5630f, 7020f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float white = (float)(r.NextDouble() * 2 - 1);
                hp = 0.85f * (hp + white - prev); prev = white;
                float ring = 0;
                for (int p = 0; p < partials.Length; p++) ring += Mathf.Sin(2f * Mathf.PI * partials[p] * t) * Mathf.Exp(-t * (8f + p * 3f));
                float tinkle = r.NextDouble() < 0.002 * Mathf.Exp(-t * 4f) ? 0.6f : 0f;
                d[i] = Mathf.Clamp(0.5f * hp * Mathf.Exp(-t * 18f) + 0.08f * ring + tinkle, -1f, 1f);
            }
            for (int i = 1; i < n; i++) if (d[i] == 0f) d[i] = d[i - 1] * 0.5f;
            return Make("GlassBreak", d);
        }

        /// <summary>Something heavy falling in the burning room: a low thud with a rumble.</summary>
        public static AudioClip Thud()
        {
            int n = (int)(Rate * 0.8f);
            var d = new float[n];
            var r = new System.Random(9);
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp = lp * 0.97f + (float)(r.NextDouble() * 2 - 1) * 0.03f;
                d[i] = Mathf.Clamp(0.7f * Mathf.Sin(2f * Mathf.PI * 62f * t) * Mathf.Exp(-t * 9f) + 2.5f * lp * Mathf.Exp(-t * 4f), -1f, 1f);
            }
            return Make("Thud", d);
        }

        /// <summary>A North American "wail" siren: a sine sweeping 650 -> 1450 -> 650 Hz every 4 s (loops).</summary>
        public static AudioClip Siren()
        {
            int n = Rate * 4;
            var d = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float sweep = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t / 4f);
                float f = Mathf.Lerp(650f, 1450f, sweep);
                phase += 2f * Mathf.PI * f / Rate;
                d[i] = 0.45f * Mathf.Sin(phase) + 0.12f * Mathf.Sin(2f * phase);
            }
            return Make("Siren", d);
        }
    }
}
