using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using ZoneCoop;

static class ServerTests
{
    public static async Task Run(Func<string, Func<Task>, Task> test)
    {
        static void Assert(bool ok) { if (!ok) throw new Exception("Server probe assertion failed"); }
        await test("unanswered UDP port stays unavailable", async () =>
        {
            using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var endpoint = (IPEndPoint)silent.Client.LocalEndPoint!;
            Assert(!(await ServerAvailability.ProbeAsync("127.0.0.1:" + endpoint.Port, timeout: TimeSpan.FromMilliseconds(120))).Ready);
        });
        await test("ENet response enables play and pending peer is cancelled", async () =>
        {
            using var native = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var endpoint = (IPEndPoint)native.Client.LocalEndPoint!;
            var pending = ServerAvailability.ProbeAsync("127.0.0.1:" + endpoint.Port, limit.Token);
            var incoming = await native.ReceiveAsync(limit.Token); var request = incoming.Buffer;
            Assert(request.Length == 52 && request[4] == 0x82 && request[5] == 0xff);
            Assert(BinaryPrimitives.ReadUInt32BigEndian(request.AsSpan(20)) == 3);
            var response = new byte[48]; response[0] = 0x90; response[4] = 0x83; response[5] = 0xff;
            response[9] = 7; response[10] = 1; response[11] = 2; response[23] = 3;
            request.AsSpan(44, 4).CopyTo(response.AsSpan(44));
            var wrongNonce = (byte[])response.Clone(); wrongNonce[44] ^= 0xff;
            await native.SendAsync(new byte[] { 0x80 }, incoming.RemoteEndPoint, limit.Token);
            await native.SendAsync(wrongNonce, incoming.RemoteEndPoint, limit.Token);
            await Task.Delay(30, limit.Token); Assert(!pending.IsCompleted);
            await native.SendAsync(response, incoming.RemoteEndPoint, limit.Token);
            Assert((await pending).Ready);
            for (int i = 0; i < 3; i++)
            {
                var cancel = (await native.ReceiveAsync(limit.Token)).Buffer;
                Assert(cancel.Length == 10 && BinaryPrimitives.ReadUInt16BigEndian(cancel) == 0x2007 && cancel[2] == 0x44 && cancel[3] == 0xff);
            }
        });
        await test("cancelled status check exits without launching", async () =>
        {
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            try { await ServerAvailability.ProbeAsync("127.0.0.1:27961", cancel.Token); throw new Exception("Cancellation ignored"); }
            catch (OperationCanceledException) { }
        });
    }
}
