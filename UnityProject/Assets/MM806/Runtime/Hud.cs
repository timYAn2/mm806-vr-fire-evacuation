// Head-locked text: timer, alarm banner, instruction line and the gaze hint.
// Kept small and inside the central field of view so it stays readable through cheap lenses.
using UnityEngine;

namespace MM806.Runtime
{
    public class Hud : MonoBehaviour
    {
        TextMesh timer, banner, message, gazeHint, caption;
        float bannerUntil;
        bool alarmBlink;
        float toastUntil;
        string baseMessage = "";

        public void Build(Transform head)
        {
            var root = new GameObject("HUD").transform;
            root.SetParent(head, false);
            root.localPosition = new Vector3(0, 0, 1.6f);
            timer = MaterialLibrary.MakeText(root, "Timer", "", new Vector3(0, 0.42f, 0), 0.06f, Color.white);
            banner = MaterialLibrary.MakeText(root, "Banner", "", new Vector3(0, 0.30f, 0), 0.09f, new Color(1f, 0.25f, 0.2f));
            message = MaterialLibrary.MakeText(root, "Message", "", new Vector3(0, -0.30f, 0), 0.05f, Color.white);
            gazeHint = MaterialLibrary.MakeText(root, "GazeHint", "", new Vector3(0, -0.09f, 0), 0.04f, new Color(0.75f, 0.95f, 1f));
            caption = MaterialLibrary.MakeText(root, "Caption", "", new Vector3(-0.78f, 0.64f, 0), 0.042f, new Color(1f, 0.92f, 0.55f), TextAnchor.UpperLeft, TextAlignment.Left);
        }

        bool suppressed;
        string timerText = "";

        public void SetTimer(string s)
        {
            timerText = s ?? "";
            if (timer != null) timer.text = suppressed ? "" : timerText;
        }

        /// <summary>Hides timer and alarm banner while the map is open so they never overlap it.</summary>
        public void SetSuppressed(bool on)
        {
            suppressed = on;
            if (timer != null) timer.text = on ? "" : timerText;
            if (on && banner != null) banner.text = "";
        }

        public void SetMessage(string s)
        {
            baseMessage = s ?? "";
            if (Time.unscaledTime >= toastUntil && message != null) message.text = baseMessage;
        }

        /// <summary>Short feedback line ("The door is closed") that falls back to the instruction afterwards.</summary>
        public void Toast(string s, float seconds = 2.5f)
        {
            toastUntil = Time.unscaledTime + seconds;
            if (message != null) message.text = s;
        }

        /// <summary>Narration line for recorded demos (top-left); empty in normal use.</summary>
        public void SetCaption(string s) { if (caption != null) caption.text = s ?? ""; }

        public void SetGazeHint(string s) { if (gazeHint != null && gazeHint.text != s) gazeHint.text = s; }

        public void SetAlarm(bool on) { alarmBlink = on; if (!on && banner != null) banner.text = ""; }

        public void Flash(string s, float seconds)
        {
            bannerUntil = Time.unscaledTime + seconds;
            if (banner != null) banner.text = s;
        }

        void Update()
        {
            if (message != null && Time.unscaledTime >= toastUntil && message.text != baseMessage) message.text = baseMessage;
            if (banner == null) return;
            if (suppressed) { if (banner.text.Length > 0) banner.text = ""; }
            else if (alarmBlink) banner.text = (Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f) ? "FIRE ALARM" : "";
            else if (bannerUntil > 0 && Time.unscaledTime > bannerUntil) { banner.text = ""; bannerUntil = 0; }
        }
    }
}
