package com.zhuiyun.zhulu;

import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.net.Socket;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.Enumeration;
import java.util.Locale;

/** A single length-prefixed game message in each direction. Never resolves a host name. */
final class LanWire {
    static final int PORT = 31718;
    static final int COMMAND_BYTES = 4096;
    static final int STATE_BYTES = 512 * 1024;
    private static final int MAGIC = 0x5A4C5501; // ZLU, protocol version 1
    private static final String SUFFIX = ":" + PORT;

    static InetAddress parseAddress(String address) throws IOException {
        if (address == null || address.length() > 32) throw new IOException("地址无效");
        String host = address.trim();
        if (host.endsWith(SUFFIX)) host = host.substring(0, host.length() - SUFFIX.length());
        String[] parts = host.split("\\.", -1);
        if (parts.length != 4) throw new IOException("请填写房主的局域网 IPv4 地址");
        byte[] bytes = new byte[4];
        for (int i=0; i<4; i++) {
            if (!parts[i].matches("0|[1-9][0-9]{0,2}")) throw new IOException("地址或端口无效");
            int value = Integer.parseInt(parts[i]);
            if (value > 255) throw new IOException("地址无效");
            bytes[i] = (byte)value;
        }
        InetAddress ip = InetAddress.getByAddress(bytes);
        if (!ip.isSiteLocalAddress()) throw new IOException("仅支持私有局域网地址");
        return ip;
    }

    static final class Link {
        final InetAddress ip;
        final int netmask;
        Link(InetAddress ip, int prefix) {
            this.ip = ip;
            netmask = -1 << (32-prefix);
        }
        boolean accepts(InetAddress remote) {
            if (!(remote instanceof Inet4Address) || !remote.isSiteLocalAddress()) return false;
            int local = ByteBuffer.wrap(ip.getAddress()).getInt();
            int peer = ByteBuffer.wrap(remote.getAddress()).getInt();
            int part = peer & ~netmask;
            return (local & netmask) == (peer & netmask) && part != 0 && part != ~netmask;
        }
        String address() { return ip.getHostAddress() + SUFFIX; }
    }

    // Bind to the selected local address only, never 0.0.0.0 or the cellular/VPN interface.
    static Link findLocalLink(InetAddress peer) throws IOException {
        Enumeration<NetworkInterface> interfaces = NetworkInterface.getNetworkInterfaces();
        while (interfaces != null && interfaces.hasMoreElements()) {
            NetworkInterface net = interfaces.nextElement();
            String name = net.getName().toLowerCase(Locale.ROOT);
            if (!name.matches("(wlan|swlan|wifi|ap|softap|eth|en|usb|rndis)[0-9a-z_.-]*")) continue;
            if (!net.isUp() || net.isLoopback() || net.isPointToPoint()) continue;
            for (InterfaceAddress candidate : net.getInterfaceAddresses()) {
                InetAddress ip = candidate.getAddress();
                int prefix = candidate.getNetworkPrefixLength();
                if (!(ip instanceof Inet4Address) || !ip.isSiteLocalAddress() || prefix < 8 || prefix > 30) continue;
                Link link = new Link(ip, prefix);
                if (peer == null || link.accepts(peer)) return link;
            }
        }
        throw new IOException("请接入与对方相同的局域网");
    }

    static String read(Socket socket, int limit) throws IOException {
        DataInputStream in = new DataInputStream(socket.getInputStream());
        if (in.readInt() != MAGIC) throw new IOException("版本不匹配");
        int n = in.readInt();
        if (n <= 0 || n > limit) throw new IOException("消息长度无效");
        byte[] bytes = new byte[n];
        in.readFully(bytes);
        return StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
    }

    static void send(Socket socket, String value, int limit) throws IOException {
        if (value == null || value.length() > limit) throw new IOException("消息过大");
        byte[] bytes = value.getBytes(StandardCharsets.UTF_8);
        if (bytes.length == 0 || bytes.length > limit) throw new IOException("消息长度无效");
        DataOutputStream out = new DataOutputStream(socket.getOutputStream());
        out.writeInt(MAGIC);
        out.writeInt(bytes.length);
        out.write(bytes);
        out.flush();
    }
}
