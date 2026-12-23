using System.Net.WebSockets;
using System.Runtime.InteropServices;

namespace TF.EX.Domain.Services
{
    /// <summary>
    /// The matchmaking connection: ClientWebSocket on desktop; in the browser (Hyperfold's
    /// fork), a WebSocket on the page's own thread through the runtime's ws_bridge
    /// (runtime/ws_bridge.c). In the multithreaded browser runtime, ClientWebSocket belongs to
    /// the JS thread that made it while TF.EX waits for it from thread-pool workers: about one
    /// reconnection in three froze the game. The bridge queues its events in native memory and
    /// this class polls them, so no thread waits for another. Same members as ClientWebSocket
    /// for what MatchmakingService uses.
    /// </summary>
    internal sealed class MmSocket
    {
        [DllImport("ws_bridge")] static extern unsafe int twm_ws_open(byte* url, int len);
        [DllImport("ws_bridge")] static extern unsafe int twm_ws_send(int id, byte* data, int len);
        [DllImport("ws_bridge")] static extern void twm_ws_close(int id);
        [DllImport("ws_bridge")] static extern unsafe int twm_ws_poll(int id, byte* buf, int cap, int* kind);

        static unsafe int Open(byte[] url) { fixed (byte* p = url) return twm_ws_open(p, url.Length); }
        static unsafe void SendBytes(int id, ArraySegment<byte> data) { fixed (byte* p = data.Array) twm_ws_send(id, p + data.Offset, data.Count); }
        static unsafe int Poll(int id, byte[] buf, out int kind)
        {
            int k = 0, n;
            if (buf == null) n = twm_ws_poll(id, null, 0, &k);
            else fixed (byte* p = buf) n = twm_ws_poll(id, p, buf.Length, &k);
            kind = k;
            return n;
        }

        static bool? bridge;
        /// <summary>The page-side socket exists (browser runtime with ws_bridge).</summary>
        static bool UseBridge
        {
            get
            {
                if (bridge is bool known) return known;
                bool ok = false;
                Console.WriteLine("[TF.EX] browser: " + OperatingSystem.IsBrowser());
                if (OperatingSystem.IsBrowser())
                {
                    try { Poll(0, null, out _); ok = true; }
                    catch (Exception e) { ok = false; Console.WriteLine("[TF.EX] ws_bridge: " + e.GetType().Name + ": " + e.Message); }
                }
                bridge = ok;
                Console.WriteLine("[TF.EX] matchmaking socket: " + (ok ? "page WebSocket (ws_bridge)" : "ClientWebSocket"));
                return ok;
            }
        }

        readonly ClientWebSocket desktop;
        int id = -1;
        WebSocketState state = WebSocketState.None;
        byte[] poll = new byte[4096];
        byte[] pending;
        int pendingAt;

        public MmSocket()
        {
            if (!UseBridge) desktop = new ClientWebSocket();
        }

        public WebSocketState State => desktop?.State ?? state;
        public WebSocketCloseStatus? CloseStatus { get; private set; }
        public string CloseStatusDescription => desktop?.CloseStatusDescription ?? (CloseStatus is { } c ? $"closed ({(int)c})" : null);

        public async Task ConnectAsync(Uri uri, CancellationToken token)
        {
            if (desktop != null) { await desktop.ConnectAsync(uri, token); return; }
            var url = System.Text.Encoding.UTF8.GetBytes(uri.ToString());
            id = Open(url);
            Console.WriteLine($"[TF.EX] mm socket {id}: connecting (thread {Environment.CurrentManagedThreadId})");
            if (id < 0) { state = WebSocketState.Closed; throw new WebSocketException("ws_bridge: no memory"); }
            state = WebSocketState.Connecting;
            var asked = DateTime.UtcNow;
            var until = asked.AddSeconds(15);
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int n = Next(out int kind);
                if (n >= 0 || kind != 0)
                {
                    if (kind == 1) { state = WebSocketState.Open; Console.WriteLine($"[TF.EX] mm socket {id}: open after {(DateTime.UtcNow - asked).TotalMilliseconds:0} ms"); return; }
                    if (kind == 3 || kind == 4) { Drop(kind == 3 ? n : 1006); throw new WebSocketException("ws_bridge: connection failed"); }
                }
                if (DateTime.UtcNow > until) { Drop(1006); throw new WebSocketException("ws_bridge: connection timed out"); }
                // Not Task.Delay, as in ReceiveAsync: when its timer stops, the socket is open on the page and the game
                // never knows (23/12: connected, no identity, no lobby). The caller gave this a worker thread.
                Thread.Sleep(5);
            }
        }

        public async Task SendAsync(ArraySegment<byte> data, WebSocketMessageType type, bool end, CancellationToken token)
        {
            if (desktop != null) { await desktop.SendAsync(data, type, end, token); return; }
            if (state != WebSocketState.Open) throw new WebSocketException("ws_bridge: not open");
            SendBytes(id, data);
        }

        public async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken token)
        {
            if (desktop != null) return await desktop.ReceiveAsync(buffer, token);
            while (pending == null)
            {
                token.ThrowIfCancellationRequested();
                if (state != WebSocketState.Open) throw new WebSocketException("ws_bridge: not open");
                int n = Next(out int kind);
                if (kind == 2) { pending = poll.AsSpan(0, n).ToArray(); pendingAt = 0; break; }
                if (kind == 3) { Drop(n); return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true, CloseStatus, CloseStatusDescription); }
                if (kind == 4) continue;
                // Not Task.Delay: in the browser runtime its timer stopped firing once a peer joined
                // the lobby (06/12): this loop went quiet, the server's keep-alives went unanswered
                // and it dropped the lobby leader 18 s later. This loop owns its worker thread.
                Thread.Sleep(5);
            }
            int count = Math.Min(buffer.Count, pending.Length - pendingAt);
            Array.Copy(pending, pendingAt, buffer.Array, buffer.Offset, count);
            pendingAt += count;
            bool last = pendingAt >= pending.Length;
            if (last) pending = null;
            return new WebSocketReceiveResult(count, WebSocketMessageType.Binary, last);
        }

        /// <summary>MatchmakingService.Close drops this object: in the browser, close the page's
        /// socket too (on desktop, as before, the cancelled receive ends the old one).</summary>
        public void Release()
        {
            if (desktop != null) return;
            if (id >= 0 && state != WebSocketState.Closed) twm_ws_close(id);
            state = WebSocketState.Aborted;
        }

        /// <summary>The next event (kind 0: none), its length; grows the poll buffer if needed.</summary>
        int Next(out int kind)
        {
            while (true)
            {
                int n = Poll(id, poll, out int k);
                if (n < 0) { kind = 0; return -1; }
                if (k == 2 && n > poll.Length) { poll = new byte[Math.Max(n, poll.Length * 2)]; continue; }
                kind = k;
                return n;
            }
        }

        void Drop(int code)
        {
            CloseStatus = (WebSocketCloseStatus)code;
            state = WebSocketState.Closed;
            if (id >= 0) twm_ws_close(id);
        }
    }
}
