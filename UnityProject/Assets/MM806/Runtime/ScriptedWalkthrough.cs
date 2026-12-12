// Editor-only automated play-through (MM806 > 3. Play Scripted Walkthrough).
// Drives the real runtime through the SAME callbacks gaze uses (marker / door / button onActivate),
// so the house, doors, map, hazards, feedback and reset run exactly as for a participant.
// Four rounds: correct route with map, wrong branch then recovery without map, quit, timeout.
// Copies each round's CSV to <repo>/data/unity_playmode/ and saves Game-view screenshots to
// <repo>/docs/screenshots/. Exits Play mode when done. Not included in player builds.
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    public class ScriptedWalkthrough : MonoBehaviour
    {
        EvacuationGame game;
        readonly List<string> logs = new List<string>();
        readonly List<string> report = new List<string>();
        string repo, shots, dataOut;

        IEnumerator Start()
        {
            game = GetComponent<EvacuationGame>();
            game.sessionIdPrefix = "AUTO-S";   // scripted sessions are labelled as such in every log row
            // only scripted activations: the real gaze ray would otherwise also fire on whatever the camera faces
            var gaze = game.Rig.GetComponent<GazeInteractor>();
            if (gaze != null) gaze.enabled = false;
            repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            shots = Path.Combine(repo, "docs", "screenshots", "final");
            dataOut = Path.Combine(repo, "data", "unity_playmode");
            Directory.CreateDirectory(shots);
            Directory.CreateDirectory(dataOut);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("01_briefing_participant");
            game.AutomationShowFacilitator(true);
            yield return Wait(0.3f);
            yield return Shot("01a_briefing_facilitator");
            game.AutomationShowFacilitator(false);
            game.Rig.SetStereo(true);
            yield return Wait(0.5f);
            yield return Shot("stereo_01_briefing");
            game.Rig.SetStereo(false);
            yield return Wait(0.3f);

            yield return Round1MapCorrectRoute();
            yield return Restart();
            yield return Round2NoMapWrongBranch();
            yield return Restart();
            yield return Round3Quit();
            yield return Restart();
            yield return Round4Timeout();

            foreach (var p in logs)
            {
                var dst = Path.Combine(dataOut, Path.GetFileName(p));
                File.Copy(p, dst, true);
                var frames = p.Replace(".csv", "_frames.csv");
                if (File.Exists(frames)) File.Copy(frames, Path.Combine(dataOut, Path.GetFileName(frames)), true);
                var startup = p.Replace(".csv", "_startup_frames.csv");
                if (File.Exists(startup)) File.Copy(startup, Path.Combine(dataOut, Path.GetFileName(startup)), true);
                var trace = p.Replace(".csv", "_trace.csv");
                if (File.Exists(trace)) File.Copy(trace, Path.Combine(dataOut, Path.GetFileName(trace)), true);
            }
            report.Add("logs copied to " + dataOut);
            File.WriteAllLines(Path.Combine(dataOut, "walkthrough_report.txt"), report.ToArray());
            Debug.Log("[MM806][WALKTHROUGH] done\n" + string.Join("\n", report.ToArray()));
            yield return new WaitForSecondsRealtime(0.5f);
            UnityEditor.EditorApplication.isPlaying = false;
            if (UnityEditor.SessionState.GetBool("MM806_ExitAfterWalkthrough", false))
            {
                UnityEditor.SessionState.SetBool("MM806_ExitAfterWalkthrough", false);
                bool failed = report.Exists(l => l.Contains("FAIL") || l.Contains("ERROR"));
                UnityEditor.SessionState.SetBool("MM806_WalkthroughFailed", failed);
                UnityEditor.SessionState.SetBool("MM806_ExitNow", true);   // MM806Menu exits once the editor is back in edit mode
            }
        }

        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(shots, name + ".png"));
            yield return new WaitForEndOfFrame();
            yield return null;
        }

        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

        IEnumerator Gaze(GazeTarget t, float after = 0.9f)
        {
            if (t == null) { report.Add("ERROR: missing gaze target"); yield break; }
            if (!t.isActiveAndEnabled || !t.interactable) report.Add("WARN: target not interactable: " + t.name);
            if (t.onActivate != null) t.onActivate();
            yield return new WaitForSecondsRealtime(after);
        }

        IEnumerator Move(string node, float after = 0.9f) { yield return Gaze(game.House.markers[node], after); }
        IEnumerator Door(string id, float after = 0.9f) { yield return Gaze(game.House.doors[id], after); }

        /// <summary>Gaze resting on a door before the dwell completes ("touching" it).</summary>
        IEnumerator Touch(string id, float after = 0.8f)
        {
            var d = game.House.doors[id];
            if (d.onHighlight != null) { d.onHighlight(true); d.onHighlight(false); }
            yield return new WaitForSecondsRealtime(after);
        }

        void LookAt(float x, float z)
        {
            game.Rig.FaceYaw(Quaternion.LookRotation(new Vector3(x, 0, z) - game.Rig.transform.position).eulerAngles.y);
        }

        IEnumerator LookAround()
        {
            for (int i = 0; i < 40 && game.TutorialStepNow == "look_around"; i++)
            {
                game.Rig.FaceYaw(game.Rig.HeadWorldYaw + 6f);
                yield return null;
                yield return new WaitForSecondsRealtime(0.03f);
            }
        }

        IEnumerator Tutorial(bool withMap)
        {
            yield return LookAround();
            yield return Wait(0.3f);
            Expect("move", game.TutorialStepNow);
            yield return Move("N00");
            Expect("door", game.TutorialStepNow);
            yield return Door("D_CLOSET");
            Expect("low", game.TutorialStepNow);
            yield return Gaze(game.StayLowButton, 0.6f);
            yield return Gaze(game.StayLowButton, 0.6f);
            if (withMap)
            {
                Expect("map", game.TutorialStepNow);
                yield return Gaze(game.MapButton, 1.2f);
                yield return Shot("02_tutorial_practice_map");
                yield return Gaze(game.MapButton);
            }
            Expect("return", game.TutorialStepNow);
            yield return Move("N01");
            Expect("ready", game.TutorialStepNow);
            yield return Gaze(game.ReadyButton, 3.2f);   // 2 s alarm delay
            Expect("evacuation", game.InEvacuation ? "evacuation" : "not evacuating");
        }

        IEnumerator Round1MapCorrectRoute()
        {
            report.Add("Round 1: map condition, back-door route");
            game.AutomationBegin(EvacuationSession.ConditionMap);
            var log = game.LastLogPath;
            yield return Wait(0.5f);
            yield return Shot("01b_tutorial_start");
            yield return Tutorial(true);
            yield return Shot("03_alarm_bedroom");
            yield return Move("N02");
            yield return Move("N03");                       // refused: bedroom door closed
            yield return Door("D_BED");
            yield return Move("N03", 1.2f);
            yield return Shot("04_hallway_junction");
            yield return Gaze(game.MapButton, 1.2f);
            yield return Shot("05_map_during_evacuation");
            yield return Gaze(game.MapButton);
            LookAt(2.6f, 6.3f);
            yield return Wait(0.3f);
            yield return Shot("04a_J1_view_into_kitchen");
            yield return Move("N08", 1.2f);
            LookAt(2.55f, 9.0f);
            yield return Wait(0.3f);
            yield return Shot("04c_J2_kitchen_doors");
            game.Rig.SetStereo(true);
            yield return Wait(0.5f);
            yield return Shot("stereo_04c_J2_kitchen_doors");
            game.Rig.SetStereo(false);
            yield return Touch("D_MUD");
            yield return Shot("04d_touch_cool_door");
            yield return Move("N09");                       // refused: mudroom door closed
            yield return Door("D_MUD");
            yield return Move("N09");
            yield return Door("D_MUD");                     // close it behind: DOOR_CLOSED_BEHIND (never scored)
            yield return Move("N10");                       // refused: back door closed
            yield return Door("D_BACK");
            yield return Shot("06_back_door_open");
            yield return Move("N10");
            yield return Move("N11");
            yield return Move("N12");
            yield return Move("N13", 1.2f);
            yield return Shot("07_side_path");
            yield return Move("N14", 1.5f);
            yield return Shot("08_feedback_arrived");
            Finish(log, "arrived", 0);
        }

        IEnumerator Round2NoMapWrongBranch()
        {
            report.Add("Round 2: no-map condition, fire side first, laundry dead end, then back door");
            game.AutomationBegin(EvacuationSession.ConditionNoMap);
            var log = game.LastLogPath;
            yield return Tutorial(false);
            yield return Move("N02");
            yield return Door("D_BED");
            yield return Move("N03");
            yield return Move("N04", 1.2f);
            yield return Shot("09_hallway_south_smoke");
            yield return Gaze(game.StayLowButton, 0.8f);    // STAY LOW: eyes at 0.9 m, less fog
            yield return Shot("09a_stay_low_in_smoke");
            yield return Gaze(game.StayLowButton, 0.5f);
            yield return Move("N05", 1.5f);
            game.Rig.FaceYaw(Quaternion.LookRotation(new Vector3(2.6f, 0, 1.9f) - game.Rig.transform.position).eulerAngles.y);
            yield return Wait(0.5f);
            yield return Shot("10_living_room_fire");
            var hz = game.GetComponentInChildren<HazardEffects>();
            if (hz != null) report.Add("  particles at the fire: " + hz.DebugSummary());
            yield return Move("N07", 1.2f);                 // blocked by fire -> route error
            yield return Shot("11_blocked_by_fire");
            yield return Move("N07");                       // same stay -> not counted again
            yield return Move("N04");
            yield return Move("N03");
            yield return Move("N08");
            LookAt(2.45f, 5.0f);
            yield return Touch("D_KL");                     // hot door: warning, never an error
            yield return Shot("12a_touch_hot_door");
            yield return Door("D_LAUNDRY");
            yield return Move("N15", 1.2f);                 // dead end -> route error
            yield return Shot("12b_laundry_dead_end");
            yield return Move("N08");
            yield return Door("D_MUD");
            yield return Move("N09");
            yield return Door("D_BACK");
            yield return Move("N10");
            yield return Move("N11");
            yield return Move("N12");
            yield return Move("N13");
            yield return Move("N14", 1.5f);
            yield return Shot("12_feedback_arrived_with_errors");
            Finish(log, "arrived", 3);
        }

        IEnumerator Round3Quit()
        {
            report.Add("Round 3: map condition, quit with EXIT during evacuation");
            game.AutomationBegin(EvacuationSession.ConditionMap);
            var log = game.LastLogPath;
            yield return Tutorial(true);
            yield return Move("N02");
            yield return Gaze(game.MapButton);
            yield return Gaze(game.ExitButton, 1.5f);
            yield return Shot("13_feedback_quit");
            Finish(log, "quit", 0);
        }

        IEnumerator Round4Timeout()
        {
            report.Add("Round 4: no-map condition, 30 s limit, timeout");
            var previous = game.timeLimitS;
            game.timeLimitS = 30f;
            game.AutomationBegin(EvacuationSession.ConditionNoMap);
            var log = game.LastLogPath;
            yield return Tutorial(false);
            yield return Move("N02");
            yield return Door("D_BED");
            yield return Move("N03");
            yield return Move("N04");
            float until = Time.realtimeSinceStartup + 32f;
            while (!game.ShowingFeedback && Time.realtimeSinceStartup < until) yield return null;
            yield return Wait(0.5f);
            yield return Shot("14_feedback_timeout");
            game.timeLimitS = previous;
            Finish(log, "timeout", 1);
        }

        IEnumerator Restart()
        {
            yield return Wait(0.5f);
            game.AutomationRestart();
            yield return Wait(1f);
            Expect("briefing", game.InBriefing ? "briefing" : "not briefing");
            foreach (var kv in game.House.doors)
                if (kv.Value.Open) report.Add("ERROR: door " + kv.Key + " still open after reset");
        }

        static int Count(string text, string token)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(token, i, System.StringComparison.Ordinal)) >= 0) { n++; i += token.Length; }
            return n;
        }

        void Expect(string want, string got)
        {
            if (want != got) report.Add("ERROR: expected " + want + " but was " + got);
        }

        void Finish(string log, string wantEnd, int wantErrors)
        {
            logs.Add(log);
            var s = game.Session;   // still set while the end screen shows
            string end = s != null ? s.EndReasonValue : "?";
            int errors = s != null ? s.RouteErrors : -1;
            bool ok = end == wantEnd && errors == wantErrors && game.ShowingFeedback;
            if (File.Exists(log))
            {
                var text = File.ReadAllText(log);
                report.Add("  runtime events: STAY_LOW=" + Count(text, ",STAY_LOW,") + " DOOR_CLOSED_BEHIND=" + Count(text, ",DOOR_CLOSED_BEHIND,")
                           + " DOOR_TOUCH=" + Count(text, ",DOOR_TOUCH,"));
            }
            report.Add(string.Format("  {0}: end={1} route_errors={2} feedback={3} log={4}",
                ok ? "PASS" : "FAIL", end, errors, game.ShowingFeedback, Path.GetFileName(log)));
        }
    }
    /// <summary>
    /// Fixed 12-viewpoint screenshot tour (MM806 > 9. Camera Tour) for before/after comparisons.
    /// Opens the doors along the real route through the normal callbacks, then places the head at fixed
    /// floor positions and yaws. Output folder: SessionState "MM806_TourDir" (default docs/screenshots/tour).
    /// </summary>
    public class CameraTour : MonoBehaviour
    {
        public struct View { public string name; public float x, z, lookX, lookZ, pitch; }

        public static readonly View[] Views =
        {
            new View { name = "03_J1_hallway", x = 6.0f, z = 6.7f, lookX = 2.6f, lookZ = 6.3f },
            new View { name = "04_J2_kitchen", x = 2.55f, z = 6.0f, lookX = 2.55f, lookZ = 9.0f },
            new View { name = "05_living_fire", x = 3.5f, z = 3.2f, lookX = 2.6f, lookZ = 1.9f, pitch = 8f },
            new View { name = "06_hot_door", x = 2.55f, z = 6.7f, lookX = 2.45f, lookZ = 5.0f, pitch = 18f },
            new View { name = "07_mudroom", x = 1.25f, z = 8.3f, lookX = 1.2f, lookZ = 9.5f },
            new View { name = "08_back_outside", x = 1.2f, z = 10.4f, lookX = -2.0f, lookZ = 6.0f },
            new View { name = "09_assembly", x = -1.0f, z = -3.5f, lookX = 4.0f, lookZ = 3.0f, pitch = -4f },
        };

        EvacuationGame game;
        string dir;

        IEnumerator Start()
        {
            game = GetComponent<EvacuationGame>();
            game.sessionIdPrefix = "TOUR-S";
            StartRecorders();
            var gaze = game.Rig.GetComponent<GazeInteractor>();
            if (gaze != null) gaze.enabled = false;
            var repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            dir = UnityEditor.SessionState.GetString("MM806_TourDir", Path.Combine(repo, "docs", "screenshots", "tour"));
            Directory.CreateDirectory(dir);
            yield return new WaitForSecondsRealtime(1.5f);
            game.AutomationShowFacilitator(true);
            yield return W(0.4f);
            yield return Shot("12_facilitator_panel");
            game.AutomationShowFacilitator(false);

            var previous = game.timeLimitS;
            game.timeLimitS = 75f;
            game.AutomationBegin(EvacuationSession.ConditionMap);
            yield return W(0.4f);
            for (int i = 0; i < 40 && game.TutorialStepNow == "look_around"; i++) { game.Rig.FaceYaw(game.Rig.HeadWorldYaw + 6f); yield return W(0.03f); }
            yield return W(0.3f);
            yield return Act(game.House.markers["N00"]);
            yield return Act(game.House.doors["D_CLOSET"]);
            yield return Act(game.StayLowButton, 0.5f);
            yield return Act(game.StayLowButton, 0.5f);
            yield return Act(game.MapButton, 0.6f);
            yield return Act(game.MapButton, 0.4f);
            yield return Act(game.House.markers["N01"]);
            yield return Act(game.ReadyButton, 3.2f);
            yield return W(6f);   // smoke builds up
            Look(9.5f, 6.5f, 7.0f, 6.9f, 0f);
            yield return W(0.4f);
            yield return Shot("01_bedroom");
            yield return Act(game.House.markers["N02"], 0.5f);
            yield return Act(game.House.doors["D_BED"], 0.8f);
            yield return Act(game.House.markers["N03"], 0.5f);
            yield return Act(game.House.markers["N08"], 0.5f);
            yield return Act(game.House.doors["D_MUD"], 0.8f);
            yield return Act(game.House.markers["N09"], 0.5f);
            yield return Act(game.House.doors["D_BACK"], 0.8f);
            yield return W(3f);
            foreach (var v in Views)
            {
                Look(v.x, v.z, v.lookX, v.lookZ, v.pitch);
                yield return W(0.5f);
                yield return Shot(v.name);
                Stats(v.name);
            }
            Look(6.0f, 6.7f, 6.0f, 9.0f, 0f);
            yield return Act(game.MapButton, 1.0f);
            yield return Shot("10_map");
            yield return Act(game.MapButton, 0.5f);
            Look(2.55f, 6.0f, 2.55f, 9.0f, 0f);
            game.Rig.SetStereo(true);
            yield return W(0.6f);
            yield return Shot("11_stereo_J2");
            Stats("11_stereo_J2");
            game.Rig.SetStereo(false);
            // extra (after-only) views ~55 s after the alarm: descended smoke layer, power cut, standing vs STAY LOW
            float late = Time.realtimeSinceStartup + 90f;
            while (game.InEvacuation && game.SecondsSinceAlarm < 55f && Time.realtimeSinceStartup < late) yield return null;
            Look(6.0f, 4.0f, 6.0f, 0.5f, 0f);
            yield return W(0.8f);
            yield return Shot("13_late_smoke_standing");
            Stats("13_late_smoke_standing");
            yield return Act(game.StayLowButton, 0.8f);
            yield return Shot("14_late_smoke_stay_low");
            yield return Act(game.StayLowButton, 0.5f);
            while (game.InEvacuation && game.SecondsSinceAlarm < 63f && Time.realtimeSinceStartup < late) yield return null;   // after the 60 s kitchen cut
            Look(2.55f, 6.2f, 2.0f, 9.0f, 0f);
            yield return W(0.5f);
            yield return Shot("15_late_kitchen_power_cut");
            // managed allocation per frame during evacuation (editor play mode: includes editor-side allocations)
            using (var gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                long max = 0, sum = 0; int n = 0, zero = 0;
                for (int i = 0; i < 300 && game.InEvacuation; i++)
                {
                    yield return null;
                    long v = gc.LastValue;
                    max = System.Math.Max(max, v); sum += v; n++; if (v == 0) zero++;
                }
                statsLog.AppendLine(string.Format("gc_alloc_per_frame frames={0} zero_frames={1} mean_bytes={2:0} max_bytes={3} valid={4}", n, zero, n > 0 ? (double)sum / n : 0, max, gc.Valid));
            }
            float until = Time.realtimeSinceStartup + 90f;
            while (!game.ShowingFeedback && Time.realtimeSinceStartup < until) yield return null;
            yield return W(0.6f);
            yield return Shot("02_timeout_page");
            File.WriteAllText(Path.Combine(dir, "tour_stats.txt"), statsLog.ToString());
            game.timeLimitS = previous;
            Debug.Log("[MM806][TOUR] done -> " + dir);
            yield return W(0.5f);
            UnityEditor.EditorApplication.isPlaying = false;
            if (UnityEditor.SessionState.GetBool("MM806_ExitAfterWalkthrough", false))
            {
                UnityEditor.SessionState.SetBool("MM806_ExitAfterWalkthrough", false);
                UnityEditor.SessionState.SetBool("MM806_WalkthroughFailed", false);
                UnityEditor.SessionState.SetBool("MM806_ExitNow", true);
            }
        }

        readonly System.Text.StringBuilder statsLog = new System.Text.StringBuilder();

        Unity.Profiling.ProfilerRecorder rBatches, rSetPass, rDraws, rTris, rVerts;

        void StartRecorders()
        {
            var cat = Unity.Profiling.ProfilerCategory.Render;
            rBatches = Unity.Profiling.ProfilerRecorder.StartNew(cat, "Batches Count");
            rSetPass = Unity.Profiling.ProfilerRecorder.StartNew(cat, "SetPass Calls Count");
            rDraws = Unity.Profiling.ProfilerRecorder.StartNew(cat, "Draw Calls Count");
            rTris = Unity.Profiling.ProfilerRecorder.StartNew(cat, "Triangles Count");
            rVerts = Unity.Profiling.ProfilerRecorder.StartNew(cat, "Vertices Count");
        }

        void OnDestroy() { rBatches.Dispose(); rSetPass.Dispose(); rDraws.Dispose(); rTris.Dispose(); rVerts.Dispose(); }

        /// <summary>Render counters of the last frame (all cameras: in stereo both eyes are included).</summary>
        void Stats(string view)
        {
            statsLog.AppendLine(string.Format("{0} batches={1} setpass={2} draws={3} tris={4} verts={5} stereo={6} nobatch={7}", view,
                rBatches.LastValue, rSetPass.LastValue, rDraws.LastValue, rTris.LastValue, rVerts.LastValue,
                game.Rig.Stereo, UnityEditor.SessionState.GetBool("MM806_NoBatch", false)));
        }

        /// <summary>Diagnostic: renderers whose bounds the centre gaze ray (and one 10 deg up) passes within 6 m.</summary>
        void DumpCenterHits(string view)
        {
            var head = game.Rig.Head;
            var sb = new System.Text.StringBuilder("[MM806][TOUR] " + view + " eye=" + head.position.y.ToString("0.00") + " hits:");
            foreach (var dir in new[] { head.forward, Quaternion.AngleAxis(-10f, head.right) * head.forward })
            {
                var ray = new Ray(head.position, dir);
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                {
                    float d;
                    if (!r.enabled || !r.bounds.IntersectRay(ray, out d) || d > 6f) continue;
                    sb.Append(" | ").Append(r.name).Append(" d=").Append(d.ToString("0.0")).Append(" mat=").Append(r.sharedMaterial != null ? r.sharedMaterial.name : "null");
                }
                sb.Append(" ||| ");
            }
            Debug.Log(sb.ToString());
        }

        void Look(float x, float z, float lx, float lz, float pitch)
        {
            var p = new Vector3(x, 0, z);
            game.Rig.PlaceAt(p, Quaternion.LookRotation(new Vector3(lx, 0, lz) - p).eulerAngles.y);
            game.Rig.SetLook(game.Rig.LookYaw, pitch);
        }

        IEnumerator Act(GazeTarget t, float after = 0.5f)
        {
            if (t != null && t.onActivate != null) t.onActivate();
            yield return new WaitForSecondsRealtime(after);
        }

        IEnumerator W(float s) { yield return new WaitForSecondsRealtime(s); }

        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return new WaitForEndOfFrame();
            yield return null;
            yield return null;
        }
    }
}
#endif
