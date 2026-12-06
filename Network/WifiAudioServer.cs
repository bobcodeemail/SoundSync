using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace SoundSync.Network;

public sealed class WifiClientInfo
{
    public Guid Id { get; init; }
    public string IpAddress { get; init; } = string.Empty;
    public string Name { get; set; } = "Wi-Fi Device";
    public double VolumePercent { get; set; } = 100.0;
    public bool IsMuted { get; set; }
    public int DelayMs { get; set; }
    public string ChannelMode { get; set; } = "stereo";
    public double BassDb { get; set; }
    public double MidDb { get; set; }
    public double TrebleDb { get; set; }
}

/// <summary>
/// Zero-dependency, non-admin HTTP + bidirectional RFC 6455 WebSocket audio streaming server.
/// Streams 16-bit stereo PCM in binary frames and exchanges JSON remote-control messages in text frames.
/// </summary>
public sealed class WifiAudioServer : IDisposable
{
    private const string WsMagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private const int TargetChunkFrames = 960; // ~20ms @ 48kHz

    private readonly ConcurrentDictionary<Guid, WebSocketClient> _clients = new();
    private readonly object _batchLock = new();
    private readonly float[] _batchBuffer = new float[TargetChunkFrames * 2 * 4];
    private int _batchFrames;
    private int _batchSampleRate = 48000;
    private uint _sequenceNumber;

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private bool _disposed;

    public int Port { get; private set; } = 8765;
    public bool IsRunning { get; private set; }
    public int ConnectedClientCount => _clients.Count;
    public string LocalUrl { get; private set; } = string.Empty;

    public event Action<int>? ClientCountChanged;
    public event Action<WifiClientInfo>? ClientConnected;
    public event Action<WifiClientInfo>? ClientStateUpdated;
    public event Action<Guid>? ClientDisconnected;
    public event Action<string>? MediaCommandReceived;
    public event Action<string>? ServerError;

    public void Start(int port = 8765)
    {
        Stop();

        Port = port;
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();

        string lanIp = GetBestLocalIpv4();
        LocalUrl = $"http://{lanIp}:{port}";
        IsRunning = true;

        _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        IsRunning = false;

        if (_cts != null)
        {
            try { _cts.Cancel(); } catch { }
            _cts.Dispose();
            _cts = null;
        }

        if (_listener != null)
        {
            try { _listener.Stop(); } catch { }
            _listener = null;
        }

        foreach (var kvp in _clients)
        {
            kvp.Value.Dispose();
            ClientDisconnected?.Invoke(kvp.Key);
        }
        _clients.Clear();
        ClientCountChanged?.Invoke(0);
    }

    public void SendControlToClient(Guid clientId, object payload)
    {
        if (_clients.TryGetValue(clientId, out var client))
        {
            string json = JsonSerializer.Serialize(payload);
            byte[] wsFrame = BuildTextWsFrame(json);
            client.TryEnqueueControl(wsFrame);
        }
    }

    public void PingClient(Guid clientId)
    {
        SendControlToClient(clientId, new { type = "ping" });
    }

    public void DisconnectClient(Guid clientId)
    {
        if (_clients.TryRemove(clientId, out var client))
        {
            client.Dispose();
            ClientDisconnected?.Invoke(clientId);
            ClientCountChanged?.Invoke(_clients.Count);
        }
    }

    public void BroadcastStereoFloat(float[] stereoInterleaved, int frameCount, int sampleRate)
    {
        if (!IsRunning || _clients.IsEmpty || frameCount <= 0) return;

        lock (_batchLock)
        {
            if (_batchSampleRate != sampleRate)
            {
                _batchFrames = 0;
                _batchSampleRate = sampleRate;
            }

            int srcOffset = 0;
            while (srcOffset < frameCount)
            {
                int space = TargetChunkFrames - _batchFrames;
                int toCopy = Math.Min(space, frameCount - srcOffset);

                Array.Copy(stereoInterleaved, srcOffset * 2, _batchBuffer, _batchFrames * 2, toCopy * 2);
                _batchFrames += toCopy;
                srcOffset += toCopy;

                if (_batchFrames >= TargetChunkFrames)
                {
                    byte[] wsFrame = BuildBinaryWsFrame(_batchBuffer, _batchFrames, _batchSampleRate, ++_sequenceNumber);
                    _batchFrames = 0;

                    foreach (var client in _clients.Values)
                    {
                        client.TryEnqueueAudio(wsFrame);
                    }
                }
            }
        }
    }

    private static byte[] BuildBinaryWsFrame(float[] stereoFloat, int frameCount, int sampleRate, uint seq)
    {
        int payloadLen = 8 + frameCount * 4;
        int headerLen = payloadLen < 126 ? 2 : 4;
        byte[] frame = new byte[headerLen + payloadLen];

        frame[0] = 0x82; // FIN + Binary
        if (payloadLen < 126)
        {
            frame[1] = (byte)payloadLen;
        }
        else
        {
            frame[1] = 126;
            frame[2] = (byte)(payloadLen >> 8);
            frame[3] = (byte)(payloadLen & 0xFF);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(headerLen, 4), (uint)sampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(headerLen + 4, 4), seq);

        int outPos = headerLen + 8;
        int totalSamples = frameCount * 2;
        for (int i = 0; i < totalSamples; i++)
        {
            float clamped = Math.Clamp(stereoFloat[i], -1f, 1f);
            short s16 = (short)(clamped * 32767f);
            frame[outPos++] = (byte)(s16 & 0xFF);
            frame[outPos++] = (byte)((s16 >> 8) & 0xFF);
        }

        return frame;
    }

    private static byte[] BuildTextWsFrame(string text)
    {
        byte[] payload = Encoding.UTF8.GetBytes(text);
        int payloadLen = payload.Length;
        int headerLen = payloadLen < 126 ? 2 : 4;
        byte[] frame = new byte[headerLen + payloadLen];

        frame[0] = 0x81; // FIN + Text
        if (payloadLen < 126)
        {
            frame[1] = (byte)payloadLen;
        }
        else
        {
            frame[1] = 126;
            frame[2] = (byte)(payloadLen >> 8);
            frame[3] = (byte)(payloadLen & 0xFF);
        }

        Buffer.BlockCopy(payload, 0, frame, headerLen, payloadLen);
        return frame;
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                var tcpClient = await _listener.AcceptTcpClientAsync(ct);
                tcpClient.NoDelay = true;
                _ = Task.Run(() => HandleConnectionAsync(tcpClient, ct), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            if (IsRunning)
            {
                ServerError?.Invoke(ex.Message);
            }
        }
    }

    private async Task HandleConnectionAsync(TcpClient tcpClient, CancellationToken ct)
    {
        try
        {
            using var stream = tcpClient.GetStream();
            var headerBytes = new byte[4096];
            int totalRead = 0;

            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            readCts.CancelAfter(TimeSpan.FromSeconds(5));

            while (totalRead < headerBytes.Length)
            {
                int n = await stream.ReadAsync(headerBytes.AsMemory(totalRead, headerBytes.Length - totalRead), readCts.Token);
                if (n <= 0) { tcpClient.Dispose(); return; }
                totalRead += n;

                if (ContainsHeaderEnd(headerBytes, totalRead))
                    break;
            }

            string request = Encoding.UTF8.GetString(headerBytes, 0, totalRead);
            string[] lines = request.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) { tcpClient.Dispose(); return; }

            string requestLine = lines[0];
            string? wsKey = null;
            string userAgent = string.Empty;

            foreach (var line in lines)
            {
                if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
                    wsKey = line["Sec-WebSocket-Key:".Length..].Trim();
                else if (line.StartsWith("User-Agent:", StringComparison.OrdinalIgnoreCase))
                    userAgent = line["User-Agent:".Length..].Trim();
            }

            if (requestLine.StartsWith("GET /ws", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(wsKey))
            {
                string acceptKey = ComputeWebSocketAcceptKey(wsKey);
                string response =
                    "HTTP/1.1 101 Switching Protocols\r\n" +
                    "Upgrade: websocket\r\n" +
                    "Connection: Upgrade\r\n" +
                    $"Sec-WebSocket-Accept: {acceptKey}\r\n\r\n";

                byte[] respBytes = Encoding.ASCII.GetBytes(response);
                await stream.WriteAsync(respBytes, ct);
                await stream.FlushAsync(ct);

                string remoteIp = (tcpClient.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "Unknown";
                var info = new WifiClientInfo
                {
                    Id = Guid.NewGuid(),
                    IpAddress = remoteIp,
                    Name = GuessDeviceName(userAgent, remoteIp)
                };

                var client = new WebSocketClient(tcpClient, stream, info, OnClientTextMessage);
                _clients[info.Id] = client;
                ClientConnected?.Invoke(info);
                ClientCountChanged?.Invoke(_clients.Count);

                try
                {
                    await client.RunAsync(ct);
                }
                finally
                {
                    if (_clients.TryRemove(info.Id, out _))
                    {
                        ClientDisconnected?.Invoke(info.Id);
                        ClientCountChanged?.Invoke(_clients.Count);
                    }
                    client.Dispose();
                }
                return;
            }

            byte[] htmlBytes = Encoding.UTF8.GetBytes(WebPlayerHtml.Page);
            string httpResp =
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: text/html; charset=utf-8\r\n" +
                $"Content-Length: {htmlBytes.Length}\r\n" +
                "Cache-Control: no-store\r\n" +
                "Connection: close\r\n\r\n";

            byte[] httpHeaderBytes = Encoding.ASCII.GetBytes(httpResp);
            await stream.WriteAsync(httpHeaderBytes, ct);
            await stream.WriteAsync(htmlBytes, ct);
            await stream.FlushAsync(ct);
            tcpClient.Dispose();
        }
        catch
        {
            try { tcpClient.Dispose(); } catch { }
        }
    }

    private void OnClientTextMessage(WifiClientInfo info, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("type", out var typeProp) &&
                string.Equals(typeProp.GetString(), "media", StringComparison.OrdinalIgnoreCase) &&
                root.TryGetProperty("action", out var actionProp))
            {
                string? action = actionProp.GetString();
                if (!string.IsNullOrEmpty(action))
                {
                    MediaCommandReceived?.Invoke(action);
                }
                return;
            }

            if (root.TryGetProperty("name", out var nameProp) && !string.IsNullOrWhiteSpace(nameProp.GetString()))
                info.Name = nameProp.GetString()!.Trim();
            if (root.TryGetProperty("volume", out var volProp) && volProp.TryGetDouble(out double vol))
                info.VolumePercent = Math.Clamp(vol * 100.0, 0, 150);
            if (root.TryGetProperty("muted", out var mutedProp) && mutedProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
                info.IsMuted = mutedProp.GetBoolean();
            if (root.TryGetProperty("delayMs", out var delayProp) && delayProp.TryGetInt32(out int delay))
                info.DelayMs = Math.Clamp(delay, 0, 500);
            if (root.TryGetProperty("channelMode", out var chProp) && !string.IsNullOrEmpty(chProp.GetString()))
                info.ChannelMode = chProp.GetString()!;
            if (root.TryGetProperty("bassDb", out var bassProp) && bassProp.TryGetDouble(out double bass))
                info.BassDb = Math.Clamp(bass, -12, 12);
            if (root.TryGetProperty("midDb", out var midProp) && midProp.TryGetDouble(out double mid))
                info.MidDb = Math.Clamp(mid, -12, 12);
            if (root.TryGetProperty("trebleDb", out var trebProp) && trebProp.TryGetDouble(out double treb))
                info.TrebleDb = Math.Clamp(treb, -12, 12);

            ClientStateUpdated?.Invoke(info);
        }
        catch
        {
            // Ignore malformed client JSON
        }
    }

    private static string GuessDeviceName(string ua, string ip)
    {
        if (ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase)) return $"iPhone ({ip})";
        if (ua.Contains("iPad", StringComparison.OrdinalIgnoreCase)) return $"iPad ({ip})";
        if (ua.Contains("Android", StringComparison.OrdinalIgnoreCase)) return $"Android ({ip})";
        if (ua.Contains("Macintosh", StringComparison.OrdinalIgnoreCase)) return $"Mac ({ip})";
        if (ua.Contains("Windows", StringComparison.OrdinalIgnoreCase)) return $"Windows PC ({ip})";
        return $"Wi-Fi Device ({ip})";
    }

    private static bool ContainsHeaderEnd(byte[] buf, int len)
    {
        for (int i = 3; i < len; i++)
        {
            if (buf[i - 3] == '\r' && buf[i - 2] == '\n' && buf[i - 1] == '\r' && buf[i] == '\n')
                return true;
        }
        return false;
    }

    private static string ComputeWebSocketAcceptKey(string key)
    {
        byte[] hash = SHA1.HashData(Encoding.ASCII.GetBytes(key + WsMagicGuid));
        return Convert.ToBase64String(hash);
    }

    public static string GetBestLocalIpv4()
    {
        try
        {
            using var udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            udp.Connect("8.8.8.8", 65530);
            if (udp.LocalEndPoint is IPEndPoint ep && !IPAddress.IsLoopback(ep.Address))
                return ep.Address.ToString();
        }
        catch { }

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                if (ni.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                    ni.Description.Contains("WSL", StringComparison.OrdinalIgnoreCase)) continue;

                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(ua.Address) &&
                        !ua.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    {
                        return ua.Address.ToString();
                    }
                }
            }
        }
        catch { }

        return "127.0.0.1";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }

    private sealed class WebSocketClient : IDisposable
    {
        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly WifiClientInfo _info;
        private readonly Action<WifiClientInfo, string> _onTextMessage;
        private readonly Channel<byte[]> _audioQueue;
        private readonly Channel<byte[]> _controlQueue;
        private readonly SemaphoreSlim _signal = new(0);

        public WebSocketClient(TcpClient tcp, NetworkStream stream, WifiClientInfo info, Action<WifiClientInfo, string> onTextMessage)
        {
            _tcp = tcp;
            _stream = stream;
            _info = info;
            _onTextMessage = onTextMessage;
            _audioQueue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(60)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });
            // Dedicated unbounded priority queue so remote-control commands are NEVER dropped by audio bursts
            _controlQueue = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });
        }

        public void TryEnqueueAudio(byte[] wsFrame)
        {
            if (_audioQueue.Writer.TryWrite(wsFrame))
                _signal.Release();
        }

        public void TryEnqueueControl(byte[] wsFrame)
        {
            if (_controlQueue.Writer.TryWrite(wsFrame))
                _signal.Release();
        }

        public async Task RunAsync(CancellationToken ct)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);

            var readTask = Task.Run(async () =>
            {
                try
                {
                    await ReadFramesLoopAsync(linked.Token);
                }
                catch { }
                finally
                {
                    linked.Cancel();
                }
            }, linked.Token);

            var writeTask = Task.Run(async () =>
            {
                try
                {
                    while (!linked.Token.IsCancellationRequested)
                    {
                        await _signal.WaitAsync(linked.Token);

                        // Always flush high-priority control frames first
                        while (_controlQueue.Reader.TryRead(out var ctrlFrame))
                        {
                            await _stream.WriteAsync(ctrlFrame, linked.Token);
                        }

                        if (_audioQueue.Reader.TryRead(out var audioFrame))
                        {
                            await _stream.WriteAsync(audioFrame, linked.Token);
                        }
                    }
                }
                catch { }
                finally
                {
                    linked.Cancel();
                }
            }, linked.Token);

            await Task.WhenAny(readTask, writeTask);
            linked.Cancel();
            try { await Task.WhenAll(readTask, writeTask); } catch { }
        }

        private async Task ReadFramesLoopAsync(CancellationToken ct)
        {
            var hdr = new byte[2];
            var maskKey = new byte[4];

            while (!ct.IsCancellationRequested)
            {
                if (!await ReadExactAsync(_stream, hdr, 0, 2, ct)) break;

                int opcode = hdr[0] & 0x0F;
                bool masked = (hdr[1] & 0x80) != 0;
                long payloadLen = hdr[1] & 0x7F;

                if (payloadLen == 126)
                {
                    var ext = new byte[2];
                    if (!await ReadExactAsync(_stream, ext, 0, 2, ct)) break;
                    payloadLen = (ext[0] << 8) | ext[1];
                }
                else if (payloadLen == 127)
                {
                    var ext = new byte[8];
                    if (!await ReadExactAsync(_stream, ext, 0, 8, ct)) break;
                    payloadLen = (long)BinaryPrimitives.ReadUInt64BigEndian(ext);
                }

                if (masked && !await ReadExactAsync(_stream, maskKey, 0, 4, ct)) break;
                if (payloadLen > 65536) break;

                var payload = new byte[payloadLen];
                if (payloadLen > 0 && !await ReadExactAsync(_stream, payload, 0, (int)payloadLen, ct)) break;

                if (masked)
                {
                    for (int i = 0; i < payload.Length; i++)
                        payload[i] ^= maskKey[i & 3];
                }

                if (opcode == 0x08) break; // Close
                if (opcode == 0x09) // Ping -> reply with Pong (0x8A) so OkHttp/mobile clients never time out!
                {
                    int pLen = Math.Min(payload.Length, 125);
                    var pong = new byte[2 + pLen];
                    pong[0] = 0x8A;
                    pong[1] = (byte)pLen;
                    if (pLen > 0) Buffer.BlockCopy(payload, 0, pong, 2, pLen);
                    TryEnqueueControl(pong);
                }
                else if (opcode == 0x01 && payload.Length > 0) // Text JSON
                {
                    string json = Encoding.UTF8.GetString(payload);
                    _onTextMessage(_info, json);
                }
            }
        }

        private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buf, int offset, int count, CancellationToken ct)
        {
            int read = 0;
            while (read < count)
            {
                int n = await stream.ReadAsync(buf.AsMemory(offset + read, count - read), ct);
                if (n <= 0) return false;
                read += n;
            }
            return true;
        }

        public void Dispose()
        {
            _audioQueue.Writer.TryComplete();
            _controlQueue.Writer.TryComplete();
            try { _signal.Dispose(); } catch { }
            try { _tcp.Dispose(); } catch { }
        }
    }
}
