using ServerPickerX.Services.Pings;
using System.Net;

namespace ServerPickerX.Tests.Services.Pings
{
    public class SystemPingServiceTest
    {
        [Fact]
        public async Task Test_SendPingAsync_ReturnsRoundTripTime_ForLoopback()
        {
            // Arrange
            var pingService = new SystemPingService();

            // Act
            long? result = await pingService.SendPingAsync(IPAddress.Loopback, TimeSpan.FromSeconds(2), CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.True(result >= 0);
        }

        [Fact]
        public async Task Test_SendPingAsync_Throws_WhenCancelled()
        {
            // Arrange
            var pingService = new SystemPingService();
            using var cancelTokenSource = new CancellationTokenSource();
            cancelTokenSource.Cancel();

            // Act & Assert
            // ServerModel relies on cancellation surfacing as an exception to drop replaced pings
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                pingService.SendPingAsync(IPAddress.Loopback, TimeSpan.FromSeconds(2), cancelTokenSource.Token));
        }
    }
}
