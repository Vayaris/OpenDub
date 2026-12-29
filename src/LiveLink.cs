using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

// Only control packets travel over this link. No media, captions, paths or sound.
internal sealed class LiveLink : IDisposable
{
    internal record Packet(string op, long time = 0, long position = 0, string value = null);
    readonly TcpClient client;
    readonly SslStream stream;
    readonly SemaphoreSlim sending = new(1, 1);
    public bool Host { get; }
    public long ClockOffset { get; private set; }
    public int RoundTrip { get; private set; }
    public long HostTime => Environment.TickCount64 + ClockOffset;

    public static bool Private(IPAddress ip)
    {
        if (ip?.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 127 || b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168;
    }

    LiveLink(TcpClient socket, string pin)
    {
        client = socket;
        client.NoDelay = true;
        Host = pin == null;
        stream = Host ? new SslStream(client.GetStream()) :
            new SslStream(client.GetStream(), false, (_, cert, _, _) =>
                cert != null && cert.GetCertHashString(HashAlgorithmName.SHA256) == pin);
    }

    public static async Task<LiveLink> Listen(IPAddress bind, string scene, Action<string> invitation, CancellationToken token)
    {
        if (!Private(bind)) throw new InvalidDataException("LAN IPv4");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest("CN=OpenDub", key, HashAlgorithmName.SHA256);
        using var ephemeral = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(3));
        // Schannel needs a user key container. The loader releases it on dispose.
        using var cert = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), null);
        var secret = RandomNumberGenerator.GetBytes(24);
        using var socket = new TcpListener(bind, 0);
        socket.Start(1);
        invitation($"OD1:{socket.LocalEndpoint}:{cert.GetCertHashString(HashAlgorithmName.SHA256)}:{Convert.ToHexString(secret)}");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        var remote = await socket.AcceptTcpClientAsync(deadline.Token);
        socket.Stop();
        var link = new LiveLink(remote, null);
        try
        {
            if (!Private(((IPEndPoint)remote.Client.RemoteEndPoint).Address)) throw new InvalidDataException("LAN IPv4");
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            await link.stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions {
                ServerCertificate = cert, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, deadline.Token);
            var auth = await link.Read(deadline.Token);
            if (auth.op != "invite" || auth.value?.Length != 48 ||
                !CryptographicOperations.FixedTimeEquals(secret, Convert.FromHexString(auth.value)))
                throw new AuthenticationException();
            var identity = await link.Read(deadline.Token);
            if (identity.op != "scene" || scene != identity.value)
            {
                await link.Send(new("mismatch"), deadline.Token);
                throw new InvalidDataException("Project / video");
            }
            await link.Send(new("ready"), deadline.Token);
            for (int i = 0; i < 5; i++)
            {
                if ((await link.Read(deadline.Token)).op != "ping") throw new InvalidDataException();
                await link.Send(new("clock", Environment.TickCount64), deadline.Token);
            }
            if ((await link.Read(deadline.Token)).op != "ready") throw new InvalidDataException();
            return link;
        }
        catch { link.Dispose(); throw; }
    }

    public static async Task<LiveLink> Join(string invitation, string scene, CancellationToken token)
    {
        var fields = invitation.Trim().Split(':');
        if (fields.Length != 5 || fields[0] != "OD1" || !IPAddress.TryParse(fields[1], out var ip) || !Private(ip) ||
            !ushort.TryParse(fields[2], out var port) || port < 1024 ||
            fields[3].Length != 64 || fields[4].Length != 48 || !fields[3].All(Uri.IsHexDigit) || !fields[4].All(Uri.IsHexDigit))
            throw new InvalidDataException("OpenDub invitation");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var socket = new TcpClient(AddressFamily.InterNetwork);
        try { await socket.ConnectAsync(ip, port, deadline.Token); }
        catch { socket.Dispose(); throw; }
        var link = new LiveLink(socket, fields[3]);
        try
        {
            await link.stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions {
                TargetHost = "OpenDub", EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, deadline.Token);
            await link.Send(new("invite", value: fields[4]), deadline.Token);
            await link.Send(new("scene", value: scene), deadline.Token);
            if ((await link.Read(deadline.Token)).op != "ready") throw new InvalidDataException("Project / video");
            link.RoundTrip = int.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                long t = Environment.TickCount64;
                await link.Send(new("ping"), deadline.Token);
                var response = await link.Read(deadline.Token);
                long rtt = Environment.TickCount64 - t;
                if (response.op != "clock" || response.time < 0 || response.time > long.MaxValue / 2) throw new InvalidDataException();
                if (rtt < link.RoundTrip)
                {
                    link.RoundTrip = (int)rtt;
                    link.ClockOffset = response.time - (t + rtt / 2);
                }
            }
            await link.Send(new("ready"), deadline.Token);
            return link;
        }
        catch { link.Dispose(); throw; }
    }

    public async Task Send(Packet packet, CancellationToken token)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(packet);
        if (data.Length > 1024) throw new InvalidDataException();
        byte[] frame = new byte[4 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, data.Length);
        data.CopyTo(frame, 4);
        await sending.WaitAsync(token);
        try { await stream.WriteAsync(frame, token); }
        finally { sending.Release(); }
    }

    public async Task<Packet> Read(CancellationToken token)
    {
        byte[] head = new byte[4];
        await stream.ReadExactlyAsync(head, token);
        int length = BinaryPrimitives.ReadInt32BigEndian(head);
        if (length is < 2 or > 1024) throw new InvalidDataException();
        var data = new byte[length];
        await stream.ReadExactlyAsync(data, token);
        return JsonSerializer.Deserialize<Packet>(data) ?? throw new InvalidDataException();
    }

    public void Dispose()
    {
        client.Dispose();
        stream.Dispose();
    }
}

