using System.Diagnostics;
using System.Runtime.Versioning;
using SideGripX.Core;
using static SideGripX.App.Platform.Linux.Native;

namespace SideGripX.App.Platform.Linux;

/// <summary>Reads the Evoluent mouse directly and takes it over (so other apps don't see its raw events),
/// then sends everything apps should see through a virtual mouse and keyboard. Works on X11 and Wayland.</summary>
[SupportedOSPlatform("linux")]
public sealed unsafe class LinuxPlatform : IPlatform, IOutput
{
    public const int VendorId = 0x1a7c;
    public static readonly int[] ProductIds = [0x191, 0x192, 0x195, 0x196, 0x197];   // the six-button models (VerticalMouse 4, 5 and Detent)
    public const string RulePath = "/etc/udev/rules.d/70-sidegrip-x.rules";
    public const string Rule = """
        # SideGrip-X: lets the person at the computer read the Evoluent mouse and make clicks and key presses.
        KERNEL=="uinput", SUBSYSTEM=="misc", TAG+="uaccess", OPTIONS+="static_node=uinput"
        SUBSYSTEM=="input", KERNEL=="event*", ATTRS{idVendor}=="1a7c", TAG+="uaccess"
        """;

    private readonly object _lock = new();
    private readonly Dictionary<string, Reader> _readers = [];
    private VirtualDevice? _mouse, _keyboard;
    private Engine? _engine;
    private string _lastScan = "";
    private int _wheelY, _wheelX;   // hi-res wheel units not yet a whole click

    private sealed class Reader
    {
        public required string Path;
        public required int Fd;
        public required MouseInfo Info;
        public required bool HiRes;
        public volatile bool Stop;
        public Thread? Thread;
    }

    // --- Finding the mouse ---

    private static (MouseInfo Info, bool HiRes)? Probe(int fd)
    {
        var id = stackalloc ushort[4];   // bus, vendor, product, version
        if (Ioctl(fd, EVIOCGID, id) < 0 || id[1] != VendorId || !ProductIds.Contains(id[2])) return null;
        if (!HasBit(fd, EV_KEY, BTN_LEFT) || !HasBit(fd, EV_REL, REL_X)) return null;   // the receiver's other parts
        var name = stackalloc byte[128];
        var n = Ioctl(fd, EVIOCGNAME(128), name);
        var product = n > 0 ? new string((sbyte*)name).Trim() : "Evoluent VerticalMouse";
        var connection = id[0] switch { 0x03 => "USB", 0x05 => "Bluetooth", _ => $"bus {id[0]}" };
        return (new MouseInfo(product, connection, id[2], id[3]), HasBit(fd, EV_REL, REL_WHEEL_HI_RES));
    }

    private static string[] EventDevices()
    {
        try { return Directory.GetFiles("/dev/input", "event*").Order(StringComparer.Ordinal).ToArray(); }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    /// <summary>Evoluent devices this user can't open yet, because permission is missing.</summary>
    private static bool LockedOut()
    {
        try
        {
            foreach (var dir in Directory.GetDirectories("/sys/class/input", "event*"))
            {
                var vendor = File.ReadAllText(System.IO.Path.Combine(dir, "device/id/vendor")).Trim();
                if (vendor == "1a7c" && Access("/dev/input/" + System.IO.Path.GetFileName(dir), R_OK) != 0) return true;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return false;
    }

    public bool Start(Engine engine)
    {
        lock (_lock)
        {
            _engine = engine;
            _mouse ??= VirtualDevice.Mouse();
            _keyboard ??= VirtualDevice.Keyboard();
            if (_mouse == null || _keyboard == null) return false;

            foreach (var gone in _readers.Values.Where(r => r.Stop).ToList()) _readers.Remove(gone.Path);
            var devices = EventDevices();
            var scan = string.Join(",", devices);
            if (scan == _lastScan) return true;      // nothing plugged in or out
            _lastScan = scan;
            foreach (var path in devices)
            {
                if (_readers.ContainsKey(path)) continue;
                var fd = Native.Open(path, O_RDONLY | O_NONBLOCK | O_CLOEXEC);
                if (fd < 0) continue;
                if (Probe(fd) is not { } found || Ioctl(fd, EVIOCGRAB, 1) < 0) { Close(fd); continue; }
                var reader = new Reader { Path = path, Fd = fd, Info = found.Info, HiRes = found.HiRes };
                reader.Thread = new Thread(() => Read(reader)) { Name = "mouse events", IsBackground = true, Priority = ThreadPriority.Highest };
                _readers[path] = reader;
                reader.Thread.Start();
            }
            return true;
        }
    }

    // --- Reading the mouse ---

    private void Read(Reader r)
    {
        var events = stackalloc InputEvent[64];
        var poll = new PollFd { Fd = r.Fd, Events = POLLIN };
        var frame = new List<InputEvent>();
        double dx = 0, dy = 0;
        int wheelY = 0, wheelX = 0;
        try
        {
            while (!r.Stop)
            {
                if (Poll(&poll, 1, 500) <= 0) continue;
                var n = Native.Read(r.Fd, events, sizeof(InputEvent) * 64);
                if (n <= 0)
                {
                    if (System.Runtime.InteropServices.Marshal.GetLastPInvokeError() == 11) continue;   // EAGAIN
                    break;                                                                             // unplugged
                }
                for (var i = 0; i < n / sizeof(InputEvent); i++)
                {
                    var e = events[i];
                    var engine = _engine!;
                    switch (e.Type)
                    {
                        case EV_KEY when e.Code is >= BTN_LEFT and <= BTN_TASK && e.Value != 2:
                            if (engine.Button(e.Code - BTN_LEFT, e.Value == 1)) _mouse!.Send((EV_KEY, e.Code, e.Value));
                            break;
                        case EV_REL when e.Code == REL_X: dx += e.Value; break;
                        case EV_REL when e.Code == REL_Y: dy += e.Value; break;
                        case EV_REL when e.Code == REL_WHEEL_HI_RES: wheelY += e.Value; frame.Add(e); break;
                        case EV_REL when e.Code == REL_HWHEEL_HI_RES: wheelX += e.Value; frame.Add(e); break;
                        case EV_REL when e.Code == REL_WHEEL: if (!r.HiRes) wheelY += e.Value * 120; frame.Add(e); break;
                        case EV_REL when e.Code == REL_HWHEEL: if (!r.HiRes) wheelX += e.Value * 120; frame.Add(e); break;
                        case EV_SYN when e.Code == SYN_REPORT:
                            if (dx != 0 || dy != 0)
                            {
                                if (engine.Move(dx, dy) is { } move && (move.Dx != 0 || move.Dy != 0))
                                    _mouse!.Send((EV_REL, REL_X, move.Dx), (EV_REL, REL_Y, move.Dy));
                                dx = dy = 0;
                            }
                            if (frame.Count > 0)
                            {
                                if (engine.Wheel(wheelY, wheelX))
                                {
                                    var pass = frame.Select(f => (f.Type, f.Code, f.Value)).ToArray();
                                    _mouse!.Send(pass);
                                }
                                frame.Clear();
                                wheelY = wheelX = 0;
                            }
                            break;
                    }
                }
            }
        }
        finally
        {
            Ioctl(r.Fd, EVIOCGRAB, 0);
            Close(r.Fd);
            r.Stop = true;
            lock (_lock) _lastScan = "";   // look again on the next check
        }
    }

    // --- What the engine asks for ---

    public void Button(int button, bool down) => _mouse?.Send((EV_KEY, (ushort)(BTN_LEFT + button), down ? 1 : 0));

    public void Key(Key key, bool down)
    {
        var code = Code(key);
        if (code != 0) _keyboard?.Send((EV_KEY, code, down ? 1 : 0));
    }

    /// <summary>Sends fine wheel steps, plus a whole click each time they add up to one, for apps that only read clicks.</summary>
    public void Wheel(int vertical, int horizontal)
    {
        var events = new List<(ushort, ushort, int)>();
        lock (_lock)
        {
            if (vertical != 0)
            {
                _wheelY = _wheelY * vertical < 0 ? vertical : _wheelY + vertical;
                events.Add((EV_REL, REL_WHEEL_HI_RES, vertical));
                if (_wheelY / 120 is var clicks and not 0) { events.Add((EV_REL, REL_WHEEL, clicks)); _wheelY -= clicks * 120; }
            }
            if (horizontal != 0)
            {
                _wheelX = _wheelX * horizontal < 0 ? horizontal : _wheelX + horizontal;
                events.Add((EV_REL, REL_HWHEEL_HI_RES, horizontal));
                if (_wheelX / 120 is var clicks and not 0) { events.Add((EV_REL, REL_HWHEEL, clicks)); _wheelX -= clicks * 120; }
            }
        }
        if (events.Count > 0) _mouse?.Send(events.ToArray());
    }

    public void Open(string path) => Launch("xdg-open", path);
    public void RunCommand(string command) => Launch("/bin/sh", "-c", command);

    /// <summary>Uses a typing helper when there is one, as it knows the keyboard layout. Otherwise types plain text itself.</summary>
    public void TypeText(string text)
    {
        var wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };
        if (wayland && Has("wtype")) { Launch("wtype", "--", text); return; }
        if (!wayland && Has("xdotool")) { Launch("xdotool", "type", "--clearmodifiers", "--delay", "4", "--", text); return; }
        if (Has("ydotool")) { Launch("ydotool", "type", "--", text); return; }
        foreach (var c in text.Replace("\r\n", "\n"))
        {
            if (Typed(c) is not { } t) continue;
            if (t.Shift) Key(Core.Key.Shift, true);
            Key(t.Key, true);
            Key(t.Key, false);
            if (t.Shift) Key(Core.Key.Shift, false);
        }
    }

    private static bool Has(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin").Split(':').Any(d => File.Exists(System.IO.Path.Combine(d, program)));

    private static void Launch(string program, params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo(program) { UseShellExecute = false };
            foreach (var a in args) info.ArgumentList.Add(a);
            using var p = Process.Start(info);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    // --- Status ---

    public MouseInfo? Mouse { get { lock (_lock) return _readers.Values.FirstOrDefault(r => !r.Stop)?.Info; } }

    public bool Allowed => Access("/dev/uinput", W_OK) == 0 && !LockedOut();

    public string AllowText => "Allow SideGrip-X to use the mouse so it can change what the buttons do.";

    /// <summary>Installs a rule that gives the person at the computer access, asking for the password once.</summary>
    public Task<string?> AllowAsync() => LinuxAccess.AllowAsync(() => Allowed);

    public bool Receiving { get { lock (_lock) return _mouse != null && _readers.Values.Any(r => !r.Stop); } }
    public bool CanIdentify => true;
    public string CanIdentifyText => "Supported: only the Evoluent mouse is changed";
    public int Timeouts => 0;

    public string? FrontApp() => X11.FrontClass();

    public IReadOnlyList<RunningApp> RunningApps() =>
        X11.OpenClasses().Where(c => !c.Equals("SideGrip-X", StringComparison.OrdinalIgnoreCase)).Select(c => new RunningApp(c, AppName(c))).OrderBy(a => a.Name).ToList();

    public string AppName(string id) => id;

    private static string Autostart => System.IO.Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
        "autostart", "sidegrip-x.desktop");

    public bool OpenAtLogin
    {
        get => File.Exists(Autostart);
        set
        {
            if (!value) { File.Delete(Autostart); return; }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Autostart)!);
            File.WriteAllText(Autostart, $"""
                [Desktop Entry]
                Type=Application
                Name=SideGrip-X
                Comment=Settings for Evoluent VerticalMouse
                Exec="{Environment.ProcessPath}" --background
                Icon=sidegrip-x
                X-GNOME-Autostart-enabled=true
                """ + "\n");
        }
    }

    public string SystemText
    {
        get
        {
            var name = "Linux";
            try { name = File.ReadLines("/etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))?[12..].Trim('"') ?? name; }
            catch (IOException) { }
            var session = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "unknown";
            var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "unknown desktop";
            return $"{name}, kernel {Environment.OSVersion.Version}, {desktop} on {session}";
        }
    }

    /// <summary>Settings for each app need the X server on Wayland.</summary>
    public static bool CanSeeFrontApp => X11.Available;

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var r in _readers.Values) r.Stop = true;
        }
        foreach (var r in _readers.Values) r.Thread?.Join(1000);
        lock (_lock)
        {
            _mouse?.Dispose(); _keyboard?.Dispose();
            _mouse = _keyboard = null;
        }
    }
}

/// <summary>Kept apart from the unsafe code, as waiting isn't allowed there.</summary>
[SupportedOSPlatform("linux")]
internal static class LinuxAccess
{
    /// <summary>Installs a rule that gives the person at the computer access, asking for the password once.</summary>
    public static async Task<string?> AllowAsync(Func<bool> allowed)
    {
        var script = $"""
            set -e
            cat > {LinuxPlatform.RulePath} <<'RULE'
            {LinuxPlatform.Rule}
            RULE
            echo uinput > /etc/modules-load.d/sidegrip-x.conf
            modprobe uinput || true
            udevadm control --reload-rules
            udevadm trigger --action=change --subsystem-match=misc --subsystem-match=input
            """;
        try
        {
            var info = new ProcessStartInfo("pkexec", ["/bin/sh", "-c", script]) { UseShellExecute = false };
            using var p = Process.Start(info)!;
            await p.WaitForExitAsync();
            if (p.ExitCode != 0) return "Access wasn't given. You can also run install.sh from the download, which does the same.";
            await Task.Delay(1000);   // udev needs a moment
            return allowed() ? null : "Access was given. If the buttons still don't work, log out and back in.";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "This system can't ask for the password here. Run install.sh from the download instead: it sets up the same access.";
        }
    }
}
