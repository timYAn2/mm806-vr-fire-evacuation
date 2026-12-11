// The evacuation state machine and the pre-registered route-error rules.
// Engine-free: time is passed in by the caller, so the same class runs inside Unity,
// in EditMode tests and in batch fixture runs. Behaviour mirrors tools/evac_core.py.
//
// Route-error rules (docs/data_dictionary.md):
//   wrong_branch     arriving at a node of a "wrong_branch" zone from a node outside that zone
//                    (staying inside the zone does not add errors; leaving and re-entering does)
//   blocked_attempt  a teleport refused because the edge is blocked by fire; counted at most once
//                    per blocked edge per stay at a node (repeat attempts in the same stay are logged
//                    as TELEPORT_REFUSED but not counted again)
// Not route errors: looking at or opening/closing doors, teleports refused by a closed door,
// non-adjacent targets, anything before the alarm.
using System;
using System.Collections.Generic;

namespace MM806.Core
{
    public enum SessionPhase { Tutorial, Evacuation, Ended }

    public static class TeleportReason
    {
        public const string Moved = "moved";
        public const string Ignored = "ignored";
        public const string NotAdjacent = "not_adjacent";
        public const string TutorialArea = "tutorial_area";
        public const string Blocked = "blocked";
        public const string DoorClosed = "door_closed";
    }

    public static class EndReason
    {
        public const string Arrived = "arrived";
        public const string Timeout = "timeout";
        public const string Quit = "quit";
    }

    public sealed class EvacuationSession
    {
        public const string ConditionMap = "map";
        public const string ConditionNoMap = "nomap";

        public readonly HouseLayout Layout;
        public readonly string SessionId;
        public readonly string Condition;
        public readonly double TimeLimitS;

        public SessionPhase Phase { get; private set; }
        public string CurrentNode { get; private set; }
        public double? AlarmTime { get; private set; }
        public int RouteErrors { get; private set; }
        public int WrongBranchEntries { get; private set; }
        public int BlockedAttempts { get; private set; }
        public string EndReasonValue { get; private set; }
        public double EndTime { get; private set; }
        public bool MapOpen { get; private set; }
        public int MapOpensEvac { get; private set; }
        public double MapOpenTimeEvac { get; private set; }
        public readonly List<string> EvacPath = new List<string>();
        public readonly Dictionary<string, int> RefusalCounts = new Dictionary<string, int>();

        /// <summary>Raised after every logged row (Unity uses it to react to SESSION_END etc.).</summary>
        public event Action<EventRecord> Logged;

        private readonly IEventSink sink;
        private readonly Dictionary<string, bool> doorOpen = new Dictionary<string, bool>();
        private readonly HashSet<string> blockedTriedThisDwell = new HashSet<string>();
        private double mapOpenSince;
        private int seq;
        private bool started;

        public EvacuationSession(HouseLayout layout, string sessionId, string condition, double timeLimitS, IEventSink sink)
        {
            if (condition != ConditionMap && condition != ConditionNoMap)
                throw new ArgumentException("condition must be 'map' or 'nomap'");
            Layout = layout;
            SessionId = sessionId;
            Condition = condition;
            TimeLimitS = timeLimitS;
            this.sink = sink;
            Phase = SessionPhase.Tutorial;
            CurrentNode = layout.start_node;
            EndReasonValue = "";
            foreach (var d in layout.doors) doorOpen[d.id] = d.open_initially;
        }

        public bool Ended { get { return Phase == SessionPhase.Ended; } }
        public bool MapAllowed { get { return Condition == ConditionMap; } }
        public double DurationSinceAlarm { get { return AlarmTime.HasValue ? EndTime - AlarmTime.Value : 0; } }

        public bool IsDoorOpen(string doorId)
        {
            bool open;
            return doorOpen.TryGetValue(doorId, out open) && open;
        }

        public static string PhaseName(SessionPhase p)
        {
            switch (p)
            {
                case SessionPhase.Tutorial: return "tutorial";
                case SessionPhase.Evacuation: return "evacuation";
                default: return "ended";
            }
        }

        // ------------------------------------------------------------------ logging
        private void Log(double t, string evt, string from = "", string to = "", string obj = "", string value = "", int routeError = 0)
        {
            seq++;
            var r = new EventRecord
            {
                SessionId = SessionId,
                Condition = Condition,
                ScenarioId = Layout.scenario_id,
                Seq = seq,
                TSession = t,
                TAlarm = AlarmTime.HasValue ? t - AlarmTime.Value : (double?)null,
                Phase = PhaseName(Phase),
                Event = evt,
                FromNode = from ?? "",
                ToNode = to ?? "",
                ObjectId = obj ?? "",
                Value = value ?? "",
                RouteError = routeError,
            };
            if (sink != null) sink.Write(r);
            var handler = Logged;
            if (handler != null) handler(r);
        }

        /// <summary>Runtime-only events (VOLUME_CHANGE, CONFIG, ...) that never affect the rules.</summary>
        public void LogRuntime(string evt, string objectId, string value, double t)
        {
            if (Ended) return;
            Log(t, evt, CurrentNode, "", objectId, value);
        }

        // ------------------------------------------------------------------ lifecycle
        public void Begin(double t)
        {
            if (started) return;
            started = true;
            Log(t, "SESSION_START", CurrentNode, "", "", "time_limit_s=" + EventRecord.Fmt(TimeLimitS));
        }

        public void TutorialStep(string step, double t)
        {
            if (Phase != SessionPhase.Tutorial) return;
            Log(t, "TUTORIAL_STEP", CurrentNode, "", step);
        }

        public void StartAlarm(double t)
        {
            if (Phase != SessionPhase.Tutorial) return;
            if (MapOpen) CloseMap(t, "alarm_start");
            var previous = CurrentNode;
            CurrentNode = Layout.start_node;
            blockedTriedThisDwell.Clear();
            AlarmTime = t;
            Phase = SessionPhase.Evacuation;
            Log(t, "ALARM_START", previous, CurrentNode);
        }

        public void Advance(double t)
        {
            if (Phase == SessionPhase.Evacuation && t - AlarmTime.Value >= TimeLimitS)
                End(AlarmTime.Value + TimeLimitS, EndReason.Timeout);
        }

        public void Quit(double t)
        {
            if (Ended) return;
            End(t, EndReason.Quit);
        }

        private void End(double t, string reason)
        {
            if (MapOpen) CloseMap(t, "session_end");
            EndReasonValue = reason;
            EndTime = t;
            Log(t, "SESSION_END", CurrentNode, "", "", reason);
            Phase = SessionPhase.Ended;
        }

        // ------------------------------------------------------------------ movement
        /// <summary>Side-effect-free check used for marker colours; same order as RequestTeleport.</summary>
        public string CanTeleport(string target)
        {
            if (Ended || target == CurrentNode) return TeleportReason.Ignored;
            var edge = Layout.EdgeBetween(CurrentNode, target);
            if (edge == null) return TeleportReason.NotAdjacent;
            if (Phase == SessionPhase.Tutorial && !Layout.Node(target).tutorial) return TeleportReason.TutorialArea;
            if (edge.blocked) return TeleportReason.Blocked;
            if (edge.HasDoor && !IsDoorOpen(edge.door)) return TeleportReason.DoorClosed;
            return TeleportReason.Moved;
        }

        public string RequestTeleport(string target, double t)
        {
            Advance(t);
            var reason = CanTeleport(target);
            if (reason == TeleportReason.Ignored) return reason;
            if (reason != TeleportReason.Moved)
            {
                Log(t, "TELEPORT_REFUSED", CurrentNode, target, "", reason);
                int c;
                RefusalCounts.TryGetValue(reason, out c);
                RefusalCounts[reason] = c + 1;
                if (reason == TeleportReason.Blocked && Phase == SessionPhase.Evacuation)
                {
                    var edgeId = Layout.EdgeBetween(CurrentNode, target).Id;
                    if (blockedTriedThisDwell.Add(edgeId))
                    {
                        RouteErrors++;
                        BlockedAttempts++;
                        Log(t, "ROUTE_ERROR", CurrentNode, target, edgeId, "blocked_attempt", 1);
                    }
                }
                return reason;
            }

            var previous = CurrentNode;
            if (Phase == SessionPhase.Evacuation && Layout.IsDecisionNode(previous))
                Log(t, "DECISION", previous, target, "", Layout.Node(target).route);
            CurrentNode = target;
            blockedTriedThisDwell.Clear();
            Log(t, "ARRIVE_NODE", previous, target);

            if (Phase == SessionPhase.Evacuation)
            {
                EvacPath.Add(target);
                var zone = Layout.WrongBranchZone(target);
                if (zone.Length > 0 && Layout.WrongBranchZone(previous) != zone)
                {
                    RouteErrors++;
                    WrongBranchEntries++;
                    Log(t, "ROUTE_ERROR", previous, target, zone, "wrong_branch", 1);
                }
                if (target == Layout.assembly_node) End(t, EndReason.Arrived);
            }
            return TeleportReason.Moved;
        }

        // ------------------------------------------------------------------ doors
        /// <summary>Returns true if the door state changed.</summary>
        public bool ToggleDoor(string doorId, double t)
        {
            Advance(t);
            if (Ended) return false;
            var door = Layout.Door(doorId);
            if (door == null)
            {
                Log(t, "DOOR_INTERACT_REFUSED", CurrentNode, "", doorId, "unknown_door");
                return false;
            }
            if (!HouseLayout.Contains(door.nodes, CurrentNode))
            {
                Log(t, "DOOR_INTERACT_REFUSED", CurrentNode, "", doorId, "not_adjacent");
                return false;
            }
            if (Phase == SessionPhase.Tutorial && !door.tutorial)
            {
                Log(t, "DOOR_INTERACT_REFUSED", CurrentNode, "", doorId, "tutorial_area");
                return false;
            }
            doorOpen[doorId] = !doorOpen[doorId];
            Log(t, doorOpen[doorId] ? "DOOR_OPEN" : "DOOR_CLOSE", CurrentNode, "", doorId);
            return true;
        }

        public bool CanUseDoor(string doorId)
        {
            var door = Layout.Door(doorId);
            if (Ended || door == null || !HouseLayout.Contains(door.nodes, CurrentNode)) return false;
            return Phase != SessionPhase.Tutorial || door.tutorial;
        }

        // ------------------------------------------------------------------ map
        /// <summary>Returns true if the map state changed.</summary>
        public bool SetMap(bool wantOpen, double t)
        {
            Advance(t);
            if (Ended) return false;
            if (wantOpen && !MapAllowed)
            {
                Log(t, "MAP_REQUEST_DENIED", CurrentNode);
                return false;
            }
            if (wantOpen == MapOpen) return false;
            if (wantOpen)
            {
                MapOpen = true;
                mapOpenSince = t;
                if (Phase == SessionPhase.Evacuation) MapOpensEvac++;
                Log(t, "MAP_OPEN", CurrentNode);
            }
            else
            {
                CloseMap(t, "user");
            }
            return true;
        }

        private void CloseMap(double t, string cause)
        {
            MapOpen = false;
            if (Phase == SessionPhase.Evacuation) MapOpenTimeEvac += t - mapOpenSince;
            Log(t, "MAP_CLOSE", CurrentNode, "", cause, EventRecord.Fmt(t - mapOpenSince));
        }
    }
}
