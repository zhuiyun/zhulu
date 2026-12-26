using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Zhulu.Presentation
{
    // A separate, read-only stream on trusted Wi-Fi. No player ticket, ready
    // state or input queue is shared with the two participants in LanLink.
    public sealed class SpectatorLink : IDisposable
    {
        public const int Port = 39269;
        public const int Capacity = 4;
        public const string Protocol = LanLink.Protocol + "-WATCH2";
        private const int SnapshotLimit = 16 * 1024 * 1024;
        private const int CompressionThreshold = 1024;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private const int Retries = 8;
        private readonly bool _server;
        private readonly IPAddress _address;
        private readonly string _hello;
        private readonly object _gate = new object();
        private readonly HashSet<TcpClient> _clients = new HashSet<TcpClient>();
        private TcpListener _listener;
        private Lazy<byte[]> _snapshot;
        private string _received;
        private int _generation, _count;
        private bool _disposed, _suspended, _wasOnline;
        private volatile bool _online;
        private volatile string _status;

        public bool Online => _online;
        public int Count { get { lock (_gate) return _count; } }
        public string Status => _status;

        public SpectatorLink(bool server, string ip, string code)
        {
            if (code == null || code.Length != 6 || !int.TryParse(code, out int n) || n.ToString("D6") != code)
                throw new ArgumentException("请输入六位观战码");
            _server = server;
            _hello = Protocol + " " + code;
            if (server) _address = ip == "127.0.0.1" ? IPAddress.Loopback : IPAddress.Any;
            else if (!IPAddress.TryParse(ip, out _address) || !LanLink.Local(_address))
                throw new ArgumentException("请填写局域网 IPv4 地址");
            Start();
        }

        private void Start()
        {
            int generation = _generation;
            _status = _server ? "正在开启观战" : "正在连接观战";
            new Thread(() => { if (_server) Listen(generation); else Connect(generation); })
                { IsBackground = true, Name = "Zhulu Watch" }.Start();
        }

        // One complete frame retained even when the room is empty. Encode it
        // once, on the first writer thread that actually needs the bytes.
        public void Publish(string json)
        {
            if (!_server || string.IsNullOrEmpty(json) || json.Length > SnapshotLimit ||
                (json.Length > SnapshotLimit / 3 && Encoding.UTF8.GetByteCount(json) > SnapshotLimit)) return;
            lock (_gate)
            {
                if (_disposed) return;
                _snapshot = new Lazy<byte[]>(() => EncodeSnapshot(json));
                Monitor.PulseAll(_gate);
            }
        }

        public string Latest() => Interlocked.Exchange(ref _received, null);

        // WATCH2: positive byte count for plain text, negative for gzip.
        // Include the header in the immutable buffer shared by all writers.
        private static byte[] EncodeSnapshot(string json)
        {
            int size = Encoding.UTF8.GetByteCount(json);
            var plain = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                Encoding.UTF8.GetBytes(json, 0, json.Length, plain, 0);
                if (size >= CompressionThreshold)
                {
                    using var packed = new MemoryStream(size / 8 + 64);
                    packed.Position = 4;
                    using (var gzip = new GZipStream(packed, CompressionLevel.Fastest, true))
                        gzip.Write(plain, 0, size);
                    int length = (int)packed.Length - 4;
                    if (length < size)
                    {
                        var frame = packed.ToArray();
                        BitConverter.GetBytes(IPAddress.HostToNetworkOrder(-length)).CopyTo(frame, 0);
                        return frame;
                    }
                }
                var raw = new byte[size + 4];
                BitConverter.GetBytes(IPAddress.HostToNetworkOrder(size)).CopyTo(raw, 0);
                Buffer.BlockCopy(plain, 0, raw, 4, size);
                return raw;
            }
            finally { ArrayPool<byte>.Shared.Return(plain); }
        }

        // Gzip ISIZE is little-endian. Treat it as an untrusted bound, not
        // proof of length. Drain the stream to verify the trailer and CRC,
        // rejecting extra output even if the advertised size was plausible.
        private static string DecodeSnapshot(byte[] packed)
        {
            int n = packed.Length;
            if (n < 18 || packed[0] != 0x1f || packed[1] != 0x8b || packed[2] != 8)
                throw new InvalidDataException();
            int size = packed[n-4] | packed[n-3] << 8 | packed[n-2] << 16 | packed[n-1] << 24;
            if (size <= n || size > SnapshotLimit) throw new InvalidDataException();
            var plain = ArrayPool<byte>.Shared.Rent(size);
            try
            {
                using var input = new MemoryStream(packed, false);
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                for (int offset = 0; offset < size;)
                {
                    int read = gzip.Read(plain, offset, size - offset);
                    if (read == 0) throw new InvalidDataException();
                    offset += read;
                }
                if (gzip.ReadByte() != -1) throw new InvalidDataException();
                return StrictUtf8.GetString(plain, 0, size);
            }
            finally { ArrayPool<byte>.Shared.Return(plain); }
        }

        // Control frames are never compressed. Zero is a heartbeat or ACK,
        // the only accepted input from a spectator after the handshake.
        private static void Write(NetworkStream stream, byte[] data)
        {
            var length = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(data.Length));
            stream.Write(length, 0, length.Length);
            if (data.Length > 0) stream.Write(data, 0, data.Length);
        }

        private static byte[] ReadBytes(NetworkStream stream, int size)
        {
            var bytes = new byte[size];
            for (int offset = 0; offset < size;)
            {
                int n = stream.Read(bytes, offset, size - offset);
                if (n == 0) throw new EndOfStreamException();
                offset += n;
            }
            return bytes;
        }

        private static string Read(NetworkStream stream, int limit)
        {
            int length = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(ReadBytes(stream, 4), 0));
            if (length < 0)
            {
                if (limit != SnapshotLimit || length <= -SnapshotLimit) throw new InvalidDataException();
                return DecodeSnapshot(ReadBytes(stream, -length));
            }
            if (length > limit) throw new InvalidDataException();
            return length == 0 ? "" : StrictUtf8.GetString(ReadBytes(stream, length));
        }

        private static NetworkStream Stream(TcpClient client)
        {
            client.NoDelay = true;
            client.SendTimeout = client.ReceiveTimeout = 4000;
            return client.GetStream();
        }

        private static bool NetworkError(Exception e) =>
            e is SocketException || e is IOException || e is InvalidOperationException || e is InvalidDataException ||
            e is DecoderFallbackException;

        private void Listen(int generation)
        {
            var listener = new TcpListener(_address, Port);
            try
            {
                lock (_gate)
                {
                    if (_generation != generation) return;
                    listener.Start(Capacity + 4);
                    _listener = listener;
                    _status = "已开放观战";
                    _online = true;
                }
                while (true)
                {
                    var client = listener.AcceptTcpClient();
                    lock (_gate)
                    {
                        // Bound pending handshakes separately from authenticated seats.
                        if (_generation != generation || _clients.Count >= Capacity + 4 ||
                            !(client.Client.RemoteEndPoint is IPEndPoint remote) || !LanLink.Local(remote.Address))
                        {
                            client.Close();
                            continue;
                        }
                        _clients.Add(client);
                    }
                    new Thread(() => Serve(client, generation))
                        { IsBackground = true, Name = "Zhulu Watch Peer" }.Start();
                }
            }
            catch (Exception e) when (NetworkError(e))
            {
                lock (_gate)
                {
                    if (_generation != generation) return;
                    _online = false;
                    _status = "观战监听不可用，请检查端口后重试";
                }
            }
            finally { listener.Stop(); }
        }

        private void Serve(TcpClient client, int generation)
        {
            bool seated = false;
            try
            {
                var stream = Stream(client);
                string hello = Read(stream, 64);
                string reply;
                lock (_gate)
                {
                    if (generation != _generation) return;
                    if (!hello.StartsWith(Protocol + " ", StringComparison.Ordinal)) reply = "VERSION";
                    else if (hello != _hello) reply = "CODE";
                    else if (_count >= Capacity) reply = "FULL";
                    else
                    {
                        _count++;
                        seated = true;
                        reply = Protocol + " OK";
                    }
                }
                Write(stream, Encoding.UTF8.GetBytes(reply));
                if (!seated) return;

                // A peer can hold up at most its own writer. Require an ACK
                // before looking up the next frame, skipping all stale ones.
                Lazy<byte[]> last = null;
                while (true)
                {
                    Lazy<byte[]> current;
                    lock (_gate)
                    {
                        if (generation != _generation) return;
                        if (last == _snapshot) Monitor.Wait(_gate, 1000);
                        if (generation != _generation) return;
                        current = _snapshot;
                    }
                    if (current == last) Write(stream, Array.Empty<byte>());
                    else
                    {
                        byte[] frame = current.Value;
                        stream.Write(frame, 0, frame.Length);
                    }
                    last = current;
                    Read(stream, 0);
                }
            }
            catch (Exception e) when (NetworkError(e)) { }
            finally
            {
                lock (_gate)
                {
                    if (_clients.Remove(client) && seated) _count--;
                }
                client.Close();
            }
        }

        private void Connect(int generation)
        {
            for (int attempt = 0; ; attempt++)
            {
                using var client = new TcpClient();
                lock (_gate)
                {
                    if (generation != _generation) return;
                    _clients.Add(client);
                }
                try
                {
                    var connect = client.BeginConnect(_address, Port, null, null);
                    // Instant loopback connections can share an already completed
                    // result. Its wait handle belongs to the async operation.
                    if (!connect.IsCompleted && !connect.AsyncWaitHandle.WaitOne(3000))
                        throw new IOException("连接超时");
                    client.EndConnect(connect);
                    var stream = Stream(client);
                    Write(stream, Encoding.UTF8.GetBytes(_hello));
                    string reply = Read(stream, 64);
                    lock (_gate)
                    {
                        if (generation != _generation) return;
                        if (reply != Protocol + " OK")
                        {
                            // A foregrounded viewer may briefly race its previous
                            // connection while the host is waiting for the ACK.
                            if (reply == "FULL" && _wasOnline && attempt < 2) throw new IOException("等待空位");
                            _status = reply == "FULL" ? "观战席已满" :
                                reply == "CODE" ? "观战码错误" : "观战版本不同，请更新游戏";
                            return;
                        }
                        _received = null;
                        _status = "已连接观战";
                        _wasOnline = true;
                        _online = true;
                    }
                    while (true)
                    {
                        string frame = Read(stream, SnapshotLimit);
                        lock (_gate)
                        {
                            if (generation != _generation) return;
                            if (frame.Length != 0) Interlocked.Exchange(ref _received, frame);
                        }
                        Write(stream, Array.Empty<byte>());
                        attempt = 0;
                    }
                }
                catch (Exception e) when (NetworkError(e)) { }
                finally
                {
                    lock (_gate)
                    {
                        _clients.Remove(client);
                        if (generation == _generation) _online = false;
                    }
                }
                client.Close();
                lock (_gate)
                {
                    if (generation != _generation) return;
                    if (attempt >= Retries)
                    {
                        _status = "观战连接中断，请重新加入";
                        return;
                    }
                    _status = $"观战重连中 {attempt + 1}/{Retries}";
                    Monitor.Wait(_gate, 1000);
                }
            }
        }

        // Invalidate old callbacks before closing their sockets. A rapid pause
        // followed by resume cannot overwrite the replacement session's state.
        private void Stop()
        {
            _generation++;
            _online = false;
            _listener?.Stop();
            _listener = null;
            foreach (var client in _clients) client.Client?.Close();
            _clients.Clear();
            _count = 0;
            _received = null;
            Monitor.PulseAll(_gate);
        }

        public void Suspend(bool suspended)
        {
            lock (_gate)
            {
                if (_disposed || _suspended == suspended) return;
                _suspended = suspended;
                if (suspended) { Stop(); _status = "观战已暂停"; }
                else Start();
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                Stop();
                _snapshot = null;
                _status = "观战已关闭";
            }
        }
    }
}
