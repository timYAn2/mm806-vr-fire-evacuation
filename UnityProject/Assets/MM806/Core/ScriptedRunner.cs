// Scripted sessions ("fixtures") shared with the Python tools. Used by EditMode tests and by
// the batch-mode fixture run (MM806 > Run Fixture Sessions) to produce CSVs that
// tools/compare_impl.py diffs against the Python reference output.
using System;

namespace MM806.Core
{
    [Serializable]
    public class FixtureAction
    {
        public double t;
        public string type;
        public string arg;
    }

    [Serializable]
    public class FixtureExpected
    {
        public string end_reason;
        public int route_errors;
        public int wrong_branch_entries;
        public int blocked_attempts;
        public string[] evac_path;
        public double duration_alarm_s;
        public int map_opens_evac;
        public double map_open_time_evac_s;
        public int refused_door_closed;
        public int refused_not_adjacent;
        public int refused_tutorial_area;
        public int refused_blocked;
    }

    [Serializable]
    public class ScenarioFixture
    {
        public string name;
        public string description;
        public string condition;
        public double time_limit_s;
        public FixtureAction[] actions;
        public FixtureExpected expected;
    }

    public static class ScriptedRunner
    {
        public static EvacuationSession Run(HouseLayout layout, ScenarioFixture fx, IEventSink sink, string sessionId = null)
        {
            var s = new EvacuationSession(layout, sessionId ?? "FIX_" + fx.name, fx.condition, fx.time_limit_s, sink);
            s.Begin(0.0);
            foreach (var a in fx.actions)
            {
                s.Advance(a.t);
                switch (a.type)
                {
                    case "teleport": s.RequestTeleport(a.arg, a.t); break;
                    case "door": s.ToggleDoor(a.arg, a.t); break;
                    case "map_open": s.SetMap(true, a.t); break;
                    case "map_close": s.SetMap(false, a.t); break;
                    case "alarm": s.StartAlarm(a.t); break;
                    case "tutorial_step": s.TutorialStep(a.arg, a.t); break;
                    case "quit": s.Quit(a.t); break;
                    case "advance": break;
                    default: throw new ArgumentException("unknown fixture action type " + a.type);
                }
            }
            return s;
        }

        public static int Refused(EvacuationSession s, string reason)
        {
            int c;
            return s.RefusalCounts.TryGetValue(reason, out c) ? c : 0;
        }

        /// <summary>Returns an empty string when every expectation holds, otherwise a list of mismatches.</summary>
        public static string Check(EvacuationSession s, FixtureExpected e)
        {
            var problems = new System.Text.StringBuilder();
            Action<string, object, object> cmp = (k, got, want) =>
            {
                if (!Equals(got, want)) problems.AppendFormat("{0}: got {1}, expected {2}; ", k, got, want);
            };
            cmp("end_reason", s.EndReasonValue, e.end_reason);
            cmp("route_errors", s.RouteErrors, e.route_errors);
            cmp("wrong_branch_entries", s.WrongBranchEntries, e.wrong_branch_entries);
            cmp("blocked_attempts", s.BlockedAttempts, e.blocked_attempts);
            cmp("evac_path", string.Join(">", s.EvacPath.ToArray()), string.Join(">", e.evac_path));
            cmp("duration_alarm_s", Math.Round(s.DurationSinceAlarm, 3), Math.Round(e.duration_alarm_s, 3));
            cmp("map_opens_evac", s.MapOpensEvac, e.map_opens_evac);
            cmp("map_open_time_evac_s", Math.Round(s.MapOpenTimeEvac, 3), Math.Round(e.map_open_time_evac_s, 3));
            cmp("refused_door_closed", Refused(s, TeleportReason.DoorClosed), e.refused_door_closed);
            cmp("refused_not_adjacent", Refused(s, TeleportReason.NotAdjacent), e.refused_not_adjacent);
            cmp("refused_tutorial_area", Refused(s, TeleportReason.TutorialArea), e.refused_tutorial_area);
            cmp("refused_blocked", Refused(s, TeleportReason.Blocked), e.refused_blocked);
            return problems.ToString();
        }
    }
}
