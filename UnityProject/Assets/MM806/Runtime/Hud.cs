// Head-locked text: timer, alarm banner, instruction line and the gaze hint.
// The HUD sits 1.8 m in front of the eyes. Timer and alarm banner are stacked in the upper field
// of view (about 18 and 14 degrees up) so they never cover the screen centre or each other; the
// instruction line sits about 11 degrees down, above the belt buttons.
// Text is only pushed to the TextMesh when it changes (TextMesh.text reads allocate and writes
// rebuild the mesh), and the countdown string is built once per displayed second.
// Polish: toasts fade in and out (alpha through the text renderer's property block, so no mesh
// rebuild); FlashEdge pulses a soft coloured ring at the view edge once; SetSmokeEdge darkens the
// view edge (smoothed over 0.5 s). Both rings sit 1 m in front of the eyes, so they fuse in stereo.
using UnityEngine;

namespace MM806.Runtime
{
    public class Hud : MonoBehaviour
    {
        const float Depth = 1.8f;
        const string AlarmText = "FIRE ALARM";

        TextMesh timer, banner, message, gazeHint, caption;
        float bannerUntil;
        bool alarmBlink;
        float toastUntil;
        float toastStart = -10f;
        bool toastActive;
        float messageAlpha = -1f;
        MeshRenderer messageRenderer;
        const float ToastFadeIn = 0.15f, ToastFadeOut = 0.25f, MessageFadeIn = 0.15f;
        string baseMessage = "";

        // edge effects
        Renderer smokeEdge, flashEdge;
        float smokeTarget, smokeAmount, smokeShown = -1f;
        Color flashColor = Color.red;
        float flashStart = -10f, flashSeconds, flashShown = -1f;
        const float SmokeSmoothSeconds = 0.5f, SmokeMaxAlpha = 0.8f, FlashMaxAlpha = 0.55f;
        static readonly Color SmokeTint = new Color(0.06f, 0.055f, 0.05f, 1f);
        static Mesh smokeMesh, flashMesh;

        // what each TextMesh currently shows (never read TextMesh.text: it allocates)
        string timerShown = "", bannerShown = "", messageShown = "", hintShown = "", captionShown = "";

        public void Build(Transform head)
        {
            var root = new GameObject("HUD").transform;
            root.SetParent(head, false);
            root.localPosition = new Vector3(0, 0, Depth);
            timer = UiText.Crisp(MaterialLibrary.MakeText(root, "Timer", "", new Vector3(0, 0.60f, 0), 0.068f, Color.white));
            banner = UiText.Crisp(MaterialLibrary.MakeText(root, "Banner", "", new Vector3(0, 0.46f, 0), 0.10f, new Color(1f, 0.25f, 0.2f)));
            message = UiText.Crisp(MaterialLibrary.MakeText(root, "Message", "", new Vector3(0, -0.34f, 0), 0.056f, Color.white));
            gazeHint = UiText.Crisp(MaterialLibrary.MakeText(root, "GazeHint", "", new Vector3(0, -0.11f, 0), 0.045f, new Color(0.75f, 0.95f, 1f)));
            caption = UiText.Crisp(MaterialLibrary.MakeText(root, "Caption", "", new Vector3(-0.88f, 0.80f, 0), 0.047f, new Color(1f, 0.92f, 0.55f), TextAnchor.UpperLeft, TextAlignment.Left));

            // edge rings 1 m in front of the eyes; the centre ~20 degrees stays clear
            if (smokeMesh == null) smokeMesh = EdgeRingMesh.Build("MM806_SmokeEdge", 0.36f, 0.9f, 4f);
            if (flashMesh == null) flashMesh = EdgeRingMesh.Build("MM806_FlashEdge", 0.42f, 0.95f, 4f);
            smokeEdge = EdgeRingMesh.Create(head, "SmokeEdge", smokeMesh, 1f, 80);
            flashEdge = EdgeRingMesh.Create(head, "FlashEdge", flashMesh, 1f, 81);
        }

        /// <summary>One soft pulse of colour at the edge of the view (e.g. red when the fire blocks the way).</summary>
        public void FlashEdge(Color c, float seconds)
        {
            flashColor = c;
            flashSeconds = Mathf.Max(0.1f, seconds);
            flashStart = Time.unscaledTime;
            flashShown = -1f;
        }

        /// <summary>Edge darkening for thick smoke, 0..1; the shown value follows over about 0.5 s.</summary>
        public void SetSmokeEdge(float amount01) { smokeTarget = Mathf.Clamp01(amount01); }

        void UpdateEdges(float dt)
        {
            smokeAmount = Mathf.MoveTowards(smokeAmount, smokeTarget, dt / SmokeSmoothSeconds);
            float sa = SmokeMaxAlpha * Ease.InOutSine(smokeAmount);
            if (smokeEdge != null && !Mathf.Approximately(sa, smokeShown))
            {
                smokeShown = sa;
                smokeEdge.enabled = sa > 0.002f;
                if (smokeEdge.enabled) MaterialLibrary.SetColor(smokeEdge, new Color(SmokeTint.r, SmokeTint.g, SmokeTint.b, sa));
            }

            float fa = 0f;
            float ft = Time.unscaledTime - flashStart;
            if (ft >= 0f && ft < flashSeconds)
            {
                // fast attack (first 20 %), slow release: a single soft pulse, no strobe
                float k = ft / flashSeconds;
                fa = k < 0.2f ? Ease.OutSine(k / 0.2f) : 1f - Ease.InOutSine((k - 0.2f) / 0.8f);
                fa *= FlashMaxAlpha * flashColor.a;
            }
            if (flashEdge != null && !Mathf.Approximately(fa, flashShown))
            {
                flashShown = fa;
                flashEdge.enabled = fa > 0.002f;
                if (flashEdge.enabled) MaterialLibrary.SetColor(flashEdge, new Color(flashColor.r, flashColor.g, flashColor.b, fa));
            }
        }

        void SetMessageAlpha(float a)
        {
            if (message == null || Mathf.Approximately(a, messageAlpha)) return;
            messageAlpha = a;
            // OverlayText multiplies the vertex colour by _Color: tint alpha only, keep TextMesh.color
            if (messageRenderer == null) messageRenderer = message.GetComponent<MeshRenderer>();
            MaterialLibrary.SetColor(messageRenderer, new Color(1f, 1f, 1f, a));
        }

        static void Show(TextMesh tm, ref string shown, string s)
        {
            if (s == null) s = "";
            if (tm == null || string.Equals(shown, s)) return;
            shown = s;
            tm.text = s;
        }

        bool suppressed;
        string timerText = "";
        int timerSecond = int.MinValue;

        public void SetTimer(string s)
        {
            timerSecond = int.MinValue;
            ApplyTimer(s);
        }

        /// <summary>
        /// Allocation-free countdown: the "m:ss" string is rebuilt only when the displayed second
        /// changes. Prefer this to SetTimer(string.Format(...)) every frame.
        /// </summary>
        public void SetTimerSeconds(double remainingSeconds)
        {
            int sec = remainingSeconds > 0 ? (int)remainingSeconds : 0;
            if (sec == timerSecond) return;
            timerSecond = sec;
            ApplyTimer(FormatClock(sec));
        }

        /// <summary>"m:ss" for a whole number of seconds (same format the game used before).</summary>
        public static string FormatClock(int seconds)
        {
            if (seconds < 0) seconds = 0;
            return string.Format("{0}:{1:00}", seconds / 60, seconds % 60);
        }

        void ApplyTimer(string s)
        {
            timerText = s ?? "";
            Show(timer, ref timerShown, suppressed ? "" : timerText);
        }

        /// <summary>Hides timer and alarm banner while the map is open so they never overlap it.</summary>
        public void SetSuppressed(bool on)
        {
            if (suppressed == on) return;
            suppressed = on;
            Show(timer, ref timerShown, on ? "" : timerText);
            if (on) Show(banner, ref bannerShown, "");
        }

        public void SetMessage(string s)
        {
            baseMessage = s ?? "";
            if (Time.unscaledTime >= toastUntil) Show(message, ref messageShown, baseMessage);
        }

        /// <summary>Short feedback line ("The door is closed") that falls back to the instruction afterwards.
        /// The toast fades in over 0.15 s and out over 0.25 s; the instruction then fades back in.</summary>
        public void Toast(string s, float seconds = 2.5f)
        {
            toastStart = Time.unscaledTime;
            toastUntil = toastStart + seconds;
            toastActive = seconds > 0f && !string.IsNullOrEmpty(s);
            Show(message, ref messageShown, s);
            if (toastActive) SetMessageAlpha(0f);
        }

        void UpdateMessageFade(float now)
        {
            if (now < toastUntil && toastActive)
            {
                float len = toastUntil - toastStart;
                float fin = Mathf.Min(ToastFadeIn, len * 0.3f), fout = Mathf.Min(ToastFadeOut, len * 0.4f);
                float a = Mathf.Min(fin > 0f ? (now - toastStart) / fin : 1f, fout > 0f ? (toastUntil - now) / fout : 1f);
                SetMessageAlpha(Ease.OutSine(Mathf.Clamp01(a)));
            }
            else
            {
                // instruction line: fade back in after a toast, otherwise fully visible
                float a = toastActive ? Mathf.Clamp01((now - toastUntil) / MessageFadeIn) : 1f;
                if (a >= 1f) toastActive = false;
                SetMessageAlpha(a);
            }
        }

        /// <summary>Narration line for recorded demos (top-left); empty in normal use.</summary>
        public void SetCaption(string s) { Show(caption, ref captionShown, s); }

        public void SetGazeHint(string s) { Show(gazeHint, ref hintShown, s); }

        public void SetAlarm(bool on) { alarmBlink = on; if (!on) Show(banner, ref bannerShown, ""); }

        public void Flash(string s, float seconds)
        {
            bannerUntil = Time.unscaledTime + seconds;
            Show(banner, ref bannerShown, s);
        }

        void Update()
        {
            if (Time.unscaledTime >= toastUntil) Show(message, ref messageShown, baseMessage);
            UpdateMessageFade(Time.unscaledTime);
            UpdateEdges(Time.unscaledDeltaTime);
            if (banner == null) return;
            if (suppressed) Show(banner, ref bannerShown, "");
            else if (alarmBlink) Show(banner, ref bannerShown, Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f ? AlarmText : "");
            else if (bannerUntil > 0 && Time.unscaledTime > bannerUntil) { Show(banner, ref bannerShown, ""); bannerUntil = 0; }
        }
    }
}
