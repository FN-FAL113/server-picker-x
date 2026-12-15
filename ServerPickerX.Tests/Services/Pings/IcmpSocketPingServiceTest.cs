using Moq;
using ServerPickerX.Services.Loggers;
using ServerPickerX.Services.Pings;
using ServerPickerX.Tests.Attributes;
using System.Net;
using System.Net.Sockets;

namespace ServerPickerX.Tests.Services.Pings
{
    public class IcmpSocketPingServiceTest
    {
        private readonly Mock<ILoggerService> _loggerService = new();

        [Fact]
        public void Test_BuildEchoRequest_WritesTypeAndSequence()
        {
            // Act
            byte[] packet = IcmpSocketPingService.BuildEchoRequest(0x1234);

            // Assert
            Assert.Equal(40, packet.Length);
            Assert.Equal(8, packet[0]); // Echo request
            Assert.Equal(0x12, packet[6]);
            Assert.Equal(0x34, packet[7]);
        }

        [Fact]
        public void Test_TryParseEchoReply_ReadsSequence()
        {
            // Arrange
            byte[] packet = new byte[40];
            packet[0] = 0; // Echo reply
            packet[6] = 0xAB;
            packet[7] = 0xCD;

            // Act
            bool parsed = IcmpSocketPingService.TryParseEchoReply(packet, out ushort sequence);

            // Assert
            Assert.True(parsed);
            Assert.Equal(0xABCD, sequence);
        }

        [Theory]
        [InlineData(8, 40)] // Echo request
        [InlineData(3, 40)] // Destination unreachable
        [InlineData(0, 7)] // Shorter than the ICMP header
        public void Test_TryParseEchoReply_RejectsOtherMessages(byte type, int length)
        {
            // Arrange
            byte[] packet = new byte[length];
            packet[0] = type;

            // Act
            bool parsed = IcmpSocketPingService.TryParseEchoReply(packet, out _);

            // Assert
            Assert.False(parsed);
        }

        [Fact]
        public async Task Test_SendPingAsync_UsesFallback_WhenSocketUnavailable()
        {
            // Arrange
            int socketsCreated = 0;
            var fallbackPingService = new Mock<IPingService>();
            fallbackPingService
                .Setup(i => i.SendPingAsync(It.IsAny<IPAddress>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(5L);

            using var pingService = new IcmpSocketPingService(_loggerService.Object, fallbackPingService.Object, () =>
            {
                socketsCreated++;

                // ping_group_range excludes the user's group
                throw new SocketException((int)SocketError.AccessDenied);
            });

            // Act
            long?[] results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
                pingService.SendPingAsync(IPAddress.Loopback, TimeSpan.FromSeconds(1), CancellationToken.None)));

            // Assert
            Assert.All(results, i => Assert.Equal(5L, i));
            Assert.Equal(1, socketsCreated);
            fallbackPingService.Verify(i => i.SendPingAsync(IPAddress.Loopback, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
            _loggerService.Verify(i => i.LogWarningAsync(It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task Test_SendPingAsync_UsesFallback_ForIPv6()
        {
            // Arrange
            int socketsCreated = 0;
            var fallbackPingService = new Mock<IPingService>();
            fallbackPingService
                .Setup(i => i.SendPingAsync(IPAddress.IPv6Loopback, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(5L);

            using var pingService = new IcmpSocketPingService(_loggerService.Object, fallbackPingService.Object, () =>
            {
                socketsCreated++;

                return new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Icmp);
            });

            // Act
            long? result = await pingService.SendPingAsync(IPAddress.IPv6Loopback, TimeSpan.FromSeconds(1), CancellationToken.None);

            // Assert
            Assert.Equal(5L, result);
            Assert.Equal(0, socketsCreated);
        }

        [LinuxFact]
        public async Task Test_SendPingAsync_SendsConcurrentPingsThroughOneSocket()
        {
            // Arrange
            int socketsCreated = 0;

            // A strict mock throws when called, so every reply has to come through the shared socket
            var fallbackPingService = new Mock<IPingService>(MockBehavior.Strict);

            using var pingService = new IcmpSocketPingService(_loggerService.Object, fallbackPingService.Object, () =>
            {
                Interlocked.Increment(ref socketsCreated);

                return new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Icmp);
            });

            // Act
            long?[] results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ =>
                pingService.SendPingAsync(IPAddress.Loopback, TimeSpan.FromSeconds(2), CancellationToken.None)));

            // Assert
            Assert.All(results, i => Assert.NotNull(i));
            Assert.Equal(1, socketsCreated);
        }

        [LinuxFact]
        public async Task Test_SendPingAsync_ReturnsNull_WhenNoReply()
        {
            // Arrange
            var fallbackPingService = new Mock<IPingService>(MockBehavior.Strict);

            using var pingService = new IcmpSocketPingService(_loggerService.Object, fallbackPingService.Object, () =>
                new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Icmp));

            // Act
            // TEST-NET-1 is reserved for documentation and never answers
            long? result = await pingService.SendPingAsync(IPAddress.Parse("192.0.2.1"), TimeSpan.FromMilliseconds(300), CancellationToken.None);

            // Assert
            Assert.Null(result);
        }
    }
}
