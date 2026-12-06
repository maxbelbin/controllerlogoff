using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ControllerLogoff
{
    public sealed class LogoffPlan
    {
        public DateTimeOffset UtcTime { get; private set; }
        public string NetworkTime { get { return UtcTime.ToString("HHmm", CultureInfo.InvariantCulture); } }
        public string DisplayTime { get { return UtcTime.ToString("HH:mm'Z'", CultureInfo.InvariantCulture); } }

        private LogoffPlan(DateTimeOffset utcTime) { UtcTime = utcTime; }

        public static bool TryParse(string text, DateTimeOffset now, out LogoffPlan plan)
        {
            plan = null;
            Match match = Regex.Match((text ?? "").Trim(), @"\A([01][0-9]|2[0-3]):?([0-5][0-9])[zZ]?\z");
            if (!match.Success) return false;
            now = now.ToUniversalTime();
            DateTimeOffset target = new DateTimeOffset(now.Year, now.Month, now.Day,
                int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), 0, TimeSpan.Zero);
            // HHMM means the next occurrence. After setting it, never roll it forward automatically.
            if (target <= now) target = target.AddDays(1);
            plan = new LogoffPlan(target);
            return true;
        }
    }

    public sealed class PlanState
    {
        private readonly object gate = new object();
        private LogoffPlan plan;
        private DateTimeOffset? lastReply;
        private long replyCount;
        private bool connectionOpened;

        public LogoffPlan Plan { get { lock (gate) return plan; } }
        public DateTimeOffset? LastReply { get { lock (gate) return lastReply; } }
        public long ReplyCount { get { lock (gate) return replyCount; } }

        public bool TrySet(string value, DateTimeOffset now)
        {
            LogoffPlan next;
            if (!LogoffPlan.TryParse(value, now, out next)) return false;
            lock (gate) { plan = next; lastReply = null; replyCount = 0; }
            return true;
        }

        public bool ApplyDraft(string value, DateTimeOffset now)
        {
            // A complete time is ready before the native Connect handler runs.
            // Blank/incomplete edits must not leave an older time selected invisibly.
            if (TrySet(value, now)) return true;
            Clear();
            return false;
        }

        public void Clear() { lock (gate) { plan = null; lastReply = null; replyCount = 0; } }
        public void ConnectionOpened() { lock (gate) connectionOpened = true; }
        public void ConnectionClosed()
        {
            lock (gate)
            {
                // A failed connection attempt must not discard a time entered before connecting.
                if (connectionOpened) { plan = null; lastReply = null; replyCount = 0; }
                connectionOpened = false;
            }
        }
        public void RecordReply(LogoffPlan sentPlan, DateTimeOffset now)
        {
            lock (gate)
            {
                if (!ReferenceEquals(plan, sentPlan)) return;
                lastReply = now;
                replyCount++;
            }
        }
    }
}
