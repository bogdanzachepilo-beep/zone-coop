using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace ZoneCoop;

public sealed record ServerStatus(bool Ready, int RoundTripMs = 0);

public static class ServerAvailability
{
    // Native b73 uses ENet/UDP, not TCP or ICMP. Ask for VERIFY_CONNECT,
    // then cancel the pending transport before acknowledging it. ENet resets
    // ACKNOWLEDGING_CONNECT without raising a game Connect/Disconnect event.
    // No Hello, player identity, character, game slot or admin command is sent.
    public static async Task<ServerStatus> ProbeAsync(string server, CancellationToken token = default, TimeSpan? timeout = null)
    {
        GameFiles.ValidateServer(server);
        int colon = server.LastIndexOf(':');
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Connect(new IPEndPoint(IPAddress.Parse(server[..colon]), int.Parse(server[(colon + 1)..])));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(3));
        var nonce = RandomNumberGenerator.GetBytes(4);
        var request = new byte[52];
        Write16(request, 0, 0x8fff); Write16(request, 2, 1);
        request[4] = 0x82; request[5] = 0xff; Write16(request, 6, 1);
        request[10] = request[11] = 0xff;
        Write32(request, 12, 1400); Write32(request, 16, 65536); Write32(request, 20, 3);
        Write32(request, 32, 5000); Write32(request, 36, 2); Write32(request, 40, 2);
        nonce.CopyTo(request, 44);
        var clock = Stopwatch.StartNew();
        try
        {
            await udp.SendAsync(request, deadline.Token);
            while (true)
            {
                var response = await udp.ReceiveAsync(deadline.Token);
                if (!TryCancel(response.Buffer, nonce, out var cancel)) continue;
                // Repeated unsequenced cancellation is harmless if already reset;
                // send it three times so packet loss doesn't leave a pending peer.
                for (int i = 0; i < 3; i++) await udp.SendAsync(cancel, CancellationToken.None);
                return new(true, (int)clock.ElapsedMilliseconds);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(false); }
        catch (SocketException) { return new(false); }
    }
    private static bool TryCancel(byte[] data, byte[] nonce, out byte[] cancel)
    {
        cancel = [];
        if (data.Length < 2) return false;
        int header = BinaryPrimitives.ReadUInt16BigEndian(data);
        int offset = (header & 0x8000) != 0 ? 4 : 2;
        if ((header & 0x4fff) != 0 || data.Length < offset + 44) return false;
        // ENet's CONNECT is not acknowledged separately: VERIFY_CONNECT is first.
        if (data[offset] != 0x83 || data[offset + 1] != 0xff || !data.AsSpan(offset + 40, 4).SequenceEqual(nonce)) return false;
        int peer = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset + 4));
        if (peer >= 0xfff || data[offset + 6] > 3 || data[offset + 7] > 3) return false;
        if (BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset + 16)) != 3) return false;
        cancel = new byte[10]; Write16(cancel, 0, peer | (data[offset + 7] << 12));
        cancel[2] = 0x44; cancel[3] = 0xff; Write16(cancel, 4, 2);
        return true;
    }
    private static void Write16(byte[] bytes, int offset, int value) => BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset), (ushort)value);
    private static void Write32(byte[] bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), value);
}
