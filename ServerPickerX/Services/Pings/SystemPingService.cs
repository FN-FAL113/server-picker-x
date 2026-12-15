using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace ServerPickerX.Services.Pings
{
    // Pings through the Ping class, which uses the system ICMP API on Windows and starts a ping process
    // per request on Linux when the app is not root
    public class SystemPingService : IPingService
    {
        public async Task<long?> SendPingAsync(IPAddress address, TimeSpan timeout, CancellationToken cancellationToken)
        {
            using var ping = new Ping();

            try
            {
                PingReply reply = await ping.SendPingAsync(
                    address: address,
                    timeout: timeout,
                    options: new PingOptions(),
                    cancellationToken: cancellationToken
                    );

                return reply.Status == IPStatus.Success && reply.RoundtripTime >= 0 ? reply.RoundtripTime : null;
            }
            catch (PingException)
            {
                return null;
            }
        }
    }
}
