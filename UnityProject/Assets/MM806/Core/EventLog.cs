// Event record, CSV contract and sinks. The column order and number formatting here are
// the contract documented in docs/data_dictionary.md and mirrored by tools/evac_core.py.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MM806.Core
{
    public sealed class EventRecord
    {
        public static readonly string[] Columns =
        {
            "session_id", "condition", "scenario_id", "seq", "t_session_s", "t_alarm_s",
            "phase", "event", "from_node", "to_node", "object_id", "value", "route_error",
        };

        public string SessionId = "";
        public string Condition = "";
        public string ScenarioId = "";
        public int Seq;
        public double TSession;
        public double? TAlarm;
        public string Phase = "";
        public string Event = "";
        public string FromNode = "";
        public string ToNode = "";
        public string ObjectId = "";
        public string Value = "";
        public int RouteError;

        public static string Fmt(double t)
        {
            return t.ToString("0.000", CultureInfo.InvariantCulture);
        }

        public static string Header()
        {
            return string.Join(",", Columns);
        }

        public string ToCsvRow()
        {
            var cells = new[]
            {
                SessionId, Condition, ScenarioId, Seq.ToString(CultureInfo.InvariantCulture), Fmt(TSession),
                TAlarm.HasValue ? Fmt(TAlarm.Value) : "", Phase, Event, FromNode, ToNode, ObjectId, Value,
                RouteError.ToString(CultureInfo.InvariantCulture),
            };
            var sb = new StringBuilder();
            for (int i = 0; i < cells.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Escape(cells[i] ?? ""));
            }
            return sb.ToString();
        }

        private static string Escape(string s)
        {
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }

    public interface IEventSink
    {
        void Write(EventRecord record);
    }

    /// <summary>Keeps records in memory (tests, feedback screen).</summary>
    public sealed class ListEventSink : IEventSink
    {
        public readonly List<EventRecord> Records = new List<EventRecord>();
        public void Write(EventRecord record) { Records.Add(record); }
    }

    /// <summary>Forwards each record to several sinks.</summary>
    public sealed class MultiSink : IEventSink
    {
        private readonly IEventSink[] sinks;
        public MultiSink(params IEventSink[] sinks) { this.sinks = sinks; }
        public void Write(EventRecord record)
        {
            foreach (var s in sinks) if (s != null) s.Write(record);
        }
    }

    /// <summary>
    /// Writes one CSV file per session. Every row is flushed immediately so a crash or a
    /// headset removal never loses the events recorded so far. "\n" line endings on every platform.
    /// </summary>
    public sealed class CsvEventLogger : IEventSink, IDisposable
    {
        private StreamWriter writer;
        public string FilePath { get; private set; }

        public CsvEventLogger(string filePath)
        {
            FilePath = filePath;
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            writer = new StreamWriter(filePath, false, new UTF8Encoding(false));
            writer.Write(EventRecord.Header() + "\n");
            writer.Flush();
        }

        public void Write(EventRecord record)
        {
            if (writer == null) return;
            writer.Write(record.ToCsvRow() + "\n");
            writer.Flush();
        }

        public void Dispose()
        {
            if (writer == null) return;
            writer.Flush();
            writer.Dispose();
            writer = null;
        }
    }
}
