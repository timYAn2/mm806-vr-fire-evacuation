// Small allocation-free motion helpers for the polish pass.
// Ease: static easing curves (input and output 0..1, clamped).
// UiAnim: a reusable component that pops a panel in (0.95 -> 1 scale, OutCubic, 0.2 s) or shrinks
// it out and deactivates it. Panels are TextMesh + overlay quads whose colours are owned by their
// own scripts (highlight, state), so UiAnim animates scale only, never alpha.
// EdgeRingMesh: a shared annulus mesh with vertex alpha (transparent centre, opaque rim) used for
// the teleport tunnel vignette and the HUD edge effects; tinted through MaterialLibrary.SetColor.
// Everything runs on Time.unscaledDeltaTime and allocates only when a component is first added.
using UnityEngine;

namespace MM806.Runtime
{
    public static class Ease
    {
        public static float Linear(float t) { return Mathf.Clamp01(t); }

        public static float OutQuad(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t); }

        public static float InCubic(float t) { t = Mathf.Clamp01(t); return t * t * t; }

        public static float OutCubic(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }

        public static float InOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            if (t < 0.5f) return 4f * t * t * t;
            float f = -2f * t + 2f;
            return 1f - f * f * f * 0.5f;
        }

        public static float InOutSine(float t) { t = Mathf.Clamp01(t); return -(Mathf.Cos(Mathf.PI * t) - 1f) * 0.5f; }

        public static float OutSine(float t) { t = Mathf.Clamp01(t); return Mathf.Sin(t * Mathf.PI * 0.5f); }

        /// <summary>Slight overshoot (about 10 %) before settling at 1.</summary>
        public static float OutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        /// <summary>Frame-rate independent exponential approach factor for x = Lerp(x, target, Damp(rate, dt)).</summary>
        public static float Damp(float rate, float dt) { return 1f - Mathf.Exp(-rate * dt); }
    }

    /// <summary>
    /// Scale pop for panels. Static helpers add or reuse the component on the target.
    /// The base scale is captured whenever an animation starts while the panel is at rest, so panels
    /// that are resized by their owner between shows keep their size.
    /// </summary>
    public class UiAnim : MonoBehaviour
    {
        public const float ShowSeconds = 0.2f;
        public const float HideSeconds = 0.12f;
        public const float StartScale = 0.95f;

        Vector3 baseScale = Vector3.one;
        bool hasBase;
        float t = -1f;          // < 0: idle
        float duration = ShowSeconds;
        bool hiding;

        public bool Animating { get { return t >= 0f; } }

        static UiAnim Get(Transform target)
        {
            if (target == null) return null;
            var a = target.GetComponent<UiAnim>();
            if (a == null) a = target.gameObject.AddComponent<UiAnim>();
            return a;
        }

        /// <summary>Animates localScale from 0.95 x base to base with OutCubic over 0.2 s (unscaled time).</summary>
        public static UiAnim Pop(Transform target)
        {
            var a = Get(target);
            if (a == null) return null;
            a.Begin(false, ShowSeconds);
            return a;
        }

        /// <summary>Activates the panel and pops it in.</summary>
        public static UiAnim Show(Transform target)
        {
            if (target == null) return null;
            if (!target.gameObject.activeSelf) target.gameObject.SetActive(true);
            return Pop(target);
        }

        /// <summary>Shrinks the panel slightly over 0.12 s, then deactivates it (instant if already inactive).</summary>
        public static void Hide(Transform target)
        {
            if (target == null) return;
            if (!target.gameObject.activeInHierarchy) { target.gameObject.SetActive(false); return; }
            var a = Get(target);
            a.Begin(true, HideSeconds);
        }

        void Begin(bool hide, float seconds)
        {
            if (!Animating || !hasBase) { baseScale = transform.localScale; hasBase = true; }
            hiding = hide;
            duration = seconds;
            t = 0f;
            if (!hide) transform.localScale = baseScale * StartScale;
        }

        void OnDisable()
        {
            // never leave a panel stuck at a partial scale
            if (Animating && hasBase) transform.localScale = baseScale;
            t = -1f;
        }

        void Update()
        {
            if (t < 0f) return;
            t += Time.unscaledDeltaTime;
            float k = t / duration;
            if (k >= 1f)
            {
                transform.localScale = baseScale;
                t = -1f;
                if (hiding) { hiding = false; gameObject.SetActive(false); }
                return;
            }
            float s = hiding ? Mathf.Lerp(1f, StartScale, Ease.InCubic(k)) : Mathf.Lerp(StartScale, 1f, Ease.OutCubic(k));
            transform.localScale = baseScale * s;
        }
    }

    /// <summary>Annulus meshes with vertex alpha 0 inside, ramping to 1 at the rim, and opaque outside.</summary>
    public static class EdgeRingMesh
    {
        const int Segments = 48;

        /// <param name="clear">radius of the fully transparent centre</param>
        /// <param name="solid">radius where the ring becomes fully opaque</param>
        /// <param name="outer">outer radius (large enough to cover the view)</param>
        public static Mesh Build(string name, float clear, float solid, float outer)
        {
            // three rings of vertices: clear (a=0), mid (a~0.35, eases the ramp), solid (a=1), outer (a=1)
            float[] radii = { clear, Mathf.Lerp(clear, solid, 0.55f), solid, outer };
            byte[] alpha = { 0, 70, 255, 255 };
            int rings = radii.Length;
            var v = new Vector3[rings * Segments];
            var c = new Color32[v.Length];
            var tris = new int[(rings - 1) * Segments * 6];
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < Segments; j++)
                {
                    float a = 2f * Mathf.PI * j / Segments;
                    v[i * Segments + j] = new Vector3(Mathf.Cos(a) * radii[i], Mathf.Sin(a) * radii[i], 0f);
                    c[i * Segments + j] = new Color32(255, 255, 255, alpha[i]);
                }
            int t = 0;
            for (int i = 0; i < rings - 1; i++)
                for (int j = 0; j < Segments; j++)
                {
                    int j1 = (j + 1) % Segments;
                    int a0 = i * Segments + j, a1 = i * Segments + j1, b0 = (i + 1) * Segments + j, b1 = (i + 1) * Segments + j1;
                    tris[t++] = a0; tris[t++] = b0; tris[t++] = a1;
                    tris[t++] = a1; tris[t++] = b0; tris[t++] = b1;
                }
            var m = new Mesh { name = name };
            m.vertices = v;
            m.colors32 = c;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Head-locked ring renderer (no collider, no shadows) using the overlay material.</summary>
        public static Renderer Create(Transform parent, string name, Mesh mesh, float distance, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, distance);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = OverlayMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.sortingOrder = sortingOrder;
            MaterialLibrary.SetColor(r, new Color(0f, 0f, 0f, 0f));
            r.enabled = false;
            return r;
        }

        static Material fallback;

        static Material OverlayMaterial()
        {
            if (MaterialLibrary.Instance != null && MaterialLibrary.Instance.overlay != null) return MaterialLibrary.Instance.overlay;
            if (fallback == null) fallback = new Material(MaterialLibrary.FindFirst(MaterialLibrary.OverlayShaders)) { name = "MM806_EdgeRing_runtime" };
            return fallback;
        }
    }
}
