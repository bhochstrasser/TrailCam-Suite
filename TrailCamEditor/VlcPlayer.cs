using System.IO;
using System.Runtime.InteropServices;

namespace TrailCamEditor;

internal enum VlcState { Nothing, Opening, Buffering, Playing, Paused, Stopped, Ended, Error }

// Direct VLC 3.x C ABI, no third-party managed package or bundled native binary.
internal sealed class VlcPlayer : IDisposable
{
    private IntPtr library, instance, player;
    private string? previousPluginPath;
    private bool pluginPathChanged;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr New(int argc, IntPtr argv);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Ptr0();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Ptr1(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Ptr2(IntPtr p, IntPtr s);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Void1(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Void2(IntPtr p, IntPtr q);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetInt(IntPtr p, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetLong(IntPtr p, long value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Int1(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate long Long1(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate float Float1(IntPtr p);
    private Void1 release = null!, playerRelease = null!, mediaRelease = null!, stop = null!;
    private Ptr2 mediaNew = null!;
    private Void2 setMedia = null!;
    private Int1 play = null!, state = null!, seekable = null!, vout = null!;
    private SetInt pause = null!, mute = null!;
    private Long1 length = null!, time = null!;
    private SetLong setTime = null!;
    private Float1? fps;
    private Void1? nextFrame;
    public string Version { get; }
    public VlcPlayer(string folder, IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) throw new InvalidOperationException("Video surface is not ready.");
        folder = Path.GetFullPath(folder);
        if (!File.Exists(Path.Combine(folder, "libvlc.dll")) ||
            !File.Exists(Path.Combine(folder, "libvlccore.dll")) || !Directory.Exists(Path.Combine(folder, "plugins")))
            throw new InvalidOperationException("Select the 64-bit VLC 3.x folder containing libvlc.dll, libvlccore.dll and plugins.");
        try
        {
            library = LoadLibraryExW(Path.Combine(folder, "libvlc.dll"), IntPtr.Zero, 0x1100);
            if (library == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            Version = Marshal.PtrToStringUTF8(Get<Ptr0>("libvlc_get_version")()) ?? "";
            if (!Version.StartsWith("3.", StringComparison.Ordinal))
                throw new NotSupportedException("VLC 3.x is required; detected " + Version);
            release = Get<Void1>("libvlc_release");
            playerRelease = Get<Void1>("libvlc_media_player_release");
            mediaRelease = Get<Void1>("libvlc_media_release");
            mediaNew = Get<Ptr2>("libvlc_media_new_path");
            setMedia = Get<Void2>("libvlc_media_player_set_media");
            stop = Get<Void1>("libvlc_media_player_stop");
            play = Get<Int1>("libvlc_media_player_play");
            pause = Get<SetInt>("libvlc_media_player_set_pause");
            mute = Get<SetInt>("libvlc_audio_set_mute");
            state = Get<Int1>("libvlc_media_player_get_state");
            seekable = Get<Int1>("libvlc_media_player_is_seekable");
            vout = Get<Int1>("libvlc_media_player_has_vout");
            length = Get<Long1>("libvlc_media_player_get_length");
            time = Get<Long1>("libvlc_media_player_get_time");
            setTime = Get<SetLong>("libvlc_media_player_set_time");
            if (NativeLibrary.TryGetExport(library, "libvlc_media_player_get_fps", out var fp))
                fps = Marshal.GetDelegateForFunctionPointer<Float1>(fp);
            if (NativeLibrary.TryGetExport(library, "libvlc_media_player_next_frame", out var nf))
                nextFrame = Marshal.GetDelegateForFunctionPointer<Void1>(nf);
            var create = Get<New>("libvlc_new");
            var createPlayer = Get<Ptr1>("libvlc_media_player_new");
            previousPluginPath = Environment.GetEnvironmentVariable("VLC_PLUGIN_PATH");
            Environment.SetEnvironmentVariable("VLC_PLUGIN_PATH", Path.Combine(folder, "plugins"));
            pluginPathChanged = true;
            string[] args = ["--no-video-title-show", "--no-osd", "--avcodec-hw=any"];
            var pointers = new IntPtr[args.Length];
            IntPtr argv = IntPtr.Zero;
            try
            {
                argv = Marshal.AllocHGlobal(IntPtr.Size * args.Length);
                for (int i = 0; i < args.Length; i++)
                {
                    pointers[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
                    Marshal.WriteIntPtr(argv, i * IntPtr.Size, pointers[i]);
                }
                instance = create(args.Length, argv);
            }
            finally
            {
                foreach (var p in pointers) if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
                if (argv != IntPtr.Zero) Marshal.FreeHGlobal(argv);
            }
            if (instance == IntPtr.Zero) throw new InvalidOperationException("libvlc_new failed.");
            player = createPlayer(instance);
            if (player == IntPtr.Zero) throw new InvalidOperationException("libvlc_media_player_new failed.");
            Get<Void2>("libvlc_media_player_set_hwnd")(player, hwnd);
            Get<SetInt>("libvlc_video_set_mouse_input")(player, 0);
            Get<SetInt>("libvlc_video_set_key_input")(player, 0);
        }
        catch { Dispose(); throw; }
    }
    private T Get<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
    public void Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Recording not found.", path);
        stop(player);
        var p = Marshal.StringToCoTaskMemUTF8(path);
        IntPtr media;
        try { media = mediaNew(instance, p); }
        finally { Marshal.FreeCoTaskMem(p); }
        if (media == IntPtr.Zero) throw new InvalidOperationException("VLC could not open recording.");
        try { setMedia(player, media); }
        finally { mediaRelease(media); }
        Play();
    }
    public void Play() { if (play(player) != 0) throw new InvalidOperationException("VLC could not start playback."); }
    public void Pause(bool value) => pause(player, value ? 1 : 0);
    public void Mute(bool value) => mute(player, value ? 1 : 0);
    public void Stop() => stop(player);
    public VlcState State => (VlcState)state(player);
    public long Duration => Math.Max(0, length(player));
    public long Position => Math.Max(0, time(player));
    public bool Seekable => seekable(player) != 0;
    public bool VideoReady => vout(player) != 0;
    public float Fps => fps?.Invoke(player) ?? 0;
    public bool CanNextFrame => nextFrame is not null;
    public void NextFrame() => nextFrame?.Invoke(player);
    public void Seek(long milliseconds) => setTime(player, milliseconds);
    public void Dispose()
    {
        if (player != IntPtr.Zero) { stop(player); playerRelease(player); player = IntPtr.Zero; }
        if (instance != IntPtr.Zero) { release(instance); instance = IntPtr.Zero; }
        if (library != IntPtr.Zero) { FreeLibrary(library); library = IntPtr.Zero; }
        if (pluginPathChanged) { Environment.SetEnvironmentVariable("VLC_PLUGIN_PATH", previousPluginPath); pluginPathChanged = false; }
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string fileName, IntPtr file, uint flags);
    [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
}
