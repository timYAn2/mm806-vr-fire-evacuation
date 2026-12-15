// Editor-only recorded demo (MM806 > 8. Record Demo Video). Unlike ScriptedWalkthrough it keeps the real
// gaze interaction ON: the head turns smoothly toward each target and the gaze dwell ring triggers it,
// exactly as a participant would. Two rounds on the two-junction house: no-map (wrong branch toward the
// fire, STAY LOW, blocked by fire, hot door at J2, recovery through the mudroom) and map (map at J1, correct
// route, headset stereo view outside). Frames + audio go to <repo>/docs/demo/.
//
// Narration: captions and spoken lines come from docs/demo/narration/lines.tsv (id, caption, spoken).
// If docs/demo/narration/durations.csv (id, seconds) exists, each line waits for the previous clip to end,
// so the voice-over never overlaps; otherwise the length is estimated from the word count. The time each
// line starts is written to docs/demo/narration/narration_times.csv for tools/narrate_demo.py.
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace MM806.Runtime
{
    public class DemoWalkthrough : MonoBehaviour
    {
        public float demoTimeLimitS = 210f;   // room for the narration; the study default stays in the layout

        EvacuationGame game;
        PlayerRig rig;
        Hud hud;
        DemoRecorder rec;
        string outDir, narrDir;
        float recStart, busyUntil;
        readonly Dictionary<string, string> captions = new Dictionary<string, string>();
        readonly Dictionary<string, float> lengths = new Dictionary<string, float>();
        readonly StringBuilder said = new StringBuilder("id,t_seconds\n");

        IEnumerator Start()
        {
            game = GetComponent<EvacuationGame>();
            game.sessionIdPrefix = "AUTO-DEMO-S";
            game.timeLimitS = demoTimeLimitS;
            rig = game.Rig;
            hud = rig.GetComponent<Hud>();
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "docs", "demo"));
            narrDir = Path.Combine(outDir, "narration");
            Directory.CreateDirectory(outDir);
            LoadNarration();
            yield return new WaitForSecondsRealtime(1.5f);
            rec = gameObject.AddComponent<DemoRecorder>();
            rec.Begin(outDir, rig.GetComponentInChildren<AudioListener>());
            recStart = Time.realtimeSinceStartup;
            busyUntil = recStart;

            yield return Say("intro");
            yield return WaitSpeech();

            // ---------------- Round 1: no map
            yield return Say("facil");
            game.AutomationShowFacilitator(true);
            yield return Wait(1.0f);
            yield return GazeAt(Find("CondNoMap"));
            yield return Say("start");
            yield return GazeAt(Find("Start"));
            yield return Tutorial(false);
            yield return EvacuateNoMap();
            yield return Say("end1");
            yield return WaitSpeech();
            yield return Wait(1.0f);
            yield return GazeAt(Find("Restart"));
            yield return Wait(1.0f);

            // ---------------- Round 2: map
            yield return Say("round2");
            game.AutomationShowFacilitator(true);
            yield return Wait(1.0f);
            yield return GazeAt(Find("CondMap"));
            yield return GazeAt(Find("Start"));
            yield return Tutorial(true);
            yield return EvacuateWithMap();
            yield return Say("end2");
            yield return WaitSpeech();
            yield return Wait(1.5f);
            yield return Finish();
        }

        bool finishing;

        void Update()
        {
            // the gaze stopped working (3 targets in a row): stop early so the log shows why
            if (failures >= 3 && !finishing)
            {
                Debug.LogError("[MM806][DEMO] 3 gaze targets in a row did not fire; stopping the recording");
                StopAllCoroutines();
                StartCoroutine(Finish());
            }
        }

        IEnumerator Finish()
        {
            finishing = true;
            yield return rec.End();
            Directory.CreateDirectory(narrDir);
            File.WriteAllText(Path.Combine(narrDir, "narration_times.csv"), said.ToString());
            File.WriteAllText(Path.Combine(outDir, "demo_sessions.txt"), "demo logs are in Application.persistentDataPath/MM806_sessions (AUTO-DEMO-S*)\n");
            Debug.Log("[MM806][DEMO] recorded to " + outDir);
            UnityEditor.EditorApplication.isPlaying = false;
            if (UnityEditor.SessionState.GetBool("MM806_ExitAfterDemo", false))
            {
                UnityEditor.SessionState.SetBool("MM806_ExitAfterDemo", false);
                UnityEditor.SessionState.SetBool("MM806_WalkthroughFailed", false);
                UnityEditor.SessionState.SetBool("MM806_ExitNow", true);   // MM806Menu exits once back in edit mode
            }
        }

        // ------------------------------------------------------------------ narration
        void LoadNarration()
        {
            string lines = Path.Combine(narrDir, "lines.tsv");
            if (File.Exists(lines))
                foreach (var l in File.ReadAllLines(lines))
                {
                    var p = l.Split('\t');
                    if (p.Length < 3 || p[0] == "id") continue;
                    captions[p[0]] = p[1];
                    if (!lengths.ContainsKey(p[0])) lengths[p[0]] = 0.4f * p[2].Split(' ').Length + 0.5f;   // ~150 wpm estimate
                }
            string dur = Path.Combine(narrDir, "durations.csv");
            if (File.Exists(dur))
                foreach (var l in File.ReadAllLines(dur))
                {
                    var p = l.Split(',');
                    float s;
                    if (p.Length >= 2 && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out s)) lengths[p[0]] = s;
                }
            else Debug.LogWarning("[MM806][DEMO] no narration/durations.csv: line lengths are estimated");
        }

        /// <summary>Waits for the previous line to finish, then shows this caption and marks the voice start.</summary>
        IEnumerator Say(string id)
        {
            yield return WaitSpeech();
            string cap;
            hud.SetCaption(captions.TryGetValue(id, out cap) ? cap : id);
            float now = Time.realtimeSinceStartup;
            said.Append(id).Append(',').Append((now - recStart).ToString("0.000", CultureInfo.InvariantCulture)).Append('\n');
            float len;
            busyUntil = now + (lengths.TryGetValue(id, out len) ? len : 3f) + 0.35f;
        }

        IEnumerator WaitSpeech()
        {
            while (Time.realtimeSinceStartup < busyUntil) yield return null;
        }

        // ------------------------------------------------------------------ helpers
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        int failures;
        static string PathOf(Transform t) { return t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name; }

        GazeTarget Find(string name)
        {
            GazeTarget any = null;
            foreach (var g in Resources.FindObjectsOfTypeAll<GazeTarget>())
            {
                if (g.name != name || !g.gameObject.scene.IsValid()) continue;
                if (g.gameObject.activeInHierarchy) return g;
                any = g;
            }
            if (any == null) Debug.LogWarning("[MM806][DEMO] target not found: " + name);
            return any;
        }

        IEnumerator Look(Vector3 world, float seconds)
        {
            var dir = world - rig.Head.position;
            float worldYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg;
            float y0 = rig.LookYaw, p0 = rig.LookPitch;
            float y1 = y0 + Mathf.DeltaAngle(rig.transform.eulerAngles.y + y0, worldYaw);
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / seconds);
                rig.SetLook(Mathf.Lerp(y0, y1, k), Mathf.Lerp(p0, pitch, k));
                yield return null;
            }
            rig.SetLook(y1, pitch);
        }

        Vector3 AimPoint(GazeTarget t)
        {
            var c = t.GetComponent<Collider>();
            if (t is TeleportMarker) return t.transform.position + Vector3.up * 0.62f;   // top of the 0.7 m trigger: look over the belt
            return c != null ? c.bounds.center : t.transform.position;
        }

        Vector3 MarkerEye(string node) { return game.House.markers[node].transform.position + Vector3.up * 1.2f; }

        /// <summary>Turn toward a target and keep looking until the real gaze dwell fires.</summary>
        IEnumerator GazeAt(GazeTarget t, float extraWait = 0.6f)
        {
            if (t == null) yield break;
            bool fired = false;
            var previous = t.onActivate;
            t.onActivate = () => { fired = true; if (previous != null) previous(); };
            yield return Look(AimPoint(t), 0.8f);
            float until = Time.realtimeSinceStartup + 5f;
            while (!fired && Time.realtimeSinceStartup < until)
            {
                rig.SetLook(rig.LookYaw, rig.LookPitch);   // hold still on the target while the ring fills
                if (t != game.ExitButton && GazeOnExit()) rig.SetLook(rig.LookYaw, rig.LookPitch - 4f);   // never dwell on EXIT
                yield return null;
            }
            t.onActivate = previous;
            if (!fired)
            {
                failures++;
                RaycastHit h;
                bool any = Physics.Raycast(rig.Head.position, rig.Head.forward, out h, 30f, ~0, QueryTriggerInteraction.Collide);
                Debug.LogWarning(string.Format(CultureInfo.InvariantCulture,
                    "[MM806][DEMO] dwell did not fire on {0} (step {1}) | ray hit: {2} | target interactable={3} active={4} | head {5} fwd {6} aim {7} | low={8} moving={9}",
                    PathOf(t.transform), game.TutorialStepNow, any ? PathOf(h.collider.transform) + " @" + h.distance.ToString("0.00") : "nothing",
                    t.interactable, t.isActiveAndEnabled, rig.Head.position, rig.Head.forward, AimPoint(t), rig.IsLow, rig.IsMoving));
            }
            else failures = 0;
            yield return Wait(extraWait);
        }

        bool GazeOnExit()
        {
            RaycastHit h;
            if (!Physics.Raycast(rig.Head.position, rig.Head.forward, out h, 30f, ~0, QueryTriggerInteraction.Collide)) return false;
            return h.collider.GetComponentInParent<GazeTarget>() == game.ExitButton;
        }

        /// <summary>Rest the gaze on a closed door without opening it (hot doors need a 3 s dwell).</summary>
        IEnumerator Feel(string doorId, float hold)
        {
            yield return Look(AimPoint(game.House.doors[doorId]), 0.8f);
            yield return Wait(hold);
        }

        /// <summary>Belt or panel button: press it, then look up level at once, so the gaze never rests on the
        /// EXIT belt button (a 3 s dwell there quits the round), e.g. when the belt re-snaps at the alarm.</summary>
        IEnumerator Press(GazeTarget b, float hold)
        {
            yield return GazeAt(b, 0.15f);
            var f = rig.Head.forward; f.y = 0;
            yield return Look(rig.Head.position + f.normalized * 3f, 0.4f);
            yield return Wait(hold);
        }

        IEnumerator Move(string node, float extra = 0.7f) { yield return GazeAt(game.House.markers[node], extra); }
        IEnumerator Door(string id) { yield return GazeAt(game.House.doors[id], 0.6f); }

        IEnumerator LookAround()
        {
            var p = rig.Head.position;
            yield return Look(p + new Vector3(-2f, 0.2f, 1.5f), 1.4f);
            yield return Look(p + new Vector3(1.5f, 0.1f, 2f), 1.6f);
            yield return Look(p + new Vector3(2f, 0f, -1.5f), 1.6f);
            yield return Look(p + new Vector3(-2f, 0f, -0.5f), 1.6f);
            float until = Time.realtimeSinceStartup + 11f;      // the step also ends by itself after 10 s
            while (game.TutorialStepNow == "look_around" && Time.realtimeSinceStartup < until) yield return null;
        }

        IEnumerator LookLevel()
        {
            // level the head so the end screen (placed level in front) and the captions line up
            var f = rig.Head.forward; f.y = 0;
            yield return Look(rig.Head.position + f.normalized * 3f, 0.5f);
            yield return Wait(0.6f);
        }

        IEnumerator Tutorial(bool withMap)
        {
            yield return Say(withMap ? "tut2" : "tut_look");
            yield return LookAround();
            yield return Wait(0.3f);
            if (!withMap) yield return Say("tut_move");
            yield return Move("N00");
            if (!withMap) yield return Say("tut_door");
            yield return Door("D_CLOSET");
            if (!withMap) yield return Say("tut_low");
            yield return Press(game.StayLowButton, 1.2f);
            yield return Press(game.StayLowButton, 0.6f);
            if (withMap)
            {
                yield return Press(game.MapButton, 2.5f);   // practice map
                yield return Press(game.MapButton, 0.6f);
            }
            if (!withMap) yield return Say("tut_ready");
            yield return Move("N01");
            yield return Press(game.ReadyButton, 0.2f);
            if (!withMap) yield return Say("alarm");
            yield return Wait(2.6f);                         // alarm after 2 s
        }

        IEnumerator EvacuateNoMap()
        {
            yield return Say("bedroom");
            yield return Move("N02");
            yield return Door("D_BED");
            yield return Move("N03", 0.4f);
            yield return Say("j1");
            yield return Look(MarkerEye("N08"), 1.2f);       // west: kitchen
            yield return Wait(1.2f);
            yield return Look(MarkerEye("N04"), 1.2f);       // south: smoke and glow
            yield return Wait(1.0f);
            yield return Say("wrong");
            yield return Move("N04", 1.0f);                   // wrong_branch (route error)
            yield return Say("stay_low");
            yield return Press(game.StayLowButton, 1.5f);
            yield return Press(game.StayLowButton, 0.6f);
            yield return Move("N05", 0.6f);
            yield return Say("fire");
            yield return Look(MarkerEye("N07"), 1.2f);
            yield return Wait(2.0f);
            yield return Say("blocked");
            yield return Move("N07", 1.8f);                   // refused by the fire (route error)
            yield return Say("turn_back");
            yield return Move("N04");
            yield return Move("N03");
            yield return Move("N08", 0.6f);
            yield return Say("j2");
            yield return WaitSpeech();
            yield return Say("hot");
            yield return Feel("D_KL", 1.8f);                  // hot door: warning only, never an error
            yield return Look(MarkerEye("N08"), 0.6f);        // look away before the 3 s dwell
            yield return Say("mud");
            yield return Door("D_MUD");
            yield return Move("N09");
            yield return Door("D_BACK");
            yield return Move("N10");
            yield return Say("outside");
            yield return Move("N11");
            yield return Move("N12");
            yield return Move("N13");
            yield return Move("N14", 0.2f);
            yield return LookLevel();
        }

        IEnumerator EvacuateWithMap()
        {
            yield return Move("N02");
            yield return Door("D_BED");
            yield return Move("N03", 0.4f);
            yield return Say("map");
            yield return Press(game.MapButton, 4.0f);
            yield return Press(game.MapButton, 0.6f);
            yield return Say("correct");
            yield return Move("N08");
            yield return Door("D_MUD");
            yield return Move("N09");
            yield return Door("D_BACK");
            yield return Move("N10");
            yield return Move("N11");
            yield return Say("stereo");
            rig.SetStereo(true);
            yield return Move("N12");
            yield return Move("N13");
            yield return WaitSpeech();
            rig.SetStereo(false);
            yield return Move("N14", 0.2f);
            yield return LookLevel();
        }
    }
}
#endif
