using System;
using System.Collections.Generic;
using System.Globalization;
using RossCarlson.Vatsim.Network;
using RossCarlson.Vatsim.Network.PDU;

namespace ControllerLogoff
{
    public static class AtisResponse
    {
        public static IList<PDUClientQueryResponse> Build(string ownCallsign, string recipient,
            string[] controllerInfo, LogoffPlan plan)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            var result = new List<PDUClientQueryResponse>();
            string[] lines = controllerInfo == null ? new string[0] : (string[])controllerInfo.Clone();
            foreach (string line in lines)
                result.Add(Packet(ownCallsign, recipient, "T", line ?? ""));
            // Preserve every existing controller-info line. Add readable text only if a line is free.
            if (lines.Length < 4)
                result.Add(Packet(ownCallsign, recipient, "T", "Planned logoff: " + plan.DisplayTime));
            // Z is the FSD ATIS logoff-time field consumed by pilot clients and VATSIM Radar.
            result.Add(Packet(ownCallsign, recipient, "Z", plan.NetworkTime + "z"));
            int total = result.Count + 1;
            result.Add(Packet(ownCallsign, recipient, "E", total.ToString(CultureInfo.InvariantCulture)));
            return result;
        }

        private static PDUClientQueryResponse Packet(string from, string to, string kind, string value)
        {
            return new PDUClientQueryResponse(from, to, ClientQueryType.ATIS,
                new List<string> { kind, value });
        }
    }
}
