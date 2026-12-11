// Head-locked text: timer, alarm banner, instruction line and the gaze hint.
// The HUD sits 1.8 m in front of the eyes. Timer and alarm banner are stacked in the upper field
// of view (about 18 and 14 degrees up) so they never cover the screen centre or each other; the
// instruction line sits about 11 degrees down, above the belt buttons.
// Text is only pushed to the TextMesh when it changes (TextMesh.text reads allocate and writes
// rebuild the mesh), and the countdown string is built once per displayed second.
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
        string baseMessage = "";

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

        /// <summary>Short feedback line ("The door is closed") that falls back to the instruction afterwards.</summary>
        public void Toast(string s, float seconds = 2.5f)
        {
            toastUntil = Time.unscaledTime + seconds;
            Show(message, ref messageShown, s);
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
            if (banner == null) return;
            if (suppressed) Show(banner, ref bannerShown, "");
            else if (alarmBlink) Show(banner, ref bannerShown, Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f ? AlarmText : "");
            else if (bannerUntil > 0 && Time.unscaledTime > bannerUntil) { Show(banner, ref bannerShown, ""); bannerUntil = 0; }
        }
    }
}
