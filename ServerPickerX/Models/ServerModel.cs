using CommunityToolkit.Mvvm.ComponentModel;
using ServerPickerX.Services.Pings;
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace ServerPickerX.Models
{
    // ObservableObject base class requires a partial class type to  
    // generate boiler plate code for common MVVM implementations
    public partial class ServerModel : ObservableObject
    {
        public string Flag { get; set; } = "";

        public string Name { get; set; } = "";

        public string Description { get; set; } = "";

        [ObservableProperty]
        public string? ping;

        [ObservableProperty]
        public string? status;
         
        [ObservableProperty]
        public string? packetLoss;

        public List<RelayModel> RelayModels { get; set; } = [];

        // Only this many servers are pinged at once, pinging every server's relays together sends hundreds of
        // requests in a burst and networks behind carrier grade NAT start refusing them
        public const int MaxConcurrentServerPings = 8;

        private static readonly SemaphoreSlim _pingLimiter = new(MaxConcurrentServerPings);

        private CancellationTokenSource? _cancelTokenSource;

        public async void PingServer(IPingService pingService)
        {
            if (this._cancelTokenSource != null)
            {
                this._cancelTokenSource.Cancel();
            }

            this._cancelTokenSource = new CancellationTokenSource();
            var cancelToken = this._cancelTokenSource.Token;

            Ping = "Pinging server";

            try
            {
                await _pingLimiter.WaitAsync(cancelToken);
            }
            catch (OperationCanceledException)
            {
                // A newer ping of this server replaced this one while it was waiting for its turn
                return;
            }

            try
            {
                await PingRelaysAsync(pingService, cancelToken);
            }
            finally
            {
                _pingLimiter.Release();
            }
        }

        private async Task PingRelaysAsync(IPingService pingService, CancellationToken cancelToken)
        {
            RelayModel? bestRelay = null;
            long bestRtt = long.MaxValue;

            // Phase 1, Find the best relay (lowest RTT)
            foreach (RelayModel relay in RelayModels)
            {
                try
                {
                    long? rtt = await pingService.SendPingAsync(
                        IPAddress.Parse(relay.IPv4),
                        TimeSpan.FromMilliseconds(800),
                        cancelToken
                        );

                    if (rtt != null && rtt < bestRtt)
                    {
                        bestRtt = rtt.Value;
                        bestRelay = relay;
                    }
                }
                catch (Exception ex) when (IsPingFailure(ex)) { }
            }

            // A newer ping of this server cancelled this one, leave the results to it
            if (cancelToken.IsCancellationRequested)
            {
                return;
            }

            if (bestRelay != null)
            {
                PacketLoss = "Probing";

                // Phase 2, Probe the best relay 4 times
                int successCount = 0;
                long finalBestRtt = long.MaxValue;
                const int probeCount = 4;

                for (int i = 0; i < probeCount; i++)
                {
                    try
                    {
                        long? rtt = await pingService.SendPingAsync(
                            IPAddress.Parse(bestRelay.IPv4),
                            TimeSpan.FromMilliseconds(2000),
                            cancelToken
                            );

                        if (rtt != null)
                        {
                            successCount++;
                            finalBestRtt = Math.Min(finalBestRtt, rtt.Value);
                        }
                    }
                    catch (Exception ex) when (IsPingFailure(ex)) { }
                }

                if (cancelToken.IsCancellationRequested)
                {
                    return;
                }

                double lossPercent = (1 - ((double)successCount / probeCount)) * 100;
                Ping = successCount > 0 ? finalBestRtt + "ms" : "";
                Status = successCount > 0 ? "✅" : "❌";
                PacketLoss = $"{lossPercent:F0}%";
            } else if (Ping == "Pinging server")
            {
                Ping = "";
                PacketLoss = "";
                Status = "❌";
            }
        }

        // PingServer is async void, an exception escaping it would terminate the app.
        // A relay that cannot be pinged only counts as a failed probe.
        private static bool IsPingFailure(Exception ex)
        {
            return ex is OperationCanceledException or PingException or FormatException or ArgumentException;
        }
    }
}
