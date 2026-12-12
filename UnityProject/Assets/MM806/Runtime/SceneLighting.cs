// Night-time lighting (v4 item 5): HDRI sky + skybox ambient, a cool moon light, one warm 2700-3000 K
// ceiling light per room, glow sprites (fake bloom) on bulbs, one shadow-casting light (the fire, High tier
// only), a one-shot reflection probe, and the power cut (a room's lights flicker twice and go out).
// Nothing here changes what the participant can do; both conditions see exactly the same lighting.
using System.Collections.Generic;
using MM806.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MM806.Runtime
{
    public class SceneLighting : MonoBehaviour
    {
        static readonly Color Warm = new Color(1f, 0.78f, 0.56f);        // ~2800 K
        static readonly Color Moon = new Color(0.55f, 0.66f, 0.92f);
        static readonly Color ShadeOn = new Color(1f, 0.93f, 0.8f);
        static readonly Color ShadeOff = new Color(0.32f, 0.31f, 0.3f);

        class RoomLight
        {
            public string room;
            public Light light;
            public Renderer shade;
            public Transform glow;
            public float baseIntensity;
            public float offAt = -1f;   // seconds after the alarm
            public bool dark;
        }

        readonly List<RoomLight> rooms = new List<RoomLight>();
        readonly List<Transform> glows = new List<Transform>();
        Transform head;
        Light moon;
        ReflectionProbe probe;
        bool alarmRunning;
        float alarmAt;

        /// <summary>Seconds after the alarm when each room loses power (smoke reaches the fire room first).</summary>
        public static float PowerCutDelay(string room)
        {
            switch (room)
            {
                case "Living room": return 20f;   // the fire room
                default: return 45f;              // every other room at once: no room-by-room hint about which way is safe (v4 review M2)
            }
        }

        public void Build(BuiltHouse house, HouseLayout layout, MaterialLibrary lib, Transform viewer)
        {
            head = viewer;
            var cat = AssetCatalog.Load();

            // sky and ambient
            if (lib.skybox != null && cat != null && cat.skyHdri != null)
            {
                var sky = new Material(lib.skybox) { name = "MM806_NightSky" };
                sky.SetTexture("_Tex", cat.skyHdri);
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 0.55f);
                if (sky.HasProperty("_Rotation")) sky.SetFloat("_Rotation", 120f);
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientIntensity = 1.6f;
                DynamicGI.UpdateEnvironment();
            }
            else
            {
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.16f, 0.19f, 0.27f);
                RenderSettings.ambientEquatorColor = new Color(0.13f, 0.13f, 0.15f);
                RenderSettings.ambientGroundColor = new Color(0.07f, 0.07f, 0.07f);
            }

            moon = new GameObject("MM806_Moon").AddComponent<Light>();
            moon.transform.SetParent(transform, false);
            moon.type = LightType.Directional;
            moon.color = Moon;
            moon.intensity = 0.28f;
            moon.shadows = LightShadows.None;
            moon.transform.rotation = Quaternion.Euler(38f, -55f, 0f);

            // warm ceiling lights, one per fixture the house builder placed
            var glowMat = MaterialLibrary.WithTexture(lib.particleAdditive, MaterialLibrary.SoftDot());
            glowMat.name = "MM806_LampGlow";
            if (glowMat.HasProperty("_TintColor")) glowMat.SetColor("_TintColor", new Color(0.55f, 0.42f, 0.28f, 0.5f));
            if (house.lamps != null)
            {
                foreach (var lamp in house.lamps)
                {
                    var rl = new RoomLight { room = lamp.room, shade = lamp.shade };
                    var go = new GameObject("RoomLight_" + lamp.room);
                    go.transform.SetParent(house.root, false);
                    go.transform.position = lamp.bulb;
                    rl.light = go.AddComponent<Light>();
                    rl.light.type = LightType.Point;
                    rl.light.color = Warm;
                    rl.light.range = lamp.room == "Hallway" ? 4.5f : 6f;
                    rl.baseIntensity = lamp.room == "Hallway" ? 0.9f : 1.15f;
                    rl.light.intensity = rl.baseIntensity;
                    rl.light.shadows = LightShadows.None;
                    rl.offAt = PowerCutDelay(lamp.room);
                    rl.glow = Glow(go.transform, glowMat, 0.45f);
                    rooms.Add(rl);
                }
            }
            if (rooms.Count == 0)
            {
                // fallback when the house provides no fixtures: the three original room lights
                foreach (var p in new[] { new Vector3(9.5f, 2.3f, 7f), new Vector3(6f, 2.3f, 5f), new Vector3(2.5f, 2.3f, 7f) })
                {
                    var go = new GameObject("RoomLight");
                    go.transform.SetParent(house.root, false);
                    go.transform.position = p;
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point; l.color = Warm; l.range = 7f; l.intensity = 0.9f; l.shadows = LightShadows.None;
                    rooms.Add(new RoomLight { room = "fallback", light = l, baseIntensity = 0.9f, offAt = 60f });
                }
            }

            // street, porch and security lights get a halo too
            var streetGlow = MaterialLibrary.WithTexture(lib.particleAdditive, MaterialLibrary.SoftDot());
            if (streetGlow.HasProperty("_TintColor")) streetGlow.SetColor("_TintColor", new Color(0.6f, 0.45f, 0.25f, 0.5f));
            if (house.streetLights != null)
                for (int i = 0; i < house.streetLights.Count; i++)
                    if (house.streetLights[i] != null) Glow(house.streetLights[i].transform, streetGlow, i < 2 ? 0.9f : 0.28f);   // street lamps vs porch/security light

            // one realtime reflection capture for glass, tiles and the counter top
            var pg = new GameObject("MM806_ReflectionProbe");
            pg.transform.SetParent(transform, false);
            pg.transform.position = new Vector3(6f, 1.4f, 4.5f);
            probe = pg.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(14f, 3.2f, 11f);
            probe.resolution = 128;
            probe.hdr = false;
            probe.boxProjection = true;

            QualitySettings.shadowDistance = 12f;
            QualitySettings.shadowResolution = ShadowResolution.Medium;
            ApplyQuality();
            Quality.Changed += ApplyQuality;
        }

        void OnDestroy() { Quality.Changed -= ApplyQuality; }

        Transform Glow(Transform parent, Material m, float size)
        {
            var q = MaterialLibrary.CreateQuad();
            q.name = "Glow";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.localPosition = new Vector3(0, -0.05f, 0);
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            glows.Add(q.transform);
            return q.transform;
        }

        /// <summary>Adds an extra billboard glow (fire, door gap) owned by another system.</summary>
        public void Track(Transform glow) { if (glow != null) glows.Add(glow); }

        void ApplyQuality()
        {
            QualitySettings.pixelLightCount = Quality.High ? 3 : 1;   // each extra pixel light re-draws the objects it touches (forward add pass)
            QualitySettings.shadows = Quality.High ? ShadowQuality.All : ShadowQuality.Disable;
        }

        /// <summary>Called once the scene is complete: bakes the reflection probe (lights on).</summary>
        public void RenderProbeOnce() { if (probe != null) probe.RenderProbe(); }

        public void OnAlarm()
        {
            alarmRunning = true;
            alarmAt = Time.unscaledTime;
        }

        public void ResetLights()
        {
            alarmRunning = false;
            foreach (var r in rooms) SetRoom(r, 1f);
        }

        void SetRoom(RoomLight r, float level)
        {
            bool wasDark = r.dark;
            r.dark = level <= 0f;
            if (r.dark != wasDark) DimAmbient();
            if (r.light != null) r.light.intensity = r.baseIntensity * level;
            if (r.glow != null) r.glow.gameObject.SetActive(level > 0.5f);
            if (r.shade != null) MaterialLibrary.SetColor(r.shade, level > 0.5f ? ShadeOn : ShadeOff);
        }

        float baseAmbient = -1f;

        /// <summary>The sky ambient fills the whole house, so it falls as rooms lose power (down to 40 % when all are dark).</summary>
        void DimAmbient()
        {
            if (baseAmbient < 0f) baseAmbient = RenderSettings.ambientIntensity;
            int dark = 0;
            foreach (var r in rooms) if (r.dark) dark++;
            float f = rooms.Count > 0 ? (float)dark / rooms.Count : 0f;
            RenderSettings.ambientIntensity = baseAmbient * Mathf.Lerp(1f, 0.4f, f);
        }

        /// <summary>True when a room's lights are out (power cut).</summary>
        public bool IsDark(string room)
        {
            foreach (var r in rooms) if (r.room == room) return r.dark;
            return false;
        }

        void LateUpdate()
        {
            if (head != null)
            {
                var hp = head.position;
                for (int i = 0; i < glows.Count; i++)
                {
                    var g = glows[i];
                    if (g == null || !g.gameObject.activeInHierarchy) continue;
                    var d = g.position - hp;
                    if (d.sqrMagnitude > 1e-4f) g.rotation = Quaternion.LookRotation(d);
                }
            }
            if (!alarmRunning) return;
            float t = Time.unscaledTime - alarmAt;
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                if (r.offAt < 0f || r.dark) continue;
                float k = t - r.offAt;
                if (k < 0f) continue;
                // two slow flickers (2 Hz, well under the 3 Hz photosensitivity limit), then dark
                if (k < 0.2f || (k >= 0.5f && k < 0.7f)) SetRoom(r, 0.15f);
                else if (k < 1.0f) SetRoom(r, 0.85f);
                else SetRoom(r, 0f);
            }
        }
    }
}
