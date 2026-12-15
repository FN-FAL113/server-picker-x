using ServerPickerX.Services.Loggers;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ServerPickerX.Services.Pings
{
    // Sends every echo request through one unprivileged ICMP datagram socket (allowed by net.ipv4.ping_group_range),
    // so the kernel stamps all of them with the same identifier. The Ping class starts a ping process per request
    // when the app is not root, every request then gets a new identifier and carrier grade NATs count each one as a
    // new session, pinging all relays at once fills the session limit and the NAT refuses the rest of the pings
    // with "admin prohibited filter". Replies are matched to their request by the sequence number.
    public sealed class IcmpSocketPingService : IPingService, IDisposable
    {
        private const byte EchoRequestType = 8;
        private const byte EchoReplyType = 0;
        private const int HeaderLength = 8;
        private const int PayloadLength = 32;

        private readonly ILoggerService _loggerService;
        private readonly IPingService _fallbackPingService;
        private readonly Func<Socket> _socketFactory;
        private readonly ConcurrentDictionary<ushort, PendingEcho> _pendingEchoes = new();
        private readonly Lock _socketLock = new();
        private Socket? _socket;
        private bool _socketUnavailable;
        private int _sequence = -1;

        public IcmpSocketPingService(ILoggerService loggerService)
            : this(loggerService, new SystemPingService(), CreateSocket)
        {
        }

        public IcmpSocketPingService(ILoggerService loggerService, IPingService fallbackPingService, Func<Socket> socketFactory)
        {
            _loggerService = loggerService;
            _fallbackPingService = fallbackPingService;
            _socketFactory = socketFactory;
        }

        public async Task<long?> SendPingAsync(IPAddress address, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Socket? socket = address.AddressFamily == AddressFamily.InterNetwork ? GetSocket() : null;

            if (socket == null)
            {
                return await _fallbackPingService.SendPingAsync(address, timeout, cancellationToken);
            }

            ushort sequence = (ushort)Interlocked.Increment(ref _sequence);
            var pendingEcho = new PendingEcho(address);

            // Only possible with 65536 requests in flight
            if (!_pendingEchoes.TryAdd(sequence, pendingEcho))
            {
                return null;
            }

            try
            {
                using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutSource.CancelAfter(timeout);

                long sentTimestamp = Stopwatch.GetTimestamp();

                await socket.SendToAsync(BuildEchoRequest(sequence), SocketFlags.None, new IPEndPoint(address, 0), timeoutSource.Token);

                long replyTimestamp = await pendingEcho.Reply.Task.WaitAsync(timeoutSource.Token);

                return (long)Stopwatch.GetElapsedTime(sentTimestamp, replyTimestamp).TotalMilliseconds;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Timed out
                return null;
            }
            catch (SocketException)
            {
                // Network unreachable and the like
                return null;
            }
            catch (ObjectDisposedException)
            {
                // The socket failed while this request was in flight, the next requests use the fallback
                return null;
            }
            finally
            {
                _pendingEchoes.TryRemove(sequence, out _);
            }
        }

        public static byte[] BuildEchoRequest(ushort sequence)
        {
            byte[] packet = new byte[HeaderLength + PayloadLength];

            // Code, checksum and identifier stay 0, the kernel writes the socket's identifier and the checksum
            packet[0] = EchoRequestType;
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(6), sequence);

            return packet;
        }

        public static bool TryParseEchoReply(ReadOnlySpan<byte> packet, out ushort sequence)
        {
            sequence = 0;

            // Datagram ICMP sockets receive the ICMP message without the IP header
            if (packet.Length < HeaderLength || packet[0] != EchoReplyType)
            {
                return false;
            }

            sequence = BinaryPrimitives.ReadUInt16BigEndian(packet[6..]);

            return true;
        }

        public void Dispose()
        {
            lock (_socketLock)
            {
                _socket?.Dispose();
                _socket = null;
                _socketUnavailable = true;
            }
        }

        private static Socket CreateSocket()
        {
            return new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Icmp);
        }

        private Socket? GetSocket()
        {
            lock (_socketLock)
            {
                if (_socket != null || _socketUnavailable)
                {
                    return _socket;
                }

                Socket? socket = null;

                try
                {
                    socket = _socketFactory();

                    // Binding to port 0 makes the kernel pick the one identifier all requests of this socket are sent with,
                    // receiving replies also needs a bound socket
                    socket.Bind(new IPEndPoint(IPAddress.Any, 0));

                    _socket = socket;

                    _ = ReceiveRepliesAsync(socket);
                }
                catch (SocketException ex)
                {
                    socket?.Dispose();

                    // ping_group_range excludes the user's group, ping processes still work through their own capabilities
                    _socketUnavailable = true;

                    _ = _loggerService.LogWarningAsync($"ICMP socket unavailable, pinging through ping processes instead: {ex.Message}");
                }

                return _socket;
            }
        }

        private async Task ReceiveRepliesAsync(Socket socket)
        {
            byte[] buffer = new byte[1500];
            EndPoint anyEndPoint = new IPEndPoint(IPAddress.Any, 0);

            while (true)
            {
                SocketReceiveFromResult result;

                try
                {
                    result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, anyEndPoint);
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception ex) when (ex is SocketException or InvalidOperationException)
                {
                    lock (_socketLock)
                    {
                        _socket = null;
                        _socketUnavailable = true;
                    }

                    socket.Dispose();

                    await _loggerService.LogWarningAsync($"ICMP socket failed, pinging through ping processes instead: {ex.Message}");

                    return;
                }

                if (TryParseEchoReply(buffer.AsSpan(0, result.ReceivedBytes), out ushort sequence) &&
                    _pendingEchoes.TryGetValue(sequence, out PendingEcho? pendingEcho) &&
                    result.RemoteEndPoint is IPEndPoint remoteEndPoint &&
                    remoteEndPoint.Address.Equals(pendingEcho.Address))
                {
                    pendingEcho.Reply.TrySetResult(Stopwatch.GetTimestamp());
                }
            }
        }

        private sealed class PendingEcho(IPAddress address)
        {
            public IPAddress Address { get; } = address;

            // Completes with the timestamp the reply arrived at, continuations run off the receive loop
            public TaskCompletionSource<long> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
