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

        static readonly Color FogColor = new Color(0.30f, 0.30f, 0.31f);

        readonly List<ParticleSystem> systems = new List<ParticleSystem>();
        readonly List<ParticleSystem> preAlarm = new List<ParticleSystem>();
        readonly List<Light> fireLights = new List<Light>();
        readonly List<Light> doorGlows = new List<Light>();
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
            var crackleClip = ProceduralAudio.Crackle();
            var hissClip = ProceduralAudio.Hiss();
            var alarmClip = ProceduralAudio.SmokeAlarmT3();

            foreach (var f in layout.fires)
            {
                var pos = new Vector3(f.x, 0.85f, f.z);   // top of the burning sofa
                systems.Add(MakeFlames(root, "FlamesCore", pos, f.radius * 0.6f, fireMat, 80, new Color(1f, 0.9f, 0.45f, 1f), new Color(1f, 0.7f, 0.25f, 1f), 0.5f, 1.0f));
                systems.Add(MakeFlames(root, "FlamesOuter", pos, f.radius, fireMat, 60, new Color(1f, 0.45f, 0.08f, 0.9f), new Color(0.9f, 0.25f, 0.05f, 0.9f), 0.8f, 1.6f));
                systems.Add(MakeSparks(root, pos + Vector3.up * 0.3f, fireMat));
                systems.Add(MakeSmokeColumn(root, pos + Vector3.up * 0.7f, smokeMat));
                var lg = new GameObject("FireLight");
                lg.transform.SetParent(root, false);
                lg.transform.position = pos + Vector3.up * 0.8f;
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.55f, 0.2f);
                l.range = 6f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                l.renderMode = LightRenderMode.ForcePixel;
                fireLights.Add(l);
                crackles.Add(Source(lg, crackleClip, 1.5f, 14f));
            }

            foreach (var s in layout.smoke)
            {
                AddSmokeZone(new Rect(Mathf.Min(s.x1, s.x2), Mathf.Min(s.z1, s.z2), Mathf.Abs(s.x2 - s.x1), Mathf.Abs(s.z2 - s.z1)), s.density, true);
                var card = MakeSmokeCards(root, s, layout.wall_height, smokeMat);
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
                hisses.Add(Source(hg, hissClip, 0.6f, 6f));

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

        ParticleSystem MakeSmokeColumn(Transform root, Vector3 pos, Material mat)
        {
            var ps = NewSystem(root, "SmokeColumn", pos, mat);
            var main = ps.main;
            main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.10f, 0.10f, 0.10f, 0.6f));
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
        ParticleSystem MakeSmokeCards(Transform root, LayoutSmoke s, float height, Material mat)
        {
            var center = new Vector3((s.x1 + s.x2) / 2, height * 0.72f, (s.z1 + s.z2) / 2);
            var ps = NewSystem(root, "SmokeCards", center, mat);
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

        public void StartAlarm()
        {
            running = true;
            runningSince = Time.unscaledTime;
            foreach (var ps in systems) if (!ps.isPlaying) ps.Play(true);
            foreach (var c in crackles) c.Play();
            foreach (var h in hisses) h.Play();
            foreach (var a in alarms) { a.volume = volume; a.Play(); }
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
            for (int i = 0; i < zoneActive.Count; i++) zoneActive[i] = i < smokeRects.Count && !doorSmokeIndex.ContainsValue(i);
            fogNow = 0f;
            RenderSettings.fogDensity = 0f;
        }

        /// <summary>Alarm keeps sounding at a lower level after the session ends so the end screen is readable.</summary>
        public void Quieten()
        {
            foreach (var a in alarms) a.volume = volume * 0.25f;
            foreach (var c in crackles) c.volume = volume * 0.3f;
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
            if (!running) return;
            float t = Time.unscaledTime;
            foreach (var l in fireLights) l.intensity = 2.2f + 0.8f * Mathf.PerlinNoise(t * 6f, 0.3f);
            for (int i = 0; i < doorGlows.Count; i++) doorGlows[i].intensity = 0.9f + 0.4f * Mathf.PerlinNoise(t * 5f, i + 1.7f);
            // 1 Hz soft pulse at the detector: visual alarm cue well below photosensitivity limits (< 3 flashes/s)
            if (strobe != null) strobe.intensity = Mathf.Repeat(t, 1f) < 0.25f ? 0.8f : 0f;

            if (viewer != null)
            {
                float ramp = Mathf.Clamp01((t - runningSince) / fogRampSeconds);
                float target = FogAt(viewer.position) * ramp;
                fogNow = Mathf.MoveTowards(fogNow, target, Time.unscaledDeltaTime * 0.12f);
                RenderSettings.fogDensity = fogNow;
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
    }
}
