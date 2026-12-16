package com.zhuiyun.zhulu;

import android.webkit.JavascriptInterface;
import android.webkit.WebView;

import org.json.JSONObject;

import java.io.Closeable;
import java.io.IOException;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.util.Set;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.RejectedExecutionException;
import java.util.concurrent.ScheduledFuture;
import java.util.concurrent.ScheduledThreadPoolExecutor;
import java.util.concurrent.SynchronousQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicLong;

/** One room, one request per connection. JS owns room codes, simulation and guest visibility. */
public final class LanBridge {
    private final WebView game;
    private final AtomicLong nextId = new AtomicLong();
    private final ConcurrentHashMap<String, ArrayBlockingQueue<String>> pending = new ConcurrentHashMap<>();
    private final Set<Socket> sockets = ConcurrentHashMap.newKeySet();
    private final ThreadPoolExecutor workers = new ThreadPoolExecutor(
            0, 4, 10, TimeUnit.SECONDS, new SynchronousQueue<Runnable>());
    private final ScheduledThreadPoolExecutor deadlines = new ScheduledThreadPoolExecutor(1);
    private volatile ServerSocket listener;
    private volatile int epoch;
    private volatile boolean destroyed;
    private volatile boolean background;
    private volatile String roomStatus = "{\"error\":\"尚未开房\"}";
    private LanWire.Link expected;
    private Thread roomThread;

    LanBridge(WebView game) {
        this.game = game;
        deadlines.setRemoveOnCancelPolicy(true);
        deadlines.setKeepAliveTime(10, TimeUnit.SECONDS);
        deadlines.allowCoreThreadTimeOut(true);
    }

    private static String quote(String value) {
        // Always pass network data as a quoted string, never as a JavaScript expression.
        return JSONObject.quote(value).replace("\u2028","\\u2028").replace("\u2029","\\u2029");
    }

    private static String error(String text) {
        return "{\"error\":" + quote(text) + "}";
    }

    private static void close(Closeable c) {
        if (c != null) try { c.close(); } catch (IOException ignored) {}
    }

    private boolean live(int session) {
        return !destroyed && !background && epoch == session;
    }

    private void callback(int session, boolean inbound, String id, String payload) {
        if (!live(session)) return;
        String method = inbound ? "window.zhuLanReceive" : "window.zhuLanResponse";
        String js = "if(typeof " + method + "==='function')" + method + "("
                + quote(id) + "," + quote(payload) + ");";
        game.post(new Runnable() {
            @Override public void run() {
                if (!live(session) || (inbound && !pending.containsKey(id))) return;
                game.evaluateJavascript(js, null);
            }
        });
    }

    @JavascriptInterface
    public synchronized String start() {
        if (destroyed || background) return error("请在前台开房");
        stop();
        try {
            LanWire.Link link = LanWire.findLocalLink(null);
            ServerSocket server = bind(link);
            expected = link;
            listener = server;
            roomStatus = address(link);
            runRoom(epoch,server,link);
            return roomStatus;
        } catch (SecurityException e) {
            return error("系统未允许局域网访问，请检查应用网络权限");
        } catch (IOException e) {
            return error("无法开房，请检查 Wi-Fi、局域网权限和端口占用");
        }
    }

    @JavascriptInterface
    public String status() { return roomStatus; }

    private static String address(LanWire.Link link) {
        return "{\"address\":" + quote(link.address()) + "}";
    }

    private static ServerSocket bind(LanWire.Link link) throws IOException {
        ServerSocket socket = new ServerSocket();
        try {
            socket.setReuseAddress(true);
            socket.bind(new InetSocketAddress(link.ip,LanWire.PORT),4);
            socket.setSoTimeout(1800);
            return socket;
        } catch (IOException | SecurityException e) {
            close(socket);
            throw e;
        }
    }

    private void runRoom(final int session, final ServerSocket first, final LanWire.Link link) {
        roomThread = new Thread(new Runnable() {
            @Override public void run() { listen(session,first,link); }
        }, "Zhulu-room");
        roomThread.start();
    }

    private void listen(int session, ServerSocket room, LanWire.Link link) {
        // Only the explicitly selected IPv4 subnet can be resumed. Never migrate
        // a running room to a new address or a different local network silently.
        long checkAt = 0;
        try {
            while (live(session)) {
                try {
                    long now = System.nanoTime();
                    if (room == null || now - checkAt >= 0) {
                        LanWire.Link current = LanWire.findLocalLink(link.ip);
                        if (!current.ip.equals(link.ip) || current.netmask != link.netmask) {
                            throw new IOException("本机网络地址已变更");
                        }
                        checkAt = now + TimeUnit.MILLISECONDS.toNanos(1700);
                    }
                    if (room == null) {
                        room = bind(link);
                        synchronized (this) {
                            if (!live(session)) return;
                            listener = room;
                            roomStatus = address(link);
                        }
                    }
                    Socket peer = room.accept();
                    if (link.accepts(peer.getInetAddress())) submit(session,peer,null,null,null);
                    else close(peer);
                } catch (SocketTimeoutException idle) {
                    // Also recheck the local address when there are no guests.
                } catch (IOException | SecurityException e) {
                    synchronized (this) {
                        if (!live(session)) return;
                        closeTransport();
                        room = null;
                        session = epoch;
                        roomStatus = error("房主网络中断，请恢复原地址或重新开房");
                    }
                    Thread.sleep(1800);
                }
            }
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        } finally {
            close(room);
        }
    }

    @JavascriptInterface
    public void request(String address, String payload, String requestId) {
        int session = epoch;
        if (!live(session) || requestId == null || !requestId.matches("[0-9]{1,20}")) return;
        if (payload == null || payload.length() > LanWire.COMMAND_BYTES) {
            callback(session,false,requestId,error("消息过大"));
            return;
        }
        try {
            InetAddress remote = LanWire.parseAddress(address);
            submit(session,new Socket(),requestId,remote,payload);
        } catch (IOException ex) {
            callback(session,false,requestId,error(ex.getMessage()));
        } catch (SecurityException ex) {
            callback(session,false,requestId,error("请允许局域网访问"));
        }
    }

    private void submit(int session, Socket socket, String id, InetAddress remote, String payload) {
        sockets.add(socket);
        if (!live(session)) {
            sockets.remove(socket);
            close(socket);
            return;
        }
        try {
            workers.execute(new Runnable() {
                @Override public void run() { exchange(session,socket,id,remote,payload); }
            });
        } catch (RejectedExecutionException busy) {
            sockets.remove(socket);
            close(socket);
            if (id != null) callback(session,false,id,error("连接忙，请重试"));
        }
    }

    private void exchange(int session, Socket socket, String id, InetAddress remote, String payload) {
        ScheduledFuture<?> alarm = null;
        try {
            if (!live(session)) return;
            // An absolute deadline bounds even a slow reader or a blocked socket write.
            alarm = deadlines.schedule(new Runnable() {
                @Override public void run() { close(socket); }
            }, 1500, TimeUnit.MILLISECONDS);
            socket.setTcpNoDelay(true);
            socket.setSoTimeout(1200);
            if (remote == null) receive(session,socket);
            else {
                LanWire.Link link = LanWire.findLocalLink(remote);
                socket.bind(new InetSocketAddress(link.ip,0));
                socket.connect(new InetSocketAddress(remote,LanWire.PORT),750);
                LanWire.send(socket,payload,LanWire.COMMAND_BYTES);
                callback(session,false,id,LanWire.read(socket,LanWire.STATE_BYTES));
            }
        } catch (IOException | SecurityException ex) {
            if (id != null) callback(session,false,id,error("未连接房主，请检查同网段、网络权限与房间状态"));
        } catch (InterruptedException ex) {
            Thread.currentThread().interrupt();
        } catch (RejectedExecutionException ignored) {
            // Destroyed between allocating a worker and scheduling its deadline.
        } finally {
            if (alarm != null) alarm.cancel(false);
            sockets.remove(socket);
            close(socket);
        }
    }

    private void receive(int session, Socket socket) throws IOException, InterruptedException {
        String message = LanWire.read(socket,LanWire.COMMAND_BYTES);
        if (!live(session)) return;
        String id = Long.toString(nextId.incrementAndGet());
        ArrayBlockingQueue<String> queue = new ArrayBlockingQueue<>(1);
        pending.put(id,queue);
        try {
            if (!live(session)) return;
            callback(session,true,id,message);
            String response = queue.poll(1000,TimeUnit.MILLISECONDS);
            if (live(session)) LanWire.send(socket,response == null ? error("房主响应超时") : response,
                    LanWire.STATE_BYTES);
        } finally {
            pending.remove(id);
        }
    }

    @JavascriptInterface
    public void reply(String requestId, String response) {
        if (requestId == null || response == null) return;
        ArrayBlockingQueue<String> queue = pending.get(requestId);
        if (queue != null) queue.offer(response.length() > LanWire.STATE_BYTES ? error("战局数据过大") : response);
    }

    // Called while holding this monitor. The generation also suppresses stale
    // web callbacks when the next guest reuses request number 1.
    private void closeTransport() {
        epoch++;
        close(listener);
        listener = null;
        for (Socket socket : sockets) close(socket);
        for (ArrayBlockingQueue<String> queue : pending.values()) queue.offer("");
        pending.clear();
    }

    private void stopRoom() {
        closeTransport();
        if (roomThread != null) roomThread.interrupt();
        roomThread = null;
    }

    @JavascriptInterface
    public synchronized void stop() {
        expected = null;
        roomStatus = error("房间已关闭");
        stopRoom();
    }

    synchronized void background() {
        background = true;
        stopRoom();
        roomStatus = error("请让房主保持前台");
    }

    synchronized void foreground() {
        if (!background || destroyed) return;
        background = false;
        if (expected != null) {
            roomStatus = error("正在恢复原局域网房间");
            runRoom(epoch,null,expected);
        }
    }

    synchronized void destroy() {
        destroyed = true;
        stop();
        deadlines.shutdownNow();
        workers.shutdownNow();
    }
}
