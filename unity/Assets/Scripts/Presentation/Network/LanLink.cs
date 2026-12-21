using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Zhulu.Presentation
{
    // Private Wi-Fi only. All socket I/O stays off the Unity thread. The host
    // accepts bounded input messages. A slow guest only receives the newest frame.
    public sealed class LanLink : IDisposable
    {
        public const int Port = 39268;
        // New map layouts, order types and projected state require matching clients.
        // Peers calculate prices, supply forecasts and gesture orders locally.
        public const string Protocol = "ZL100";
        private const int CommandLimit = 65536;
        private const int SnapshotLimit = 16777216;
        private readonly ConcurrentQueue<string> _outgoing = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _incoming = new ConcurrentQueue<string>();
        private readonly string _code;
        private readonly IPAddress _address;
        private volatile bool _quit;
        private volatile bool _suspended;
        public void Suspend(bool suspended)
        {
            _suspended=suspended;
            if(suspended) { Online=false; _socket?.Client?.Close(); }
        }
        private volatile TcpClient _socket;
        private volatile TcpListener _listener;
        private string _snapshot, _received;
        private string _ticket;
        public readonly bool Server;
        public volatile bool Online;
        public volatile string Status = "正在连接";
        public volatile int Epoch;

        public static bool Local(IPAddress address)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork) return false;
            var b=address.GetAddressBytes();
            return b[0]==10 || b[0]==127 || (b[0]==192 && b[1]==168) ||
                (b[0]==172 && b[1]>=16 && b[1]<=31) || (b[0]==169 && b[1]==254);
        }

        public static string Addresses()
        {
            var addresses=new System.Collections.Generic.List<string>();
            try
            {
                foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
                foreach (var item in network.GetIPProperties().UnicastAddresses)
                    if(Local(item.Address) && !IPAddress.IsLoopback(item.Address)) addresses.Add(item.Address.ToString());
            }
            catch (Exception) { }
            return addresses.Count>0 ? string.Join("   ",addresses) : "请在 Wi-Fi 设置中查看本机 IPv4";
        }

        public LanLink(bool server,string ip,string code)
        {
            if (code==null || code.Length!=6 || !int.TryParse(code,out int pin) || pin.ToString("D6")!=code)
                throw new ArgumentException("请输入六位房间码");
            Server=server;
            if(server && ip=="127.0.0.1") _address=IPAddress.Loopback;
            _code=code;
            if (!server && (!IPAddress.TryParse(ip,out _address) || !Local(_address)))
                throw new ArgumentException("请填写局域网 IPv4 地址");
            _ticket=server ? "" : Guid.NewGuid().ToString("N");
            new Thread(Loop){IsBackground=true,Name="Zhulu WiFi"}.Start();
        }

        public bool Send(string message)
        {
            if (!Online || string.IsNullOrEmpty(message) || _outgoing.Count>=512 ||
                message.Length>CommandLimit || Encoding.UTF8.GetByteCount(message)>CommandLimit) return false;
            _outgoing.Enqueue(message);
            return true;
        }

        public void ResetGuestSlot()
        {
            if(!Server || Online) return;
            _ticket="";
            Status="已解锁席位，等待新设备加入";
        }
        public bool Read(out string message) => _incoming.TryDequeue(out message);
        public void Publish(string json) => Interlocked.Exchange(ref _snapshot,json);
        public string Latest() => Interlocked.Exchange(ref _received,null);

        private static void Write(NetworkStream stream,string msg)
        {
            byte[] bytes=Encoding.UTF8.GetBytes(msg);
            byte[] size=BitConverter.GetBytes(IPAddress.HostToNetworkOrder(bytes.Length));
            stream.Write(size,0,size.Length);
            stream.Write(bytes,0,bytes.Length);
        }

        private static byte[] Bytes(NetworkStream stream,int n)
        {
            var bytes=new byte[n];
            for(int at=0;at<n;)
            {
                int got=stream.Read(bytes,at,n-at);
                if(got==0) throw new EndOfStreamException();
                at+=got;
            }
            return bytes;
        }

        private static string ReadFrame(NetworkStream stream,int limit)
        {
            int size=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(Bytes(stream,4),0));
            if(size<=0 || size>limit) throw new InvalidDataException();
            return Encoding.UTF8.GetString(Bytes(stream,size));
        }

        private void Exchange(TcpClient socket)
        {
            // The Unity thread can interrupt a blocking read during pause.
            // Keep a stable Socket reference and let the worker alone dispose
            // the TcpClient wrapper, whose Client property is cleared on Close.
            var peer=socket.Client;
            if(peer==null || _quit || _suspended) return;
            socket.NoDelay=true;
            socket.ReceiveTimeout=4000;
            socket.SendTimeout=4000;
            var stream=socket.GetStream();
            string header=Protocol+" "+_code+" ";
            if(Server)
            {
                if (!(peer.RemoteEndPoint is IPEndPoint endpoint) || !Local(endpoint.Address)) return;
                string hello=ReadFrame(stream,64);
                if(!hello.StartsWith(Protocol+" ",StringComparison.Ordinal))
                { Write(stream,"版本不同"); return; }
                if(!hello.StartsWith(header,StringComparison.Ordinal) || hello.Length!=header.Length+32 ||
                    (_ticket!="" && hello!=header+_ticket)) { Write(stream,"拒绝"); return; }
                _ticket=hello.Substring(header.Length);
                Write(stream,Protocol+" OK");
            }
            else
            {
                Write(stream,header+_ticket);
                string result=ReadFrame(stream,64);
                if(result!=Protocol+" OK")
                {
                    Status=result=="版本不同" ? "请双方更新到同一版本" : "房间码错误、版本不同或房间已满";
                    _quit=true;
                    return;
                }
            }
            if(_quit || _suspended) return;
            while(_outgoing.TryDequeue(out _)) {}
            while(_incoming.TryDequeue(out _)) {}
            Latest();
            Interlocked.Exchange(ref _snapshot,null);
            Epoch++;
            Online=true;
            Status="已连接";
            var clock=System.Diagnostics.Stopwatch.StartNew();
            long last=0, ping=0;
            while(!_quit && !_suspended)
            {
                for(int burst=0;burst<16 && _outgoing.TryDequeue(out string msg);burst++) Write(stream,msg);
                string state=Interlocked.Exchange(ref _snapshot,null);
                if(Server && state!=null) Write(stream,"S"+state);
                if(clock.ElapsedMilliseconds-ping>=1000) { Write(stream,"."); ping=clock.ElapsedMilliseconds; }
                if(peer.Poll(10000,SelectMode.SelectRead))
                {
                    string data=ReadFrame(stream,Server ? CommandLimit : SnapshotLimit);
                    last=clock.ElapsedMilliseconds;
                    if(data==".") continue;
                    if(!Server && data[0]=='S') Interlocked.Exchange(ref _received,data.Substring(1));
                    else if(_incoming.Count<512) _incoming.Enqueue(data);
                    else throw new InvalidDataException();
                }
                if(clock.ElapsedMilliseconds-last>7000) break;
            }
        }

        private void Loop()
        {
            try
            {
                if(Server)
                {
                    _listener=new TcpListener(_address ?? IPAddress.Any,Port);
                    _listener.Start(1);
                    Status="等待另一台设备加入";
                }
                while(!_quit)
                {
                    try
                    {
                        if(_suspended) { Thread.Sleep(250); continue; }
                        _socket=Server ? _listener.AcceptTcpClient() : new TcpClient();
                        if(_suspended) continue;
                        if(_quit) break;
                        if(!Server) _socket.Connect(_address,Port);
                        Exchange(_socket);
                    }
                    catch(Exception ex) when(ex is SocketException || ex is IOException || ex is InvalidDataException ||
                        ex is ObjectDisposedException || ex is InvalidOperationException) {}
                    finally
                    {
                        Online=false;
                        _socket?.Close();
                        if(!_quit) Status=Server ? "等待对方连接" : "未连接，正在重试";
                    }
                    if(!_quit) Thread.Sleep(750);
                }
            }
            catch(Exception ex) { Status="网络不可用 · "+ex.Message; }
            finally { _listener?.Stop(); Online=false; }
        }

        public void Dispose()
        {
            _quit=true;
            Online=false;
            _socket?.Client?.Close();
            _listener?.Stop();
        }
    }

    // Lightweight same-Wi-Fi UDP room discovery (port 39269). Pure .NET, no UnityEngine dependency.
    public sealed class LanBeacon : IDisposable
    {
        public const int BeaconPort = 39269;
        private readonly ConcurrentDictionary<string,(string Label,long Seen)> _rooms = new ConcurrentDictionary<string,(string,long)>();
        private volatile bool _quit;
        private readonly bool _host;
        private readonly string _label;
        private UdpClient _udp;
        public LanBeacon(bool host,string label="")
        {
            _host=host; _label=string.IsNullOrWhiteSpace(label)?"逐鹿房间":label;
            new Thread(Run){IsBackground=true,Name="Zhulu Beacon"}.Start();
        }
        public System.Collections.Generic.List<(string Ip,string Label)> Discovered()
        {
            var list=new System.Collections.Generic.List<(string,string)>();
            long now=DateTime.UtcNow.Ticks;
            foreach(var kv in _rooms)
                if(now-kv.Value.Seen<TimeSpan.TicksPerSecond*6) list.Add((kv.Key,kv.Value.Label));
            return list;
        }
        private void Run()
        {
            try
            {
                _udp=_host ? new UdpClient { EnableBroadcast=true } : new UdpClient(BeaconPort);
                _udp.Client.ReceiveTimeout=1000;
                byte[] payload=Encoding.UTF8.GetBytes("ZLB1|"+LanLink.Protocol+"|"+_label);
                var target=new IPEndPoint(IPAddress.Broadcast,BeaconPort);
                while(!_quit)
                {
                    if(_host)
                    {
                        try { _udp.Send(payload,payload.Length,target); } catch { }
                        Thread.Sleep(1500);
                    }
                    else
                    {
                        try
                        {
                            IPEndPoint from=null;
                            byte[] data=_udp.Receive(ref from);
                            if(from==null || !LanLink.Local(from.Address)) continue;
                            string text=Encoding.UTF8.GetString(data);
                            if(!text.StartsWith("ZLB1|"+LanLink.Protocol+"|",StringComparison.Ordinal)) continue;
                            string name=text.Substring(("ZLB1|"+LanLink.Protocol+"|").Length);
                            _rooms[from.Address.ToString()]=(name,DateTime.UtcNow.Ticks);
                        }
                        catch(SocketException) { }
                    }
                }
            }
            catch { }
        }
        public void Dispose()
        {
            _quit=true;
            try { _udp?.Close(); } catch { }
        }
    }
}
