using System;
using System.Runtime.InteropServices;
using Godot;
using Environment = System.Environment;

/// <summary>
/// P/Invoke wrapper for the cov-net Rust layer (P2P show streaming over iroh).
/// The Rust side is built with: cargo build --release --manifest-path net/Cargo.toml
/// shortcut: exports don't bundle the .so yet; run from the project dir or set COV_NET_LIB.
/// </summary>
public static class CovNet
{
    private static bool Resolved;

    private static void EnsureLoaded()
    {
        if (Resolved) return;
        Resolved = true;
        NativeLibrary.SetDllImportResolver(typeof(CovNet).Assembly, (libraryName, assembly, searchPath) =>
        {
            var file = OperatingSystem.IsWindows() ? "cov_net.dll"
                : OperatingSystem.IsMacOS() ? "libcov_net.dylib"
                : "libcov_net.so";
            var path = Environment.GetEnvironmentVariable("COV_NET_LIB")
                ?? ProjectSettings.GlobalizePath("res://net/target/release/" + file);
            return FileAccess.FileExists(path) ? NativeLibrary.Load(path) : IntPtr.Zero;
        });
    }

    [DllImport("cov_net")] private static extern IntPtr cov_net_host(string name);
    [DllImport("cov_net")] private static extern int cov_net_join(string ticket, string name);
    [DllImport("cov_net")] private static extern void cov_net_leave();
    [DllImport("cov_net")] private static extern void cov_net_set_rate(uint rate);
    [DllImport("cov_net")] private static extern int cov_net_discover(int enable);
    [DllImport("cov_net")] private static extern int cov_net_send_chat(string text);
    [DllImport("cov_net")] private static extern int cov_net_source_count();
    [DllImport("cov_net")] private static extern int cov_net_push_audio([In] float[] samples, UIntPtr len);
    [DllImport("cov_net")] private static extern int cov_net_push_voice([In] float[] samples, UIntPtr len, uint rate);
    [DllImport("cov_net")] private static extern int cov_net_push_position(float x, float y, float z);
    [DllImport("cov_net")] private static extern int cov_net_peer_position(int slot, float[] outPos);
    [DllImport("cov_net")] private static extern int cov_net_peer_count();
    [DllImport("cov_net")] private static extern int cov_net_peer_ticket(int slot, byte[] buf, UIntPtr cap);
    [DllImport("cov_net")] private static extern int cov_net_set_voice_radius(float meters);
    [DllImport("cov_net")] private static extern int cov_net_send_chat_nearby(string text);

    [DllImport("cov_net")] private static extern int cov_net_poll_event(byte[] buf, UIntPtr cap);
    [DllImport("cov_net")] private static extern int cov_net_status(byte[] buf, UIntPtr cap);
    [DllImport("cov_net")] private static extern int cov_net_source_info(int slot, byte[] buf, UIntPtr cap);
    [DllImport("cov_net")] private static extern int cov_net_pop_audio(int slot, float[] outFrames, UIntPtr max);

    public static void Init()
    {
        EnsureLoaded();
        cov_net_set_rate((uint)AudioServer.GetMixRate());
    }

    public static string? Host(string name)
    {
        EnsureLoaded();
        var p = cov_net_host(name);
        if (p == IntPtr.Zero) return null;
        var ticket = Marshal.PtrToStringAnsi(p);
        cov_net_free(p);
        return ticket;
    }

    /// Raw join result: 0 ok, -1 bad code, -2 host unreachable, -3 timeout, -4 relay unreachable.
    public static int JoinCode(string ticket, string name)
    {
        EnsureLoaded();
        return cov_net_join(ticket, name);
    }

    public static bool Join(string ticket, string name) => JoinCode(ticket, name) == 0;

    public static void Leave() => cov_net_leave();
    public static void Discover(bool on) => cov_net_discover(on ? 1 : 0);
    public static void SendChat(string text) => cov_net_send_chat(text);
    public static void SendChatNearby(string text) => cov_net_send_chat_nearby(text);
    public static int PeerCount() => cov_net_peer_count();
    public static void SetVoiceRadius(float meters) => _ = cov_net_set_voice_radius(meters);

    public static string? PeerTicket(int slot)
    {
        var buf = new byte[1024];
        var n = cov_net_peer_ticket(slot, buf, (UIntPtr)buf.Length);
        return n > 0 ? ReadString(n, buf) : null;
    }

    private static string ReadString(int len, byte[] buf)
    {
        if (len <= 0) return "";
        len = Math.Min(len, buf.Length);
        return System.Text.Encoding.UTF8.GetString(buf, 0, len);
    }

    public static string? PollEvent()
    {
        var buf = new byte[4096];
        var n = cov_net_poll_event(buf, (UIntPtr)buf.Length);
        return n > 0 ? ReadString(n, buf) : null;
    }

    public static string? Status()
    {
        var buf = new byte[4096];
        var n = cov_net_status(buf, (UIntPtr)buf.Length);
        return n > 0 ? ReadString(n, buf) : null;
    }

    public static int SourceCount() => cov_net_source_count();

    /// (peer id hex, sample rate) for an audio source slot.
    public static (string peer, uint rate)? SourceInfo(int slot)
    {
        var buf = new byte[128];
        var n = cov_net_source_info(slot, buf, (UIntPtr)buf.Length);
        if (n <= 0) return null;
        var s = ReadString(n, buf);
        var i = s.LastIndexOf('|');
        return i < 0 ? null : (s[..i], uint.Parse(s[(i + 1)..]));
    }

    public static int PopAudio(int slot, float[] frames) =>
        cov_net_pop_audio(slot, frames, (UIntPtr)frames.Length);

    public static void PushAudio(float[] frames, int len) =>
        _ = cov_net_push_audio(frames, (UIntPtr)len);

    public static void PushVoice(float[] frames, int len) =>
        _ = cov_net_push_voice(frames, (UIntPtr)len, (uint)AudioServer.GetMixRate());

    public static void PushPosition(Vector3 pos) =>
        _ = cov_net_push_position(pos.X, pos.Y, pos.Z);

    public static Vector3? PeerPosition(int slot)
    {
        var buf = new float[3];
        return cov_net_peer_position(slot, buf) != 0 ? new Vector3(buf[0], buf[1], buf[2]) : null;
    }

    [DllImport("cov_net")] private static extern void cov_net_free(IntPtr p);
}
