// Fire, smoke, alarm strobe and procedurally generated sound. Nothing here decides
// reachability: the blocked edge in the layout does. All audio is synthesised at start-up,
// so the project carries no third-party sound assets.
using System.Collections.Generic;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    public class HazardEffects : MonoBehaviour
    {
        public float smokeScale = 1f;   // performance knob: multiplies smoke particle counts
        readonly List<ParticleSystem> systems = new List<ParticleSystem>();
        readonly List<Light> fireLights = new List<Light>();
        Light strobe;
        AudioSource alarm;
        readonly List<AudioSource> crackles = new List<AudioSource>();
        bool running;
        float volume = 0.8f;

        public float Volume { get { return volume; } }

        public string DebugSummary()
        {
            var parts = new List<string>();
            foreach (var ps in systems) parts.Add(ps.name + "=" + ps.particleCount + (ps.isPlaying ? "" : "(stopped)"));
            return string.Join(", ", parts.ToArray());
        }

        public void Build(HouseLayout layout, MaterialLibrary lib, Transform root)
        {
            var cat = AssetCatalog.Load();
            var smokeMat = MaterialLibrary.WithTexture(lib.particleAlpha, cat != null && cat.smokeSprite != null ? (Texture)cat.smokeSprite : MaterialLibrary.SmokeTexture());
            var fireMat = MaterialLibrary.WithTexture(lib.particleAdditive, cat != null && cat.flameSprite != null ? (Texture)cat.flameSprite : MaterialLibrary.FlameTexture());
            var crackleClip = ProceduralAudio.Crackle();

            foreach (var f in layout.fires)
            {
                var pos = new Vector3(f.x, 0.85f, f.z);   // top of the burning sofa
                systems.Add(MakeFlames(root, pos, f.radius, fireMat));
                systems.Add(MakeSmokeColumn(root, pos + Vector3.up * 0.6f, smokeMat));
                var lg = new GameObject("FireLight");
                lg.transform.SetParent(root, false);
                lg.transform.position = pos + Vector3.up * 0.8f;
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.55f, 0.2f);
                l.range = 6f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                fireLights.Add(l);
                var src = lg.AddComponent<AudioSource>();
                src.clip = crackleClip;
                src.loop = true;
                src.spatialBlend = 1f;
                src.minDistance = 1.5f;
                src.maxDistance = 14f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.playOnAwake = false;
                crackles.Add(src);
            }
            foreach (var s in layout.smoke)
                systems.Add(MakeSmokeVolume(root, s, layout.wall_height, smokeMat));

            var sg = new GameObject("AlarmStrobe");
            sg.transform.SetParent(root, false);
            sg.transform.position = new Vector3(6f, 2.4f, 6f);
            strobe = sg.AddComponent<Light>();
            strobe.type = LightType.Point;
            strobe.color = new Color(1f, 0.1f, 0.1f);
            strobe.range = 9f;
            strobe.intensity = 0f;
            strobe.shadows = LightShadows.None;

            alarm = gameObject.AddComponent<AudioSource>();
            alarm.clip = ProceduralAudio.SmokeAlarmT3();
            alarm.loop = true;
            alarm.spatialBlend = 0f;
            alarm.playOnAwake = false;
            SetVolume(volume);
            StopAll();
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
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            return ps;
        }

        ParticleSystem MakeFlames(Transform root, Vector3 pos, float radius, Material mat)
        {
            var ps = NewSystem(root, "Flames", pos, mat);
            var main = ps.main;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.1f, 0.9f), new Color(1f, 0.85f, 0.3f, 0.9f));
            main.maxParticles = 160;
            main.gravityModifier = -0.15f;
            var em = ps.emission;
            em.rateOverTime = 110f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 8f;
            sh.radius = radius;
            sh.rotation = new Vector3(-90f, 0, 0);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.8f, 0.3f), 0f), new GradientColorKey(new Color(0.9f, 0.25f, 0.05f), 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            return ps;
        }

        ParticleSystem MakeSmokeColumn(Transform root, Vector3 pos, Material mat)
        {
            var ps = NewSystem(root, "SmokeColumn", pos, mat);
            var main = ps.main;
            main.duration = 5f;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.12f, 0.12f, 0.12f, 0.55f));
            main.maxParticles = Mathf.RoundToInt(60 * smokeScale);
            var em = ps.emission;
            em.rateOverTime = 14f * smokeScale;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 18f;
            sh.radius = 0.3f;
            sh.rotation = new Vector3(-90f, 0, 0);
            return ps;
        }

        ParticleSystem MakeSmokeVolume(Transform root, LayoutSmoke s, float height, Material mat)
        {
            // a smoke layer under the ceiling that thickens downwards, leaving the fire readable at eye level
            var center = new Vector3((s.x1 + s.x2) / 2, height * 0.8f, (s.z1 + s.z2) / 2);
            var ps = NewSystem(root, "SmokeVolume", center, mat);
            var main = ps.main;
            main.duration = 8f;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startSpeed = 0.05f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.7f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.2f, 0.2f, 0.2f, 0.32f * Mathf.Clamp01(s.density + 0.3f)));
            float area = Mathf.Abs((s.x2 - s.x1) * (s.z2 - s.z1));
            main.maxParticles = Mathf.RoundToInt(Mathf.Clamp(area * 6f * s.density, 20, 160) * smokeScale);
            var em = ps.emission;
            em.rateOverTime = main.maxParticles / 7.5f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(Mathf.Abs(s.x2 - s.x1) * 0.9f, height * 0.3f, Mathf.Abs(s.z2 - s.z1) * 0.9f);
            return ps;
        }

        public void StartAlarm()
        {
            running = true;
            foreach (var ps in systems) { ps.Clear(true); ps.Play(true); }
            foreach (var c in crackles) c.Play();
            alarm.Play();
        }

        public void StopAll()
        {
            running = false;
            foreach (var ps in systems) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (var c in crackles) c.Stop();
            foreach (var l in fireLights) l.intensity = 0f;
            if (strobe != null) strobe.intensity = 0f;
            if (alarm != null) alarm.Stop();
        }

        /// <summary>Alarm keeps sounding at a lower level after the session ends so the end screen is readable.</summary>
        public void Quieten() { if (alarm != null) alarm.volume = volume * 0.25f; }

        public void SetVolume(float v)
        {
            volume = Mathf.Clamp01(v);
            if (alarm != null) alarm.volume = volume;
            foreach (var c in crackles) c.volume = volume;
        }

        void Update()
        {
            if (!running) return;
            float t = Time.unscaledTime;
            foreach (var l in fireLights) l.intensity = 2.2f + 0.8f * Mathf.PerlinNoise(t * 6f, 0.3f);
            // 1 Hz soft pulse: visual alarm cue well below photosensitivity limits (< 3 flashes/s)
            if (strobe != null) strobe.intensity = Mathf.Repeat(t, 1f) < 0.25f ? 1.3f : 0f;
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
    }
}
