using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RossCarlson.Vatsim.Network;
using RossCarlson.Vatsim.Network.PDU;

namespace ControllerLogoff
{
    internal static class Program
    {
        private static int cases;
        private static void Check(bool condition, string name)
        {
            cases++;
            if (!condition) throw new Exception("FAIL: " + name);
            Console.WriteLine("PASS: " + name);
        }
        private static void Raise(FSDSession session, ClientQueryType type, string recipient = "SY_TWR")
        {
            var pdu = new PDUClientQuery("SERVER", recipient, type, new List<string>());
            typeof(FSDSession).GetMethod("RaiseClientQueryReceived", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(session, new object[] { pdu });
        }
        private static void Main()
        {
            var now = new DateTimeOffset(2026, 12, 4, 13, 0, 0, TimeSpan.Zero);
            LogoffPlan plan;
            foreach (string text in new[] { "1430", "14:30", "1430Z", "14:30z", " 1430 " })
                Check(LogoffPlan.TryParse(text, now, out plan) && plan.NetworkTime == "1430", "Accept UTC " + text);
            foreach (string text in new[] { "", "2400", "1260", "14", "2:30", "14:300", "1430zz", "-100", "1430\r\n:T:bad", "14 30", "1\u066230" })
                Check(!LogoffPlan.TryParse(text, now, out plan), "Reject invalid input " + text.Replace("\r\n", "[newline]"));
            Check(LogoffPlan.TryParse("0010", now, out plan) && plan.UtcTime.Day == 5, "UTC midnight rolls once to tomorrow");
            var singaporeNow = new DateTimeOffset(2026, 12, 4, 21, 0, 0, TimeSpan.FromHours(8));
            Check(LogoffPlan.TryParse("1430", singaporeNow, out plan) && plan.UtcTime.Hour == 14 && plan.UtcTime.Day == 4, "UTC is independent of local timezone");
            var state = new PlanState();
            state.TrySet("1430", now);
            plan = state.Plan;
            var lines = new[] { "Sydney Tower", "Charts https //example.test/charts", "Extending AU1" };
            var packets = AtisResponse.Build("SY_TWR", "SERVER", lines, plan);
            Check(packets.Count == 6 && packets[4].Serialize() == "$CRSY_TWR:SERVER:ATIS:Z:1430z", "Actual host PDU serializes the Z field");
            Check(packets.Last().Serialize() == "$CRSY_TWR:SERVER:ATIS:E:6", "E counts all T, Z, and E records");
            Check(packets.Take(3).Select(p => p.Payload[1]).SequenceEqual(lines), "Preserve existing controller info and sector extensions");
            Check(lines.Length == 3 && lines[0] == "Sydney Tower", "Never mutate the original controller information");
            var fullInfo = new[] { "one", "two", "three", "four" };
            packets = AtisResponse.Build("SY_TWR", "SERVER", fullInfo, plan);
            Check(packets.Count(p => p.Payload[0] == "T") == 4 && packets.Count(p => p.Payload[0] == "Z") == 1, "A full four-line profile still sends logoff without adding a fifth text line");
            packets = AtisResponse.Build("SY_TWR", "PILOT1", null, plan);
            Check(packets.Count == 3 && packets.Last().Payload[1] == "3", "An empty controller-info field produces a complete reply");
            state.RecordReply(plan, now.AddMinutes(2));
            Check(ReferenceEquals(state.Plan, plan) && state.Plan.UtcTime < now.AddDays(1), "An overdue time never rolls forward by itself");
            state.Clear(); state.RecordReply(plan, now);
            Check(state.Plan == null && state.LastReply == null && state.ReplyCount == 0, "Clear discards old plan and in-flight response status");
            state.TrySet("1430", now); state.ConnectionClosed();
            Check(state.Plan != null, "Failed connection attempts keep the time prepared before login");
            state.ConnectionOpened(); state.ConnectionClosed();
            Check(state.Plan == null, "A completed session clears its time before the next login");
            state.ConnectionOpened(); state.TrySet("1500", now);
            Check(state.Plan.NetworkTime == "1500", "A new session can set its own time");
            state.ConnectionClosed();

            var session = new FSDSession(new ClientProperties("Offline checks", new Version(1, 0), 0, ""));
            var typedState = new PlanState();
            foreach (string partial in new[] { "1", "14", "143" }) typedState.ApplyDraft(partial, now);
            Check(typedState.Plan == null, "Incomplete typing cannot publish a guessed logoff time");
            typedState.ApplyDraft("1430", now); typedState.ConnectionOpened();
            Check(typedState.Plan != null && typedState.Plan.NetworkTime == "1430", "A complete typed time is ready on Connect without Set");
            typedState.ApplyDraft("14", now);
            Check(typedState.Plan == null, "Editing a time removes the stale previous draft");
            Check(!typedState.ApplyDraft("2460", now) && typedState.Plan == null, "Invalid pasted times cannot be advertised");
            typedState.ApplyDraft("1500", now); typedState.ApplyDraft("", now);
            Check(typedState.Plan == null, "Deleting the box clears the selected time without a Clear button");
            var sent = new List<PDUBase>();
            int nativeCalls = 0, otherSubscriberCalls = 0;
            bool online = true;
            EventHandler<DataReceivedEventArgs<PDUClientQuery>> original = (s, e) => nativeCalls++;
            session.ClientQueryReceived += original;
            session.ClientQueryReceived += (s, e) => otherSubscriberCalls++;
            state.TrySet("1430", now);
            var hook = new AtisQueryHook(session, original, state, () => "SY_TWR", () => lines,
                () => online, p => sent.Add(p), ex => { throw ex; });
            Raise(session, ClientQueryType.ATIS);
            Check(sent.Count == 6 && nativeCalls == 0 && otherSubscriberCalls == 1, "ATIS hook replaces one native batch while preserving other subscribers");
            Check(state.ReplyCount == 1 && state.LastReply.HasValue, "Status changes only after a complete response");
            Raise(session, ClientQueryType.Capabilities);
            Check(nativeCalls == 1 && sent.Count == 6, "Non-ATIS protocol queries use the native handler");
            Raise(session, ClientQueryType.ATIS, "OTHER_TWR");
            Check(nativeCalls == 2 && sent.Count == 6, "Unrelated recipient uses the native handler");
            online = false; Raise(session, ClientQueryType.ATIS);
            Check(nativeCalls == 3 && sent.Count == 6, "Disconnected state cannot publish a time");
            online = true; state.Clear(); Raise(session, ClientQueryType.ATIS);
            Check(nativeCalls == 4 && sent.Count == 6, "No plan preserves normal vatSys responses");
            hook.Dispose(); hook.Dispose(); Raise(session, ClientQueryType.ATIS);
            Check(nativeCalls == 5, "Disposal restores the original handler exactly once");
            state.TrySet("1500", now);
            using (var reattached = new AtisQueryHook(session, original, state, () => "SY_TWR", () => lines,
                () => true, p => sent.Add(p), ex => { throw ex; }))
            {
                Raise(session, ClientQueryType.ATIS);
                Check(sent.Count == 12 && sent[sent.Count - 2].Serialize().EndsWith(":Z:1500z"), "Reattachment publishes an updated time without duplicate batches");
            }
            bool missingRejected = false;
            var freshSession = new FSDSession(new ClientProperties("Offline checks", new Version(1, 0), 0, ""));
            try
            {
                new AtisQueryHook(freshSession, original, state, () => "SY_TWR", () => lines,
                    () => true, p => sent.Add(p), ex => { });
            }
            catch (NotSupportedException) { missingRejected = true; }
            Check(missingRejected, "An unsupported event layout fails before replacing a handler");
            var failureState = new PlanState(); failureState.TrySet("1500", now);
            int errors = 0, attempts = 0, failureNative = 0;
            EventHandler<DataReceivedEventArgs<PDUClientQuery>> failureHandler = (s, e) => failureNative++;
            freshSession.ClientQueryReceived += failureHandler;
            using (var failureHook = new AtisQueryHook(freshSession, failureHandler, failureState, () => "SY_TWR", () => lines,
                () => true, p => { if (++attempts == 2) throw new InvalidOperationException("Simulated send failure"); }, ex => errors++))
            {
                Raise(freshSession, ClientQueryType.ATIS);
                Check(errors == 1 && attempts == 2 && failureNative == 0 && failureState.ReplyCount == 0,
                    "A partial send reports failure without duplicating the response or claiming publication");
            }
            Raise(freshSession, ClientQueryType.ATIS);
            Check(failureNative == 1, "Native handling is restored after a send failure");
            Console.WriteLine("Completed " + cases + " checks using the official network assembly. No VATSIM connection was made.");
        }
    }
}
