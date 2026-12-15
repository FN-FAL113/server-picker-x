using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace ServerPickerX.Services.Pings
{
    public interface IPingService
    {
        // Sends one ICMP echo request and returns the round trip time in milliseconds,
        // or null when no reply arrived within the timeout
        Task<long?> SendPingAsync(IPAddress address, TimeSpan timeout, CancellationToken cancellationToken);
    }
}
