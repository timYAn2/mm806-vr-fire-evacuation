"""Python reference implementation of the evacuation session rules.

This file mirrors UnityProject/Assets/MM806/Core/EvacuationSession.cs line for line
in behaviour. It exists so that the log contract, the route-error rules and the
analysis pipeline can be exercised without the Unity editor, and so that the
C# implementation can be cross-checked against it (tools/compare_impl.py).

Simulated runs produced with this module are SOFTWARE VERIFICATION ONLY.
They are never participant data.
"""
from __future__ import annotations

import json
from dataclasses import dataclass
from pathlib import Path

CSV_HEADER = [
    "session_id", "condition", "scenario_id", "seq", "t_session_s", "t_alarm_s",
    "phase", "event", "from_node", "to_node", "object_id", "value", "route_error",
]

PHASE_TUTORIAL = "tutorial"
PHASE_EVACUATION = "evacuation"
PHASE_ENDED = "ended"


def fmt(t: float) -> str:
    return f"{t:.3f}"


@dataclass
class TeleportResult:
    ok: bool
    reason: str  # "moved", "ignored", "not_adjacent", "tutorial_area", "blocked", "door_closed"


class Layout:
    def __init__(self, data: dict):
        self.raw = data
        self.scenario_id = data["scenario_id"]
        self.start_node = data["start_node"]
        self.assembly_node = data["assembly_node"]
        self.nodes = {n["id"]: n for n in data["nodes"]}
        self.edges = data["edges"]
        self.doors = {d["id"]: d for d in data["doors"]}
        self.zones = data["zones"]
        self.decision_nodes = set(data["decision_nodes"])

    @classmethod
    def load(cls, path: str | Path) -> "Layout":
        return cls(json.loads(Path(path).read_text(encoding="utf-8")))

    def edge_between(self, a: str, b: str):
        for e in self.edges:
            if (e["a"] == a and e["b"] == b) or (e["a"] == b and e["b"] == a):
                return e
        return None

    def neighbours(self, a: str):
        out = []
        for e in self.edges:
            if e["a"] == a:
                out.append(e["b"])
            elif e["b"] == a:
                out.append(e["a"])
        return out

    def wrong_branch_zone(self, node: str) -> str:
        for z in self.zones:
            if z["type"] == "wrong_branch" and node in z["nodes"]:
                return z["id"]
        return ""


class EvacuationSession:
    def __init__(self, layout: Layout, session_id: str, condition: str, time_limit_s: float, sink):
        if condition not in ("map", "nomap"):
            raise ValueError("condition must be 'map' or 'nomap'")
        self.layout = layout
        self.session_id = session_id
        self.condition = condition
        self.time_limit_s = float(time_limit_s)
        self.sink = sink
        self.phase = PHASE_TUTORIAL
        self.current = layout.start_node
        self.seq = 0
        self.alarm_t = None
        self.route_errors = 0
        self.end_reason = ""
        self.map_open = False
        self.map_open_since = 0.0
        self.door_open = {d: bool(v["open_initially"]) for d, v in layout.doors.items()}
        self.blocked_tried_this_dwell: set[str] = set()
        self.started = False

    # ---------------------------------------------------------------- logging
    def _log(self, t, event, from_node="", to_node="", object_id="", value="", route_error=0):
        self.seq += 1
        row = {
            "session_id": self.session_id,
            "condition": self.condition,
            "scenario_id": self.layout.scenario_id,
            "seq": str(self.seq),
            "t_session_s": fmt(t),
            "t_alarm_s": "" if self.alarm_t is None else fmt(t - self.alarm_t),
            "phase": self.phase,
            "event": event,
            "from_node": from_node,
            "to_node": to_node,
            "object_id": object_id,
            "value": value,
            "route_error": str(route_error),
        }
        self.sink(row)

    @property
    def ended(self):
        return self.phase == PHASE_ENDED

    def log_runtime(self, event: str, object_id: str, value: str, t: float):
        """Runtime-only events (VOLUME_CHANGE, CONFIG, ...) that never affect the rules."""
        if self.ended:
            return
        self._log(t, event, from_node=self.current, object_id=object_id, value=value)

    # ---------------------------------------------------------------- lifecycle
    def begin(self, t: float):
        if self.started:
            return
        self.started = True
        self._log(t, "SESSION_START", from_node=self.current, value=f"time_limit_s={fmt(self.time_limit_s)}")

    def tutorial_step(self, step: str, t: float):
        if self.phase != PHASE_TUTORIAL:
            return
        self._log(t, "TUTORIAL_STEP", from_node=self.current, object_id=step)

    def start_alarm(self, t: float):
        if self.phase != PHASE_TUTORIAL:
            return
        if self.map_open:
            self._close_map(t, "alarm_start")
        previous = self.current
        self.current = self.layout.start_node
        self.blocked_tried_this_dwell.clear()
        self.alarm_t = t
        self.phase = PHASE_EVACUATION
        self._log(t, "ALARM_START", from_node=previous, to_node=self.current)

    def advance(self, t: float):
        if self.phase == PHASE_EVACUATION and t - self.alarm_t >= self.time_limit_s:
            self._end(self.alarm_t + self.time_limit_s, "timeout")

    def quit(self, t: float):
        if self.ended:
            return
        self._end(t, "quit")

    def _end(self, t: float, reason: str):
        if self.map_open:
            self._close_map(t, "session_end")
        self.end_reason = reason
        self._log(t, "SESSION_END", from_node=self.current, value=reason)
        self.phase = PHASE_ENDED

    # ---------------------------------------------------------------- movement
    def can_teleport(self, target: str) -> str:
        """Returns the result reason without side effects (used for marker colours)."""
        if self.ended or target == self.current:
            return "ignored"
        edge = self.layout.edge_between(self.current, target)
        if edge is None:
            return "not_adjacent"
        if self.phase == PHASE_TUTORIAL and not self.layout.nodes[target]["tutorial"]:
            return "tutorial_area"
        if edge["blocked"]:
            return "blocked"
        if edge["door"] and not self.door_open[edge["door"]]:
            return "door_closed"
        return "moved"

    def request_teleport(self, target: str, t: float) -> TeleportResult:
        self.advance(t)
        reason = self.can_teleport(target)
        if reason == "ignored":
            return TeleportResult(False, reason)
        if reason != "moved":
            self._log(t, "TELEPORT_REFUSED", from_node=self.current, to_node=target, value=reason)
            if reason == "blocked" and self.phase == PHASE_EVACUATION:
                edge = self.layout.edge_between(self.current, target)
                edge_id = f"{edge['a']}-{edge['b']}"
                if edge_id not in self.blocked_tried_this_dwell:
                    self.blocked_tried_this_dwell.add(edge_id)
                    self.route_errors += 1
                    self._log(t, "ROUTE_ERROR", from_node=self.current, to_node=target,
                              object_id=edge_id, value="blocked_attempt", route_error=1)
            return TeleportResult(False, reason)

        previous = self.current
        if self.phase == PHASE_EVACUATION and previous in self.layout.decision_nodes:
            self._log(t, "DECISION", from_node=previous, to_node=target,
                      value=self.layout.nodes[target]["route"])
        self.current = target
        self.blocked_tried_this_dwell.clear()
        self._log(t, "ARRIVE_NODE", from_node=previous, to_node=target)

        if self.phase == PHASE_EVACUATION:
            zone = self.layout.wrong_branch_zone(target)
            if zone and self.layout.wrong_branch_zone(previous) != zone:
                self.route_errors += 1
                self._log(t, "ROUTE_ERROR", from_node=previous, to_node=target,
                          object_id=zone, value="wrong_branch", route_error=1)
            if target == self.layout.assembly_node:
                self._end(t, "arrived")
        return TeleportResult(True, "moved")

    # ---------------------------------------------------------------- doors
    def toggle_door(self, door_id: str, t: float) -> bool:
        self.advance(t)
        if self.ended:
            return False
        door = self.layout.doors.get(door_id)
        if door is None:
            self._log(t, "DOOR_INTERACT_REFUSED", from_node=self.current, object_id=door_id, value="unknown_door")
            return False
        if self.current not in door["nodes"]:
            self._log(t, "DOOR_INTERACT_REFUSED", from_node=self.current, object_id=door_id, value="not_adjacent")
            return False
        if self.phase == PHASE_TUTORIAL and not door["tutorial"]:
            self._log(t, "DOOR_INTERACT_REFUSED", from_node=self.current, object_id=door_id, value="tutorial_area")
            return False
        self.door_open[door_id] = not self.door_open[door_id]
        self._log(t, "DOOR_OPEN" if self.door_open[door_id] else "DOOR_CLOSE",
                  from_node=self.current, object_id=door_id)
        return True

    # ---------------------------------------------------------------- map
    def set_map(self, want_open: bool, t: float) -> bool:
        self.advance(t)
        if self.ended:
            return False
        if want_open and self.condition != "map":
            self._log(t, "MAP_REQUEST_DENIED", from_node=self.current)
            return False
        if want_open == self.map_open:
            return False
        if want_open:
            self.map_open = True
            self.map_open_since = t
            self._log(t, "MAP_OPEN", from_node=self.current)
        else:
            self._close_map(t, "user")
        return True

    def _close_map(self, t: float, cause: str):
        self.map_open = False
        self._log(t, "MAP_CLOSE", from_node=self.current, object_id=cause, value=fmt(t - self.map_open_since))


def run_fixture(layout: Layout, fixture: dict, sink, session_id: str | None = None) -> EvacuationSession:
    """Drive a session from a scripted action list (same semantics as the C# ScriptedRunner)."""
    s = EvacuationSession(layout, session_id or f"FIX_{fixture['name']}", fixture["condition"],
                          fixture["time_limit_s"], sink)
    s.begin(0.0)
    for a in fixture["actions"]:
        t, kind, arg = a["t"], a["type"], a.get("arg", "")
        s.advance(t)
        if kind == "teleport":
            s.request_teleport(arg, t)
        elif kind == "door":
            s.toggle_door(arg, t)
        elif kind == "map_open":
            s.set_map(True, t)
        elif kind == "map_close":
            s.set_map(False, t)
        elif kind == "alarm":
            s.start_alarm(t)
        elif kind == "tutorial_step":
            s.tutorial_step(arg, t)
        elif kind == "quit":
            s.quit(t)
        elif kind == "advance":
            pass
        else:
            raise ValueError(f"unknown action type {kind}")
    return s
