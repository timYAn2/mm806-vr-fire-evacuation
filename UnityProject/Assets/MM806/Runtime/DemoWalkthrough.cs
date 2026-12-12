// Editor-only recorded demo (MM806 > 8. Record Demo Video). Unlike ScriptedWalkthrough it keeps the real
// gaze interaction ON: the head turns smoothly toward each target and the gaze dwell ring triggers it,
// exactly as a participant would. Two rounds: no-map (wrong branch, fire, recovery) and map (correct
// route, map use, headset stereo view at the end). Frames + audio go to <repo>/docs/demo/.
#if UNITY_EDITOR
using System.Collections;
using System.IO;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    public class DemoWalkthrough : MonoBehaviour
    {
        EvacuationGame game;
        PlayerRig rig;
        Hud hud;
        DemoRecorder rec;
        string outDir;

        IEnumerator Start()
        {
            game = GetComponent<EvacuationGame>();
            game.sessionIdPrefix = "AUTO-DEMO-S";
            rig = game.Rig;
            hud = rig.GetComponent<Hud>();
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "docs", "demo"));
            Directory.CreateDirectory(outDir);
            yield return new WaitForSecondsRealtime(1.5f);
            rec = gameObject.AddComponent<DemoRecorder>();
            rec.Begin(outDir, rig.GetComponentInChildren<AudioListener>());

            Cap("MM806 · Affordable VR residential fire-evacuation training\nDesktop view of the same scene logic used on the phone headset");
            yield return Look(new Vector3(7.8f, 1.45f, 6.5f), 1.0f);
            yield return Wait(3.5f);

            // ---------------- Round 1: no map
            Cap("Round 1 · Facilitator selects Condition B (no map) by gaze");
            yield return GazeAt(Find("CondNoMap"));
            yield return Tutorial(false);
            yield return EvacuateNoMap();
            Cap("End screen: outcome, route errors and log file");
            yield return Wait(6f);
            yield return GazeAt(Find("Restart"));
            yield return Wait(1.5f);

            // ---------------- Round 2: map
            Cap("Round 2 · Condition A (map available). Doors, timer, fire and log are reset");
            yield return Look(new Vector3(7.8f, 1.2f, 6.5f), 0.8f);
            yield return Wait(1f);
            yield return GazeAt(Find("CondMap"));
            yield return Tutorial(true);
            yield return EvacuateWithMap();
            Cap("Map group: correct route, 0 route errors");
            yield return Wait(5f);
            Cap("Every round writes its own CSV log; route errors are recomputed offline");
            yield return Wait(3f);
            yield return rec.End();
            File.WriteAllText(Path.Combine(outDir, "demo_sessions.txt"), "demo logs are in Application.persistentDataPath/MM806_sessions (AUTO-DEMO-S*)\n");
            Debug.Log("[MM806][DEMO] recorded to " + outDir);
            UnityEditor.EditorApplication.isPlaying = false;
        }

        // ------------------------------------------------------------------ helpers
        void Cap(string s) { hud.SetCaption(s); }
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

        GazeTarget Find(string name)
        {
            foreach (var g in Resources.FindObjectsOfTypeAll<GazeTarget>())
                if (g.name == name && g.gameObject.scene.IsValid()) return g;
            Debug.LogWarning("[MM806][DEMO] target not found: " + name);
            return null;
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
            if (t is TeleportMarker) return t.transform.position + Vector3.up * 0.3f;
            return c != null ? c.bounds.center : t.transform.position;
        }

        /// <summary>Turn toward a target and keep looking until the real gaze dwell fires.</summary>
        IEnumerator GazeAt(GazeTarget t, float extraWait = 0.6f)
        {
            if (t == null) yield break;
            bool fired = false;
            var previous = t.onActivate;
            t.onActivate = () => { fired = true; if (previous != null) previous(); };
            yield return Look(AimPoint(t), 0.8f);
            float until = Time.realtimeSinceStartup + 4f;
            while (!fired && Time.realtimeSinceStartup < until)
            {
                rig.SetLook(rig.LookYaw, rig.LookPitch);   // hold still on the target while the ring fills
                yield return null;
            }
            t.onActivate = previous;
            if (!fired) Debug.LogWarning("[MM806][DEMO] dwell did not fire on " + t.name);
            yield return Wait(extraWait);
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
        }

        IEnumerator Tutorial(bool withMap)
        {
            Cap("Tutorial (in the bedroom, route not shown): look around");
            yield return LookAround();
            yield return Wait(0.5f);
            Cap("Tutorial: keep looking at a glowing circle to move there (dwell ring)");
            yield return Move("N00");
            Cap("Tutorial: doors open the same way");
            yield return Door("D_CLOSET");
            Cap("Tutorial: STAY LOW crouches below the smoke layer; look again to stand");
            yield return GazeAt(game.StayLowButton, 1.5f);
            yield return GazeAt(game.StayLowButton, 0.8f);
            if (withMap)
            {
                Cap("Tutorial (map group only): open a PRACTICE map from the belt button");
                yield return GazeAt(game.MapButton, 2.5f);
                yield return GazeAt(game.CloseMapButton, 0.8f);
            }
            Cap("Tutorial: return to the middle of the room, then look at READY");
            yield return Move("N01");
            yield return GazeAt(game.ReadyButton, 0.2f);
            Cap("Alarm sounds after 2 s");
            yield return Wait(2.6f);
        }

        IEnumerator EvacuateNoMap()
        {
            Cap("Evacuation: smoke alarm (temporal-3 pattern), red strobe, 2:00 limit");
            yield return Look(new Vector3(8f, 1.3f, 7f), 0.8f);
            yield return Move("N02");
            yield return Door("D_BED");
            yield return Move("N03", 0.4f);
            Cap("Hallway junction: kitchen to the west, smoke and glow to the south");
            yield return Look(new Vector3(3f, 1.4f, 7.6f), 1.2f);
            yield return Wait(1.2f);
            yield return Look(new Vector3(6f, 1.3f, 1f), 1.4f);
            yield return Wait(1.5f);
            Cap("Participant heads toward the smoke → logged as wrong_branch (route error 1)");
            yield return Move("N04");
            yield return Move("N05", 0.4f);
            Cap("Living room: the sofa is burning next to the front door");
            yield return Look(new Vector3(2.6f, 0.9f, 1.9f), 1.2f);
            yield return Wait(2.5f);
            Cap("Trying to pass the fire is refused → logged as blocked_attempt (route error 2)");
            yield return Move("N07", 1.8f);
            Cap("Turning back: hallway → kitchen → back door");
            yield return Move("N04");
            yield return Move("N03");
            yield return Move("N08");
            yield return Move("N10", 1.0f);   // refused: door closed (not an error)
            yield return Door("D_BACK");
            yield return Move("N10");
            Cap("Outside: around the west side to the assembly point");
            yield return Move("N11");
            yield return Move("N12");
            yield return Move("N13");
            yield return Move("N14", 0.2f);
            yield return LookLevel();
        }

        IEnumerator LookLevel()
        {
            // level the head so the end screen (placed level in front) and the captions line up
            var f = rig.Head.forward; f.y = 0;
            yield return Look(rig.Head.position + f.normalized * 3f, 0.5f);
            yield return Wait(0.6f);
        }

        IEnumerator EvacuateWithMap()
        {
            Cap("Evacuation with the map allowed");
            yield return Move("N02");
            yield return Door("D_BED");
            yield return Move("N03", 0.4f);
            Cap("Opens the floor plan: north-up, 'YOU' arrow, exits and assembly point (no fire shown)");
            yield return GazeAt(game.MapButton, 4.5f);
            yield return GazeAt(game.CloseMapButton, 0.6f);
            Cap("Chooses the kitchen: back-door route");
            yield return Move("N08");
            yield return Door("D_BACK");
            yield return Move("N10");
            yield return Move("N11");
            Cap("Headset view: side-by-side stereo for a phone viewer (gyro head tracking on the phone)");
            rig.SetStereo(true);
            yield return Move("N12");
            yield return Move("N13");
            rig.SetStereo(false);
            Cap("Arrives at the assembly point");
            yield return Move("N14", 0.2f);
            yield return LookLevel();
        }
    }
}
#endif
