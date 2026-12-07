// Editor-only capture of the Game view (JPEG frames at ~30 fps with timestamps) and of the mixed audio
// output (WAV), so a demo run can be turned into a video with ffmpeg. Used by DemoWalkthrough.
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace MM806.Runtime
{
    public class DemoRecorder : MonoBehaviour
    {
        public int width = 1280;
        public float fps = 30f;
        string dir;
        RenderTexture full, small;
        Texture2D cpu;
        float t0, next;
        int requested, written;
        bool recording;
        readonly List<string> timeline = new List<string>();
        AudioTap tap;

        public bool Recording { get { return recording; } }

        public void Begin(string outDir, AudioListener listener)
        {
            dir = outDir;
            Directory.CreateDirectory(Path.Combine(dir, "frames"));
            foreach (var f in Directory.GetFiles(Path.Combine(dir, "frames"), "*.jpg")) File.Delete(f);
            int h = Mathf.RoundToInt(width * Screen.height / (float)Screen.width / 2f) * 2;
            full = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            small = new RenderTexture(width, h, 0, RenderTextureFormat.ARGB32);
            cpu = new Texture2D(width, h, TextureFormat.RGBA32, false);
            tap = listener.gameObject.GetComponent<AudioTap>() ?? listener.gameObject.AddComponent<AudioTap>();
            t0 = Time.realtimeSinceStartup;
            next = 0f;
            recording = true;
            tap.StartTap();
            StartCoroutine(Capture());
        }

        IEnumerator Capture()
        {
            var eof = new WaitForEndOfFrame();
            while (recording)
            {
                yield return eof;
                float t = Time.realtimeSinceStartup - t0;
                if (t < next) continue;
                next += 1f / fps;
                if (next < t) next = t + 1f / fps;   // fell behind: drop, keep timestamps honest
                ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
                Graphics.Blit(full, small);
                int idx = requested++;
                float stamp = t;
                AsyncGPUReadback.Request(small, 0, TextureFormat.RGBA32, req =>
                {
                    if (req.hasError || cpu == null) return;
                    cpu.LoadRawTextureData(req.GetData<byte>());
                    cpu.Apply(false);
                    File.WriteAllBytes(Path.Combine(dir, "frames", "f_" + idx.ToString("00000") + ".jpg"), cpu.EncodeToJPG(88));
                    lock (timeline) timeline.Add(idx + "," + stamp.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));
                    written++;
                });
            }
        }

        public IEnumerator End()
        {
            recording = false;
            tap.StopTap(Path.Combine(dir, "audio.wav"));
            float until = Time.realtimeSinceStartup + 5f;
            while (written < requested && Time.realtimeSinceStartup < until) yield return null;
            var sb = new StringBuilder();
            sb.AppendLine("# frame_index,t_seconds  uv_starts_at_top=" + SystemInfo.graphicsUVStartsAtTop + " size=" + small.width + "x" + small.height);
            lock (timeline) { timeline.Sort((a, b) => int.Parse(a.Split(',')[0]).CompareTo(int.Parse(b.Split(',')[0]))); foreach (var l in timeline) sb.AppendLine(l); }
            File.WriteAllText(Path.Combine(dir, "timeline.csv"), sb.ToString());
            full.Release(); small.Release();
        }
    }

    /// <summary>Copies the mixed output that reaches the AudioListener into memory and writes a 16-bit WAV.</summary>
    public class AudioTap : MonoBehaviour
    {
        readonly List<float> samples = new List<float>();
        volatile bool on;
        int channels = 2;

        public void StartTap() { lock (samples) samples.Clear(); on = true; }

        void OnAudioFilterRead(float[] data, int ch)
        {
            if (!on) return;
            channels = ch;
            lock (samples) samples.AddRange(data);
        }

        public void StopTap(string path)
        {
            on = false;
            int rate = AudioSettings.outputSampleRate;
            float[] data;
            lock (samples) data = samples.ToArray();
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int bytes = data.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)channels);
                w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (var s in data) w.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32767));
            }
        }
    }
}
#endif
