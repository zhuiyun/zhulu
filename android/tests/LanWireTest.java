package com.zhuiyun.zhulu;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.Socket;
import java.net.SocketAddress;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;

/** Offline JVM checks against the production LanWire class. No device, DNS or server. */
public final class LanWireTest {
    private static final int MAGIC = 0x5A4C5501;
    private static int checks;

    private static final class MemorySocket extends Socket {
        private final InputStream input;
        private final ByteArrayOutputStream output = new ByteArrayOutputStream();

        MemorySocket(byte[] bytes) {
            input = new ByteArrayInputStream(bytes);
        }

        @Override public InputStream getInputStream() { return input; }
        @Override public OutputStream getOutputStream() { return output; }
        @Override public void connect(SocketAddress address) { throw new AssertionError("Unexpected connect"); }
        @Override public void connect(SocketAddress address, int t) { throw new AssertionError("Unexpected connect"); }
        @Override public void bind(SocketAddress address) { throw new AssertionError("Unexpected bind"); }
    }

    private interface Attempt { void run() throws IOException; }

    private static void check(boolean value, String message) {
        if (!value) throw new AssertionError(message);
        checks++;
    }

    private static void reject(String caseName, Attempt operation) throws IOException {
        try {
            operation.run();
        } catch (IOException expected) {
            checks++;
            return;
        }
        throw new AssertionError("Unexpected acceptance: " + caseName);
    }

    private static void addresses() throws IOException {
        for (String ip : new String[]{
                "10.0.0.1", "10.255.255.254", "172.16.0.1", "172.31.255.254", "192.168.0.1"
        }) {
            InetAddress plain = LanWire.parseAddress(ip);
            InetAddress port = LanWire.parseAddress(" " + ip + ":31718 ");
            check(plain.equals(port) && plain.getHostAddress().equals(ip), "IPv4 round trip");
        }
        for (String input : new String[]{
                null, "", "127.0.0.1", "0.0.0.0", "192.0.2.10", "255.255.255.255",
                "169.254.1.1", "224.0.0.1", "172.15.255.254", "172.32.1.1", "192.169.1.2",
                "localhost", "example.invalid", "::1", "::ffff:10.0.0.2", "10.0.0.1:88",
                "10.0.0.1:31718/path", "10.0.0.1:31718:31718", "010.0.0.4", "10.0.0.001",
                "10.0.0.256", "10.0.0.-1", "10.0.0.+1", "10.0.0", "10.0.0.", "10..0.1",
                "10.0.0.1/24", "10.0.0.1\n10.0.0.2", "123456789012345678901234567890123"
        }) reject("address " + input, () -> LanWire.parseAddress(input));
    }

    private static void subnets() throws IOException {
        LanWire.Link home = new LanWire.Link(LanWire.parseAddress("192.168.1.13"), 24);
        check(home.address().equals("192.168.1.13:31718"), "host address and port");
        check(home.accepts(LanWire.parseAddress("192.168.1.9")), "local peer");
        for (String ip : new String[]{"192.168.2.2", "192.168.1.0", "192.168.1.255", "10.0.0.2"}) {
            check(!home.accepts(LanWire.parseAddress(ip)), "non-peer " + ip);
        }
        check(!home.accepts(InetAddress.getByAddress(new byte[16])), "IPv6 peer");
        LanWire.Link small = new LanWire.Link(LanWire.parseAddress("10.0.0.5"), 30);
        check(small.accepts(LanWire.parseAddress("10.0.0.6")), "short subnet peer");
        for (int suffix : new int[]{3,4,7,8}) {
            check(!small.accepts(LanWire.parseAddress("10.0.0." + suffix)), "short subnet boundary");
        }
    }

    private static byte[] encode(String value, int limit) throws IOException {
        try (MemorySocket socket = new MemorySocket(new byte[0])) {
            LanWire.send(socket,value,limit);
            return socket.output.toByteArray();
        }
    }

    private static String decode(byte[] bytes, int limit) throws IOException {
        try (MemorySocket socket = new MemorySocket(bytes)) {
            return LanWire.read(socket,limit);
        }
    }

    private static byte[] frame(int magic, int length, byte... body) {
        return ByteBuffer.allocate(8 + body.length).putInt(magic).putInt(length).put(body).array();
    }

    private static void roundTrip(String text, int limit) throws IOException {
        byte[] body = text.getBytes(StandardCharsets.UTF_8);
        byte[] wire = encode(text,limit);
        // Independent header oracle also catches a coordinated writer/reader regression.
        check(Arrays.equals(wire,frame(MAGIC,body.length,body)), "version, big-endian length and bytes");
        check(text.equals(decode(wire,limit)), "UTF-8 round trip");
    }

    private static void byteLimits(int limit) throws IOException {
        char[] symbols = new char[limit / 3];
        Arrays.fill(symbols,'鹿');
        String exact = new String(symbols) + "ab".substring(0,limit % 3);
        check(exact.getBytes(StandardCharsets.UTF_8).length == limit, "test vector byte count");
        roundTrip(exact,limit);
        String tooLong = exact + 'x';
        reject("multibyte send > " + limit, () -> encode(tooLong,limit));
        byte[] bytes = tooLong.getBytes(StandardCharsets.UTF_8);
        reject("multibyte receive > " + limit, () -> decode(frame(MAGIC,bytes.length,bytes),limit));
    }

    private static void protocol() throws IOException {
        check(LanWire.COMMAND_BYTES == 4096 && LanWire.STATE_BYTES == 524288, "protocol limits");
        roundTrip("{\"name\":\"逐鹿 🦌\",\"text\":\"\\n\\\"\"}",LanWire.COMMAND_BYTES);
        byteLimits(LanWire.COMMAND_BYTES);
        byteLimits(LanWire.STATE_BYTES);
        reject("null payload", () -> encode(null,4096));
        reject("empty payload", () -> encode("",4096));
        reject("wrong magic", () -> decode(frame(0,1,(byte)0x41),4096));
        reject("wrong version", () -> decode(frame(MAGIC+1,1,(byte)0x41),4096));
        reject("negative length", () -> decode(frame(MAGIC,-1),4096));
        reject("zero length", () -> decode(frame(MAGIC,0),4096));
        reject("malformed UTF-8", () -> decode(frame(MAGIC,2,(byte)0xC0,(byte)0x80),4096));
        byte[] valid = encode("AB",4096);
        for (int i=0; i<valid.length; ++i) {
            byte[] partial = Arrays.copyOf(valid,i);
            reject("truncated frame at " + i, () -> decode(partial,4096));
        }
    }

    public static void main(String[] args) throws IOException {
        addresses();
        subnets();
        protocol();
        System.out.println("LanWire OK: " + checks +
                " offline checks (addresses, subnets, version, UTF-8, byte limits, truncation)");
    }
}
