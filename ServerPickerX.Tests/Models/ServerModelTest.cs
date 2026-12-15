using Moq;
using ServerPickerX.Factories.Models;
using ServerPickerX.Models;
using ServerPickerX.Services.Pings;
using System.Net;

namespace ServerPickerX.Tests.Models
{
    public class ServerModelTest
    {
        [Fact]
        public async Task Test_PingServer_LimitsServersPingedAtOnce()
        {
            // Arrange
            int inFlight = 0;
            int maxInFlight = 0;
            object counterLock = new();
            var pingService = new Mock<IPingService>();

            // A server pings its relays one after another, so the pings in flight equal the servers being pinged
            pingService
                .Setup(i => i.SendPingAsync(It.IsAny<IPAddress>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    lock (counterLock)
                    {
                        inFlight++;
                        maxInFlight = Math.Max(maxInFlight, inFlight);
                    }

                    await Task.Delay(20);

                    lock (counterLock)
                    {
                        inFlight--;
                    }

                    return 1L;
                });

            List<ServerModel> serverModels = ServerModelFactory.Create(ServerModel.MaxConcurrentServerPings * 3);

            // Act
            foreach (ServerModel serverModel in serverModels)
            {
                serverModel.PingServer(pingService.Object);
            }

            await WaitForPingsAsync(serverModels);

            // Assert
            Assert.InRange(maxInFlight, 2, ServerModel.MaxConcurrentServerPings);
            Assert.All(serverModels, i => Assert.Equal("✅", i.Status));
            Assert.All(serverModels, i => Assert.Equal("1ms", i.Ping));
        }

        [Fact]
        public async Task Test_PingServer_SetsFailedStatus_WhenNoRelayReplies()
        {
            // Arrange
            var pingService = new Mock<IPingService>();
            pingService
                .Setup(i => i.SendPingAsync(It.IsAny<IPAddress>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((long?)null);

            List<ServerModel> serverModels = ServerModelFactory.Create(1);

            // Act
            serverModels[0].PingServer(pingService.Object);

            await WaitForPingsAsync(serverModels);

            // Assert
            Assert.Equal("❌", serverModels[0].Status);
            Assert.Equal("", serverModels[0].Ping);
        }

        private static async Task WaitForPingsAsync(IEnumerable<ServerModel> serverModels)
        {
            var timeout = Task.Delay(TimeSpan.FromSeconds(10));

            while (serverModels.Any(i => i.Status == null || i.Ping == "Pinging server"))
            {
                Assert.False(timeout.IsCompleted, "Timed out waiting for the servers to be pinged");

                await Task.Delay(10);
            }
        }
    }
}
