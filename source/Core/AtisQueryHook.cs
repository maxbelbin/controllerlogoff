using System;
using System.Linq;
using System.Reflection;
using RossCarlson.Vatsim.Network;
using RossCarlson.Vatsim.Network.PDU;

namespace ControllerLogoff
{
    // Runtime event subscription only. The vatSys executable is never patched or replaced.
    public sealed class AtisQueryHook : IDisposable
    {
        private readonly FSDSession session;
        private readonly EventHandler<DataReceivedEventArgs<PDUClientQuery>> original;
        private readonly PlanState state;
        private readonly Func<string> ownCallsign;
        private readonly Func<string[]> controllerInfo;
        private readonly Func<bool> ready;
        private readonly Action<PDUBase> send;
        private readonly Action<Exception> report;
        private readonly Action responseSent;
        private volatile bool disposed;

        public AtisQueryHook(FSDSession session,
            EventHandler<DataReceivedEventArgs<PDUClientQuery>> original,
            PlanState state, Func<string> ownCallsign, Func<string[]> controllerInfo,
            Func<bool> ready, Action<PDUBase> send, Action<Exception> report, Action responseSent = null)
        {
            this.session = session;
            this.original = original;
            this.state = state;
            this.ownCallsign = ownCallsign;
            this.controllerInfo = controllerInfo;
            this.ready = ready;
            this.send = send;
            this.report = report;
            this.responseSent = responseSent;
            if (!HasHandler(session, original))
                throw new NotSupportedException("The native vatSys query handler was not found; no handler was changed.");
            session.ClientQueryReceived -= original;
            try { session.ClientQueryReceived += OnQuery; }
            catch { session.ClientQueryReceived += original; throw; }
        }

        private static bool HasHandler(FSDSession session, Delegate handler)
        {
            FieldInfo field = typeof(FSDSession).GetField("ClientQueryReceived", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) throw new NotSupportedException("This network-library event layout is unsupported.");
            var handlers = field.GetValue(session) as Delegate;
            return handlers != null && handlers.GetInvocationList().Contains(handler);
        }

        private void OnQuery(object sender, DataReceivedEventArgs<PDUClientQuery> args)
        {
            LogoffPlan plan = state.Plan;
            if (disposed || plan == null || args.PDU.QueryType != ClientQueryType.ATIS || !ready()
                || !string.Equals(args.PDU.To, ownCallsign(), StringComparison.OrdinalIgnoreCase))
            {
                original(sender, args);
                return;
            }
            System.Collections.Generic.IList<PDUClientQueryResponse> packets;
            try { packets = AtisResponse.Build(ownCallsign(), args.PDU.From, controllerInfo(), plan); }
            catch (Exception ex) { report(ex); original(sender, args); return; }
            try
            {
                foreach (var packet in packets) send(packet);
                state.RecordReply(plan, DateTimeOffset.UtcNow);
                if (responseSent != null) responseSent();
            }
            catch (Exception ex)
            {
                // Do not start a second response after a partial send. vatSys handles socket errors.
                report(ex);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            session.ClientQueryReceived -= OnQuery;
            if (!HasHandler(session, original)) session.ClientQueryReceived += original;
        }
    }
}
