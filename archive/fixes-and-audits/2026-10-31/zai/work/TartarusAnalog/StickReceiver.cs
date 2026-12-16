using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace TartarusAnalog;

internal sealed class StickReceiver : IDisposable
{
    private const int TokenSize = 16;
    private const int PacketSize = TokenSize + 2 * sizeof(float);
    private const int Port = 41762;
    private static readonly TimeSpan AxisTimeout = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan PollTimeout = TimeSpan.FromMilliseconds(500);

    private readonly Socket socket;
    private readonly byte[] token;
    private readonly CancellationTokenSource stop = new();
    private readonly Task receiveTask;
    private readonly Action<Exception> receiveError;
    private Sample? lastSample;
    private long lastPoll;

    public StickReceiver(byte[] token, Action<Exception> receiveError)
    {
        if (token.Length != TokenSize)
            throw new InvalidDataException("The Tartarus local key must be 16 bytes.");

        this.token = token;
        this.receiveError = receiveError;
        socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(IPAddress.Loopback, Port));
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        receiveTask = ReceiveAsync();
    }

    public bool HasPolled => Volatile.Read(ref lastPoll) != 0;

    public void ObservePoll() => Volatile.Write(ref lastPoll, Stopwatch.GetTimestamp());

    public Sample? Current
    {
        get
        {
            var sample = Volatile.Read(ref lastSample);
            return sample is not null && Stopwatch.GetElapsedTime(sample.Timestamp) <= AxisTimeout ? sample : null;
        }
    }

    private async Task ReceiveAsync()
    {
        // A larger buffer lets us reject packets with a valid prefix and trailing bytes.
        var buffer = new byte[ushort.MaxValue];
        var any = new IPEndPoint(IPAddress.Any, 0);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, any, stop.Token).ConfigureAwait(false);
                if (result.ReceivedBytes != PacketSize || result.RemoteEndPoint is not IPEndPoint sender ||
                    !IPAddress.IsLoopback(sender.Address) || !CryptographicOperations.FixedTimeEquals(buffer.AsSpan(0, TokenSize), token))
                    continue;

                var x = BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(TokenSize));
                var y = BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(TokenSize + sizeof(float)));
                if (!float.IsFinite(x) || !float.IsFinite(y) || MathF.Abs(x) > 1 || MathF.Abs(y) > 1)
                    continue;

                // Sender uses X-right / Y-down. The game uses X-left / Y-up and integers from -99 to 99.
                var magnitude = MathF.Sqrt(x * x + y * y);
                var scale = 99f / MathF.Max(1f, magnitude);
                Volatile.Write(ref lastSample, new Sample((int)MathF.Round(-x * scale), (int)MathF.Round(-y * scale), Stopwatch.GetTimestamp()));

                var poll = Volatile.Read(ref lastPoll);
                if (poll != 0 && Stopwatch.GetElapsedTime(poll) <= PollTimeout)
                    await socket.SendToAsync(buffer.AsMemory(0, PacketSize), SocketFlags.None, sender, stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (stop.IsCancellationRequested) { }
        catch (SocketException) when (stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            receiveError(ex);
        }
        finally
        {
            Volatile.Write(ref lastSample, null);
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        socket.Dispose();
        receiveTask.GetAwaiter().GetResult();
        stop.Dispose();
        CryptographicOperations.ZeroMemory(token);
    }

    internal sealed record Sample(int X, int Y, long Timestamp);
}
