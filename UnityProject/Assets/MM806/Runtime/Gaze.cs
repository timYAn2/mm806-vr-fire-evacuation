// Gaze selection for low-cost headsets: a ray from the centre of the view, a reticle with a
// dwell progress ring, and confirmation by dwell OR by the headset button / click / tap.
// A dwell activation needs the gaze to leave the target before it can fire again, so one
// stay never produces repeated triggers.
using System;
using UnityEngine;

namespace MM806.Runtime
{
    public class GazeTarget : MonoBehaviour
    {
        public float dwellSeconds = -1f;       // < 0: use the interactor default
        public bool interactable = true;
        public string hint = "";               // shown under the reticle while gazed
        public Action onActivate;
        public Action<bool> onHighlight;

        public virtual string CurrentHint() { return hint; }
    }

    public class GazeInteractor : MonoBehaviour
    {
        public Transform head;
        public float defaultDwell = 1.5f;
        public float maxDistance = 30f;
        public Hud hud;

        GazeTarget current;
        float dwell;
        bool firedThisStay;
        Transform reticle, ring;
        Renderer ringRenderer;

        // dwell ring: RingSegments quads around the reticle; the first round(progress * RingSegments)
        // are drawn bright, the rest as a faint track. Only vertex colours change while dwelling.
        const int RingSegments = 36;
        const float RingOuter = 1f, RingInner = 0.72f;
        const float RingAngularRadius = 0.0175f;   // tan(1 deg): ring is about 2 degrees across
        static readonly Color32 RingFill = new Color32(64, 214, 255, 255);
        static readonly Color32 RingTrack = new Color32(255, 255, 255, 70);
        Mesh ringMesh;
        Color32[] ringColors;
        int ringLit = -1;
        float ringShown;            // smoothed progress actually drawn
        const float RingSmoothRate = 18f, RingMaxLag = 0.06f;

        public GazeTarget Current { get { return current; } }

        public void Build(MaterialLibrary lib)
        {
            reticle = MaterialLibrary.CreateQuad().transform;
            reticle.name = "Reticle";
            Destroy(reticle.GetComponent<Collider>());
            reticle.SetParent(head, false);
            reticle.localPosition = new Vector3(0, 0, 2f);
            reticle.localScale = Vector3.one * 0.02f;
            var rr = reticle.GetComponent<Renderer>();
            rr.sharedMaterial = lib.overlay;
            MaterialLibrary.SetColor(rr, Color.white);
            rr.sortingOrder = 200;

            var ringGo = new GameObject("DwellRing");
            ring = ringGo.transform;
            ring.SetParent(head, false);
            ring.localPosition = new Vector3(0, 0, 2.001f);
            ringMesh = BuildRingMesh(out ringColors);
            ringGo.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            ringRenderer = ringGo.AddComponent<MeshRenderer>();
            ringRenderer.sharedMaterial = lib.overlay;
            ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ringRenderer.receiveShadows = false;
            MaterialLibrary.SetColor(ringRenderer, Color.white);   // tint comes from the vertex colours
            ringRenderer.sortingOrder = 199;
            ringRenderer.enabled = false;
        }

        /// <summary>Flat annulus in the XY plane (unit outer radius), segment 0 at 12 o'clock, clockwise.</summary>
        static Mesh BuildRingMesh(out Color32[] colors)
        {
            var v = new Vector3[RingSegments * 4];
            var tris = new int[RingSegments * 6];
            colors = new Color32[v.Length];
            const float gap = 0.12f;   // fraction of each segment left empty so the steps read as a dial
            for (int i = 0; i < RingSegments; i++)
            {
                float a0 = (i + gap * 0.5f) / RingSegments * Mathf.PI * 2f;
                float a1 = (i + 1 - gap * 0.5f) / RingSegments * Mathf.PI * 2f;
                Vector2 d0 = new Vector2(Mathf.Sin(a0), Mathf.Cos(a0)), d1 = new Vector2(Mathf.Sin(a1), Mathf.Cos(a1));
                int k = i * 4;
                v[k] = d0 * RingInner;
                v[k + 1] = d0 * RingOuter;
                v[k + 2] = d1 * RingOuter;
                v[k + 3] = d1 * RingInner;
                int t = i * 6;
                tris[t] = k; tris[t + 1] = k + 1; tris[t + 2] = k + 2;
                tris[t + 3] = k; tris[t + 4] = k + 2; tris[t + 5] = k + 3;
                for (int j = 0; j < 4; j++) colors[k + j] = RingTrack;
            }
            var m = new Mesh { name = "MM806_DwellRing" };
            m.vertices = v;
            m.triangles = tris;
            m.colors32 = colors;
            m.bounds = new Bounds(Vector3.zero, new Vector3(2.2f, 2.2f, 0.1f));
            m.MarkDynamic();
            return m;
        }

        /// <summary>Shows dwell progress 0..1 (smoothed); progress &lt;= 0 hides the ring at once.</summary>
        void SetRingProgress(float p)
        {
            if (ringRenderer == null) return;
            bool show = p > 0f;
            if (ringRenderer.enabled != show) ringRenderer.enabled = show;
            if (!show) { ringLit = -1; ringShown = 0f; return; }
            // ease towards the true value, but never lag it by more than a few percent
            ringShown = Mathf.Lerp(ringShown, p, Ease.Damp(RingSmoothRate, Time.unscaledDeltaTime));
            ringShown = Mathf.Clamp(ringShown, p - RingMaxLag, p);
            float segs = ringShown * RingSegments;
            int full = Mathf.Clamp(Mathf.FloorToInt(segs), 0, RingSegments);
            // the leading segment brightens gradually (8 steps) instead of popping on
            int partial = full < RingSegments ? Mathf.Clamp(Mathf.RoundToInt((segs - full) * 8f), 0, 8) : 0;
            int key = full * 9 + partial;
            if (key == ringLit) return;
            ringLit = key;
            var lead = Color32.Lerp(RingTrack, RingFill, partial / 8f);
            for (int i = 0; i < RingSegments; i++)
            {
                var c = i < full ? RingFill : i == full ? lead : RingTrack;
                int k = i * 4;
                ringColors[k] = c; ringColors[k + 1] = c; ringColors[k + 2] = c; ringColors[k + 3] = c;
            }
            ringMesh.colors32 = ringColors;
        }

        public void Clear()
        {
            SetCurrent(null);
        }

        void SetCurrent(GazeTarget t)
        {
            if (current == t) return;
            if (current != null && current.onHighlight != null) current.onHighlight(false);
            current = t;
            dwell = 0f;
            firedThisStay = false;
            if (current != null && current.onHighlight != null) current.onHighlight(true);
        }

        void Update()
        {
            if (head == null) return;
            GazeTarget hit = null;
            RaycastHit info;
            if (Physics.Raycast(head.position, head.forward, out info, maxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                hit = info.collider.GetComponentInParent<GazeTarget>();
                if (hit != null && (!hit.interactable || !hit.isActiveAndEnabled)) hit = null;
            }
            SetCurrent(hit);

            // keep the reticle at the gazed surface so it never hides behind a near wall or doubles in stereo
            float d = Mathf.Clamp((info.collider != null ? info.distance : 3f) * 0.95f, 0.4f, 4f);
            if (reticle != null)
            {
                reticle.localPosition = new Vector3(0, 0, d);
                reticle.localScale = Vector3.one * 0.01f * d;
            }
            if (ring != null)
            {
                // same depth as the reticle (fused in both eyes), constant ~2 degree angular size
                ring.localPosition = new Vector3(0, 0, d + 0.001f);
                ring.localScale = Vector3.one * (RingAngularRadius * (d + 0.001f));
            }

            float need = current != null && current.dwellSeconds > 0 ? current.dwellSeconds : defaultDwell;
            if (current != null && !firedThisStay) dwell += Time.unscaledDeltaTime;
            float p = current != null && !firedThisStay ? Mathf.Clamp01(dwell / need) : 0f;
            SetRingProgress(p);
            if (hud != null) hud.SetGazeHint(current != null ? current.CurrentHint() : "");

            if (current == null) return;
            bool clicked = InputAdapter.Down(Cmd.Confirm);
            if (clicked || (!firedThisStay && dwell >= need))
            {
                firedThisStay = true;
                var target = current;
                if (target.onActivate != null) target.onActivate();
            }
        }
    }
}
