using System.Collections.Generic;
using System.IO;
using System.Linq;
using MM806.Core;
using NUnit.Framework;
using UnityEngine;

namespace MM806.Tests
{
    public class EvacuationSessionTests
    {
        private static string MM806Dir { get { return Path.Combine(Application.dataPath, "MM806"); } }

        private static HouseLayout LoadLayout()
        {
            var json = File.ReadAllText(Path.Combine(MM806Dir, "Resources/house_layout.json"));
            var layout = JsonUtility.FromJson<HouseLayout>(json);
            layout.Validate();
            return layout;
        }

        public static IEnumerable<string> FixtureFiles()
        {
            var dir = Path.Combine(Application.dataPath, "MM806/Tests/Fixtures");
            return Directory.GetFiles(dir, "F*.json").OrderBy(p => p).Select(Path.GetFileName);
        }

        private static ScenarioFixture LoadFixture(string file)
        {
            return JsonUtility.FromJson<ScenarioFixture>(File.ReadAllText(Path.Combine(MM806Dir, "Tests/Fixtures", file)));
        }

        [Test]
        public void LayoutIsValid()
        {
            var layout = LoadLayout();
            Assert.AreEqual("house02_two_junctions", layout.scenario_id);
            Assert.IsNotNull(layout.EdgeBetween("N05", "N07"));
            Assert.IsTrue(layout.EdgeBetween("N05", "N07").blocked, "front door route must be blocked by fire");
            CollectionAssert.AreEquivalent(new[] { "N03", "N08" }, layout.decision_nodes, "two junctions: hallway (J1) and kitchen (J2)");
            Assert.IsTrue(layout.Door("D_KL").hot, "kitchen door to the burning living room must feel hot");
            Assert.IsFalse(layout.Door("D_MUD").hot, "the correct mudroom door must feel cool");
            Assert.AreEqual("laundry_dead_end", layout.WrongBranchZone("N15"));
        }

        [TestCaseSource("FixtureFiles")]
        public void FixtureMatchesExpectations(string file)
        {
            var layout = LoadLayout();
            var fx = LoadFixture(file);
            var sink = new ListEventSink();
            var s = ScriptedRunner.Run(layout, fx, sink);
            Assert.AreEqual("", ScriptedRunner.Check(s, fx.expected), fx.name);

            // log integrity: contiguous seq, one SESSION_START, one SESSION_END, ROUTE_ERROR rows == counter
            for (int i = 0; i < sink.Records.Count; i++) Assert.AreEqual(i + 1, sink.Records[i].Seq);
            Assert.AreEqual(1, sink.Records.Count(r => r.Event == "SESSION_START"));
            Assert.AreEqual(1, sink.Records.Count(r => r.Event == "SESSION_END"));
            Assert.AreEqual(s.RouteErrors, sink.Records.Sum(r => r.RouteError));
        }

        [Test]
        public void ClosedDoorBlocksTeleportAndIsNotARouteError()
        {
            var s = new EvacuationSession(LoadLayout(), "T", EvacuationSession.ConditionNoMap, 120, null);
            s.Begin(0); s.StartAlarm(1);
            Assert.AreEqual(TeleportReason.Moved, s.RequestTeleport("N02", 2));
            Assert.AreEqual(TeleportReason.DoorClosed, s.RequestTeleport("N03", 3));
            Assert.AreEqual("N02", s.CurrentNode);
            Assert.AreEqual(0, s.RouteErrors);
            Assert.IsTrue(s.ToggleDoor("D_BED", 4));
            Assert.AreEqual(TeleportReason.Moved, s.RequestTeleport("N03", 5));
        }

        [Test]
        public void BlockedAttemptCountedOncePerStay()
        {
            var s = new EvacuationSession(LoadLayout(), "T", EvacuationSession.ConditionNoMap, 120, null);
            s.Begin(0); s.StartAlarm(0);
            s.RequestTeleport("N02", 1); s.ToggleDoor("D_BED", 2); s.RequestTeleport("N03", 3);
            s.RequestTeleport("N04", 4); s.RequestTeleport("N05", 5);
            s.RequestTeleport("N07", 6); s.RequestTeleport("N07", 7); s.RequestTeleport("N07", 8);
            Assert.AreEqual(1, s.BlockedAttempts);
            s.RequestTeleport("N04", 9); s.RequestTeleport("N05", 10); s.RequestTeleport("N07", 11);
            Assert.AreEqual(2, s.BlockedAttempts, "a new stay at N05 may add one more");
            Assert.AreEqual(1, s.WrongBranchEntries, "moving inside the zone is one entry");
        }

        [Test]
        public void TimeoutEndsExactlyAtLimit()
        {
            var s = new EvacuationSession(LoadLayout(), "T", EvacuationSession.ConditionMap, 30, null);
            s.Begin(0); s.StartAlarm(5); s.SetMap(true, 20);
            s.Advance(99);
            Assert.AreEqual(EndReason.Timeout, s.EndReasonValue);
            Assert.AreEqual(35.0, s.EndTime, 1e-9);
            Assert.IsFalse(s.MapOpen);
            Assert.AreEqual(15.0, s.MapOpenTimeEvac, 1e-9);
        }

        [Test]
        public void NoMapConditionDeniesMapOnly()
        {
            var layout = LoadLayout();
            var withMap = new EvacuationSession(layout, "A", EvacuationSession.ConditionMap, 120, null);
            var noMap = new EvacuationSession(layout, "B", EvacuationSession.ConditionNoMap, 120, null);
            foreach (var s in new[] { withMap, noMap }) { s.Begin(0); s.StartAlarm(1); }
            Assert.IsTrue(withMap.SetMap(true, 2));
            Assert.IsFalse(noMap.SetMap(true, 2));
            // identical movement rules in both conditions
            foreach (var target in layout.Neighbours(layout.start_node))
                Assert.AreEqual(withMap.CanTeleport(target), noMap.CanTeleport(target));
        }

        [Test]
        public void ConsecutiveSessionsAreIndependent()
        {
            var layout = LoadLayout();
            var fx2 = LoadFixture("F02_front_then_back_nomap.json");
            var fx1 = LoadFixture("F01_back_route_map.json");
            var sinkA = new ListEventSink();
            var sinkB = new ListEventSink();
            var a = ScriptedRunner.Run(layout, fx2, sinkA, "ROUND1");
            var b = ScriptedRunner.Run(layout, fx1, sinkB, "ROUND2");
            Assert.AreEqual(2, a.RouteErrors);
            Assert.AreEqual(0, b.RouteErrors);
            Assert.IsTrue(a.IsDoorOpen("D_BACK"), "round 1 opened the back door");
            var fresh = new EvacuationSession(layout, "ROUND3", EvacuationSession.ConditionMap, 120, null);
            Assert.IsFalse(fresh.IsDoorOpen("D_BACK"), "a new round starts from the layout's door states");
            Assert.IsTrue(sinkB.Records.All(r => r.SessionId == "ROUND2"));
            Assert.AreEqual(1, sinkB.Records[0].Seq);
        }

        [Test]
        public void CsvRowFormatMatchesContract()
        {
            var r = new EventRecord { SessionId = "S", Condition = "map", ScenarioId = "x", Seq = 3, TSession = 1.5, TAlarm = null, Phase = "tutorial", Event = "MAP_OPEN", FromNode = "N01" };
            Assert.AreEqual("S,map,x,3,1.500,,tutorial,MAP_OPEN,N01,,,,0", r.ToCsvRow());
            Assert.AreEqual(string.Join(",", EventRecord.Columns), EventRecord.Header());
        }
    }
}
