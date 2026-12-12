// Scene-side views of doors, teleport markers and 3D buttons. They hold no rules:
// the EvacuationGame asks the engine-free session what is allowed and updates these views.
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    /// <summary>
    /// Door view: eased swing (0.6 s, OutCubic open / InOutSine close). A hot door first cracks
    /// open about 3 degrees and hesitates for 0.15 s before swinging. A procedural creak plays when
    /// it starts to open and a soft thud when it finishes closing (3D sound at the hinge).
    /// </summary>
    public class DoorView : GazeTarget
    {
        public string doorId;
        public float swing = 1f;
        public bool hot;
        public bool Open { get; private set; }
        /// <summary>Volume of door creak / thud (0..1); the facilitator volume can be mirrored here.</summary>
        public static float SfxVolume = 0.5f;

        const float SwingSeconds = 0.6f;
        const float HotCrackDeg = 3f, HotCrackSeconds = 0.06f, HotHoldSeconds = 0.15f;

        Transform pivot;
        Renderer panel;
        Color baseColor;
        float angle, targetAngle;
        float fromAngle, animT = -1f;     // animT < 0: at rest
        bool animOpening, hotHesitation;
        bool highlighted;
        AudioSource sfx;

        static AudioClip creakClip, thudClip;

        public void Init(LayoutDoor d, Transform pivotTransform, Renderer panelRenderer, Color color)
        {
            doorId = d.id;
            swing = d.swing;
            hot = d.hot;
            pivot = pivotTransform;
            panel = panelRenderer;
            baseColor = color;
            onHighlight = h => { highlighted = h; Refresh(); };
            SetOpen(d.open_initially, true);
        }

        public void SetOpen(bool open, bool instant = false)
        {
            // already heading there (or resting there): nothing to restart
            bool changed = open != Open || (animT < 0f && !Mathf.Approximately(angle, open ? 90f * swing : 0f));
            Open = open;
            targetAngle = open ? 90f * swing : 0f;
            hint = open ? "Close door" : "Open door";
            if (instant)
            {
                animT = -1f;
                angle = targetAngle;
                if (pivot != null) pivot.localRotation = Quaternion.Euler(0, angle, 0);
                if (sfx != null) sfx.Stop();
                return;
            }
            if (!changed) return;
            fromAngle = angle;
            animT = 0f;
            animOpening = open;
            // hesitate only when opening from (nearly) closed
            hotHesitation = open && hot && Mathf.Abs(angle) < 1f;
            if (open) Play(Creak(), hotHesitation ? 0.9f : 1f);
        }

        void Play(AudioClip clip, float pitch)
        {
            if (clip == null || pivot == null) return;
            if (sfx == null)
            {
                sfx = pivot.gameObject.AddComponent<AudioSource>();
                sfx.playOnAwake = false;
                sfx.spatialBlend = 1f;
                sfx.rolloffMode = AudioRolloffMode.Logarithmic;
                sfx.minDistance = 1.2f;
                sfx.maxDistance = 20f;
                sfx.dopplerLevel = 0f;
            }
            sfx.Stop();
            sfx.clip = clip;
            sfx.pitch = pitch;
            sfx.volume = Mathf.Clamp01(SfxVolume);
            sfx.Play();
        }

        // ---- procedural sounds (built once, shared by every door) ----------------------

        const int SampleRate = 22050;

        static AudioClip Creak()
        {
            if (creakClip != null) return creakClip;
            // stick-slip creak: an irregular impulse train (95-190 Hz) exciting two wood resonances
            int n = (int)(0.7f * SampleRate);
            var d = new float[n];
            var rnd = new System.Random(806);
            float phase = 0f, peak = 1e-4f;
            float ya1 = 0, ya2 = 0, yb1 = 0, yb2 = 0;
            float ra = Mathf.Exp(-Mathf.PI * 120f / SampleRate), rb = Mathf.Exp(-Mathf.PI * 260f / SampleRate);
            float ca = 2f * ra * Mathf.Cos(2f * Mathf.PI * 720f / SampleRate), cb = 2f * rb * Mathf.Cos(2f * Mathf.PI * 1650f / SampleRate);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float f = 95f + 95f * (t / 0.7f) + 28f * Mathf.Sin(2f * Mathf.PI * 2.7f * t) + (float)(rnd.NextDouble() - 0.5) * 30f;
                phase += f / SampleRate;
                float x = 0f;
                if (phase >= 1f) { phase -= 1f; x = 0.6f + 0.4f * (float)rnd.NextDouble(); }
                float ya = x + ca * ya1 - ra * ra * ya2; ya2 = ya1; ya1 = ya;
                float yb = x + cb * yb1 - rb * rb * yb2; yb2 = yb1; yb1 = yb;
                float env = Mathf.Clamp01(t / 0.05f) * Mathf.Clamp01((0.7f - t) / 0.22f);
                env *= 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 5.3f * t);
                d[i] = (ya * 0.65f + yb * 0.35f) * env;
                peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            }
            for (int i = 0; i < n; i++) d[i] *= 0.8f / peak;
            creakClip = AudioClip.Create("MM806_DoorCreak", n, 1, SampleRate, false);
            creakClip.SetData(d, 0);
            return creakClip;
        }

        static AudioClip Thud()
        {
            if (thudClip != null) return thudClip;
            // soft latch thud: a decaying low body tone with a falling pitch and a short muffled knock
            int n = (int)(0.32f * SampleRate);
            var d = new float[n];
            var rnd = new System.Random(1806);
            float phase = 0f, lp = 0f, peak = 1e-4f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float f = 62f + 50f * Mathf.Exp(-t / 0.03f);
                phase += 2f * Mathf.PI * f / SampleRate;
                float body = Mathf.Sin(phase) * Mathf.Exp(-t / 0.07f);
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += 0.12f * (noise - lp);                 // one-pole low-pass: muffled knock
                float knock = lp * Mathf.Exp(-t / 0.012f) * 2.5f;
                d[i] = (body + knock) * Mathf.Clamp01(t / 0.002f);
                peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            }
            for (int i = 0; i < n; i++) d[i] *= 0.9f / peak;
            thudClip = AudioClip.Create("MM806_DoorThud", n, 1, SampleRate, false);
            thudClip.SetData(d, 0);
            return thudClip;
        }

        public void SetUsable(bool usable)
        {
            interactable = usable;
            Refresh();
        }

        void Refresh()
        {
            var c = highlighted && interactable ? Color.Lerp(baseColor, new Color(0.4f, 0.9f, 1f), 0.45f) : baseColor;
            MaterialLibrary.SetColor(panel, c);
        }

        void Update()
        {
            if (animT < 0f || pivot == null) return;
            animT += Time.unscaledDeltaTime;
            float t = animT;
            float start = fromAngle;
            if (hotHesitation)
            {
                float crack = HotCrackDeg * Mathf.Sign(targetAngle - fromAngle);
                if (t < HotCrackSeconds) { SetAngle(Mathf.Lerp(fromAngle, fromAngle + crack, Ease.OutQuad(t / HotCrackSeconds))); return; }
                if (t < HotHoldSeconds) { SetAngle(fromAngle + crack); return; }
                start = fromAngle + crack;
                t -= HotHoldSeconds;
            }
            float k = t / SwingSeconds;
            if (k >= 1f)
            {
                SetAngle(targetAngle);
                animT = -1f;
                if (!animOpening) Play(Thud(), 1f);
                return;
            }
            SetAngle(Mathf.LerpUnclamped(start, targetAngle, animOpening ? Ease.OutCubic(k) : Ease.InOutSine(k)));
        }

        void SetAngle(float a)
        {
            angle = a;
            pivot.localRotation = Quaternion.Euler(0, angle, 0);
        }
    }

    public class TeleportMarker : GazeTarget
    {
        public string nodeId;
        public string reason = TeleportReason.NotAdjacent;
        Renderer disc, beam;
        bool highlighted;
        Vector3 discBase, beamBase;
        float gazeScale = 1f;
        const float BreathHz = 1f, BreathAmount = 0.05f, GazeGrow = 0.1f;

        static readonly Color Available = new Color(0.25f, 0.85f, 1f, 1f);
        static readonly Color Closed = new Color(0.55f, 0.55f, 0.6f, 1f);
        static readonly Color Danger = new Color(1f, 0.25f, 0.15f, 1f);

        public void Init(string id, Renderer discRenderer, Renderer beamRenderer)
        {
            nodeId = id;
            disc = discRenderer;
            beam = beamRenderer;
            if (disc != null) discBase = disc.transform.localScale;
            if (beam != null) beamBase = beam.transform.localScale;
            onHighlight = h => { highlighted = h; Refresh(); };
        }

        /// <summary>Shows the marker only for neighbours the participant could try to reach.</summary>
        public void SetReason(string r)
        {
            reason = r;
            bool visible = r == TeleportReason.Moved || r == TeleportReason.DoorClosed || r == TeleportReason.Blocked;
            gameObject.SetActive(visible);
            interactable = visible;
            switch (r)
            {
                case TeleportReason.DoorClosed: hint = "Door is closed"; break;
                case TeleportReason.Blocked: hint = "Go this way?"; break;
                default: hint = "Move here"; break;
            }
            Refresh();
        }

        void Refresh()
        {
            if (disc == null) return;
            Color c = reason == TeleportReason.Blocked ? Danger : reason == TeleportReason.DoorClosed ? Closed : Available;
            if (highlighted) c = Color.Lerp(c, Color.white, 0.5f);
            MaterialLibrary.SetColor(disc, c);
            MaterialLibrary.SetColor(beam, new Color(c.r, c.g, c.b, highlighted ? 0.45f : 0.22f));
        }

        void Update()
        {
            if (disc == null) return;
            // 1 Hz breathing (+-5 %), and 10 % larger while gazed (eased)
            gazeScale = Mathf.Lerp(gazeScale, highlighted ? 1f + GazeGrow : 1f, Ease.Damp(14f, Time.unscaledDeltaTime));
            float s = (1f + BreathAmount * Mathf.Sin(Time.unscaledTime * (2f * Mathf.PI * BreathHz))) * gazeScale;
            disc.transform.localScale = new Vector3(discBase.x * s, discBase.y, discBase.z * s);
            if (beam != null) beam.transform.localScale = new Vector3(beamBase.x * s, beamBase.y, beamBase.z * s);
        }
    }

    public class Button3D : GazeTarget
    {
        Renderer back;
        TextMesh label;
        Color color;
        bool highlighted;

        public static Button3D Create(Transform parent, string name, string text, Vector3 localPos, Vector2 size, Color color, MaterialLibrary lib)
        {
            var go = MaterialLibrary.CreateQuad();
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            Object.Destroy(go.GetComponent<MeshCollider>());
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(1, 1, 0.05f);
            var b = go.AddComponent<Button3D>();
            b.back = go.GetComponent<Renderer>();
            b.back.sharedMaterial = lib.overlay;
            b.back.sortingOrder = 5;
            b.color = color;
            // label is a sibling-level child with unit scale so text size is independent of the button size
            var holder = new GameObject(name + "_Label").transform;
            holder.SetParent(parent, false);
            holder.localPosition = localPos + new Vector3(0, 0, -0.005f);
            b.label = UiText.Crisp(MaterialLibrary.MakeText(holder, "Text", text, Vector3.zero, Mathf.Min(0.06f, size.y * 0.42f), Color.white));
            b.onHighlight = h => { b.highlighted = h; b.Refresh(); };
            b.Refresh();
            return b;
        }

        public void SetText(string t) { if (label != null) label.text = t; }

        public void SetVisible(bool v)
        {
            gameObject.SetActive(v);
            if (label != null) label.transform.parent.gameObject.SetActive(v);
        }

        void Refresh()
        {
            var c = highlighted ? Color.Lerp(color, Color.white, 0.35f) : color;
            MaterialLibrary.SetColor(back, c);
        }
    }

    /// <summary>
    /// Buttons that sit low in front of the participant and follow body yaw lazily, so they can be
    /// reached by looking down (head-locked buttons cannot be gazed at).
    /// Default placement: about 0.85 m from the eyes, 40 degrees below the horizon, tilted to face the
    /// eyes. The 0.1 m buttons then cover roughly 37-43 degrees down, so looking straight ahead in the
    /// 70-degree desktop view (bottom edge 35 degrees down) they are fully out of view rather than cut
    /// in half, and looking down 30 degrees shows them whole.
    /// </summary>
    public class BeltFollower : MonoBehaviour
    {
        public Transform head;
        public float distance = 0.65f;
        public float drop = 0.55f;
        public float followAngle = 35f;
        float yaw;

        public void SnapNow()
        {
            if (head == null) return;
            yaw = head.eulerAngles.y;
            Place();
        }

        void LateUpdate()
        {
            if (head == null) return;
            float headYaw = head.eulerAngles.y;
            // follow only when the participant has turned away; looking down does not move the belt
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, headYaw)) > followAngle)
                yaw = Mathf.MoveTowardsAngle(yaw, headYaw, 120f * Time.unscaledDeltaTime);
            Place();
        }

        void Place()
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            transform.position = head.position + rot * new Vector3(0, -drop, distance);
            // tilt the belt so its face is perpendicular to the line of sight from the eyes
            float tilt = Mathf.Atan2(drop, Mathf.Max(0.01f, distance)) * Mathf.Rad2Deg;
            transform.rotation = rot * Quaternion.Euler(tilt, 0, 0);
        }
    }

    /// <summary>
    /// Sharper TextMesh labels without TextMesh Pro: render the glyphs from a large font size and
    /// shrink characterSize by the same factor, so the world size is unchanged but the glyph atlas
    /// has more pixels per letter. Idempotent (a label already at CrispFontSize is left alone).
    /// </summary>
    public static class UiText
    {
        public const int CrispFontSize = 128;

        public static TextMesh Crisp(TextMesh tm)
        {
            if (tm == null) return null;
            int from = tm.fontSize > 0 ? tm.fontSize : 64;
            if (from != CrispFontSize)
            {
                tm.characterSize *= (float)from / CrispFontSize;
                tm.fontSize = CrispFontSize;
            }
            return tm;
        }
    }
}
