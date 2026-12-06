using System;
using System.Reflection;
using RossCarlson.Vatsim.Network;
using RossCarlson.Vatsim.Network.PDU;
using vatsys;

namespace ControllerLogoff
{
    internal sealed class NetworkBridge : IDisposable
    {
        private readonly PlanState state;
        private readonly object gate = new object();
        private FSDSession boundSession;
        private AtisQueryHook hook;
        private string error;
        private string lastLoggedError;
        public string Error { get { lock (gate) return error; } }
        public bool Attached { get { lock (gate) return hook != null; } }
        public bool Connected
        {
            get { lock (gate) return boundSession != null && boundSession.Connected; }
        }

        public NetworkBridge(PlanState state) { this.state = state; }

        public void Refresh()
        {
            lock (gate)
            {
                try
                {
                    FieldInfo instanceField = typeof(Network).GetField("Instance", BindingFlags.Static | BindingFlags.NonPublic);
                    FieldInfo sessionField = typeof(Network).GetField("VATSIM", BindingFlags.Instance | BindingFlags.NonPublic);
                    MethodInfo handlerMethod = typeof(Network).GetMethod("VATSIM_ClientQueryReceived", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (instanceField == null || sessionField == null || handlerMethod == null)
                        throw new NotSupportedException("This vatSys network layout is unsupported. Send the plugin diagnostic log for an update.");
                    object network = instanceField.GetValue(null);
                    FSDSession session = network == null ? null : sessionField.GetValue(network) as FSDSession;
                    if (ReferenceEquals(session, boundSession) && hook != null) return;
                    Detach();
                    error = null;
                    if (session == null) return;
                    var original = (EventHandler<DataReceivedEventArgs<PDUClientQuery>>)Delegate.CreateDelegate(
                        typeof(EventHandler<DataReceivedEventArgs<PDUClientQuery>>), network, handlerMethod);
                    hook = new AtisQueryHook(session, original, state,
                        () => Network.Callsign, () => Network.ControllerInfo,
                        () => session.Connected, pdu => session.SendPDU(pdu), Report, ClearError);
                    boundSession = session;
                    lastLoggedError = null;
                    DiagnosticLog.Write("Attached to vatSys controller-info queries.");
                }
                catch (Exception ex) { Report(ex); }
            }
        }

        private void Report(Exception ex)
        {
            lock (gate)
            {
                error = ex.Message;
                string detail = ex.GetType().Name + ": " + ex.Message;
                if (lastLoggedError != detail) { DiagnosticLog.Write(detail); lastLoggedError = detail; }
            }
        }
        private void ClearError() { lock (gate) { error = null; lastLoggedError = null; } }
        private void Detach()
        {
            if (hook != null) { hook.Dispose(); hook = null; }
            boundSession = null;
        }
        public void Dispose() { lock (gate) Detach(); }
    }
}
