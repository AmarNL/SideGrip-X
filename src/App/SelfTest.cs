using System.Runtime.Versioning;
using SideGripX.App.Platform.Linux;
using SideGripX.App.Platform.Windows;
using SideGripX.Core;
using static SideGripX.App.Platform.Linux.Native;

namespace SideGripX.App;

/// <summary>Checks the real system parts without a display: "SideGrip-X --self-test". Used by the GitHub build.</summary>
public static class SelfTest
{
    private static int _failures;

    private static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + name);
        if (!ok) _failures++;
    }

    public static int Run()
    {
        Actions.Use(Core.Platform.Current);
        Console.WriteLine($"SideGrip-X {Model.Version} self-test");
        if (OperatingSystem.IsLinux()) Linux();
        else if (OperatingSystem.IsWindows()) Windows();
        else Console.WriteLine("skip  this system has no mouse part");
        Console.WriteLine(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        return _failures == 0 ? 0 : 1;
    }

    // --- Linux: a pretend Evoluent mouse, read back through the virtual devices ---

    [SupportedOSPlatform("linux")]
    private static unsafe void Linux()
    {
        if (Access("/dev/uinput", W_OK) != 0) { Check("/dev/uinput can be used (run with sudo, or after Allow…)", false); return; }
        using var fake = VirtualDevice.Mouse("Evoluent VerticalMouse 4", 0x197, 0x1a7c, 0x03);
        Check("a pretend Evoluent mouse can be made", fake != null);
        if (fake == null) return;
        Thread.Sleep(500);

        var config = Config.Defaults;
        config.PointerLevel = 9;                       // three times as fast
        config.Buttons.Primary[3] = new Mapping(6);    // button 4: Copy
        config.Features.Add(Feature.reverseScroll);
        using var platform = new LinuxPlatform();
        var engine = new Engine(config, platform);
        Check("the mouse part starts", platform.Start(engine));
        Thread.Sleep(500);
        Check("the Evoluent mouse is found", platform.Mouse is { ProductId: 0x197 } m && m.Product.Contains("Evoluent"));
        Check("its events are received", platform.Receiving);

        var mouse = OpenByName("SideGrip-X Mouse");
        var keys = OpenByName("SideGrip-X Keyboard");
        Check("the virtual mouse and keyboard exist", mouse >= 0 && keys >= 0);
        if (mouse < 0 || keys < 0) return;
        Drain(mouse); Drain(keys);

        fake.Send((EV_REL, REL_X, 10), (EV_REL, REL_Y, -4));
        Check("pointer speed: 10, -4 becomes 30, -12", Wait(mouse, e => e.Type == EV_REL && e.Code == REL_Y && e.Value == -12) && Saw(REL_X, 30));

        fake.Send((EV_KEY, BTN_LEFT, 1)); fake.Send((EV_KEY, BTN_LEFT, 0));
        Check("button 1 still left-clicks", Wait(mouse, e => e.Type == EV_KEY && e.Code == BTN_LEFT && e.Value == 0));

        fake.Send((EV_KEY, (ushort)(BTN_LEFT + 3), 1)); fake.Send((EV_KEY, (ushort)(BTN_LEFT + 3), 0));   // button 5: Back
        Check("button 5 presses the Back key", Wait(keys, e => e.Type == EV_KEY && e.Code == 158 && e.Value == 0));

        fake.Send((EV_KEY, (ushort)(BTN_LEFT + 4), 1)); fake.Send((EV_KEY, (ushort)(BTN_LEFT + 4), 0));   // button 4: Copy
        var seen = new List<(int, int)>();
        Wait(keys, e => { if (e.Type == EV_KEY) seen.Add((e.Code, e.Value)); return seen.Count >= 4; });
        Check("button 4 presses Ctrl+C", seen.SequenceEqual(new List<(int, int)> { (29, 1), (46, 1), (46, 0), (29, 0) }));

        fake.Send((EV_REL, REL_WHEEL, 1), (EV_REL, REL_WHEEL_HI_RES, 120));
        Check("the wheel is reversed", Wait(mouse, e => e.Type == EV_REL && e.Code == REL_WHEEL && e.Value == -1));

        // While running, nothing else sees the mouse's own events.
        var other = OpenByName("Evoluent VerticalMouse 4");
        Check("the Evoluent mouse is taken over", other >= 0 && Ioctl(other, EVIOCGRAB, 1) < 0);
        if (other >= 0) Close(other);

        engine.Enabled = false;
        Drain(keys);
        fake.Send((EV_KEY, (ushort)(BTN_LEFT + 3), 1)); fake.Send((EV_KEY, (ushort)(BTN_LEFT + 3), 0));
        Check("paused: button 5 is a plain side button", Wait(mouse, e => e.Type == EV_KEY && e.Code == BTN_LEFT + 3 && e.Value == 0));

        platform.OpenAtLogin = true;
        var on = platform.OpenAtLogin;
        platform.OpenAtLogin = false;
        Check("open at login can be set and cleared", on && !platform.OpenAtLogin);
        Check("every key has a Linux key code", Enum.GetValues<Key>().Where(k => k != Key.None).All(k => Code(k) != 0));
        Check("Typed text covers plain characters", Typed('A') == (Key.A, true) && Typed('?') == (Key.Slash, true) && Typed('\n') == (Key.Return, false));
        Close(mouse); Close(keys);

        bool Saw(ushort code, int value) => _last.Any(e => e.Type == EV_REL && e.Code == code && e.Value == value);
    }

    private static readonly List<InputEvent> _last = [];

    [SupportedOSPlatform("linux")]
    private static int OpenByName(string name)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            foreach (var path in Directory.GetFiles("/dev/input", "event*"))
            {
                var fd = Open(path, O_RDONLY | O_NONBLOCK | O_CLOEXEC);
                if (fd < 0) continue;
                if (NameOf(fd) == name) return fd;
                Close(fd);
            }
            Thread.Sleep(100);
        }
        return -1;
    }

    private static unsafe string NameOf(int fd)
    {
        var buffer = stackalloc byte[128];
        var n = Ioctl(fd, EVIOCGNAME(128), buffer);
        return n > 0 ? new string((sbyte*)buffer) : "";
    }

    private static unsafe void Drain(int fd)
    {
        var e = stackalloc InputEvent[64];
        Thread.Sleep(100);
        while (Read(fd, e, sizeof(InputEvent) * 64) > 0) { }
    }

    /// <summary>Reads events until one matches, for up to two seconds.</summary>
    private static unsafe bool Wait(int fd, Func<InputEvent, bool> match)
    {
        _last.Clear();
        var events = stackalloc InputEvent[64];
        var poll = new PollFd { Fd = fd, Events = POLLIN };
        var until = Environment.TickCount64 + 2000;
        while (Environment.TickCount64 < until)
        {
            if (Poll(&poll, 1, 100) <= 0) continue;
            var n = Read(fd, events, sizeof(InputEvent) * 64);
            for (var i = 0; i < n / sizeof(InputEvent); i++)
            {
                _last.Add(events[i]);
                if (match(events[i])) return true;
            }
        }
        return false;
    }

    // --- Windows: the hook, raw input, and what can be checked without the mouse ---

    [SupportedOSPlatform("windows")]
    private static unsafe void Windows()
    {
        using var platform = new WindowsPlatform();
        var engine = new Engine(Config.Defaults, platform);
        Check("the mouse hook is installed", platform.Start(engine) && platform.Receiving);
        Check("raw input can tell mice apart", platform.CanIdentify);
        Check("Evoluent names are recognised", WindowsPlatform.Matches(@"\\?\HID#VID_1A7C&PID_0197#7&1a2b3c&0&0000#{378de44c-56ef-11d1-bc8c-00a0c91405dd}")
            && WindowsPlatform.Matches(@"\\?\HID#VID_1A7C&PID_0196#7&1&0000")
            && WindowsPlatform.Matches(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&00021a7c_PID&0191&Col01#8&1&0000")
            && !WindowsPlatform.Matches(@"\\?\HID#VID_046D&PID_C52B#7&1&0000"));
        var before = platform.HookCalls;
        var moves = stackalloc Platform.Windows.Native.Input[2];
        moves[0] = new Platform.Windows.Native.Input { Type = Platform.Windows.Native.INPUT_MOUSE, Dx = 1, MouseFlags = 1 };    // one pixel right
        moves[1] = new Platform.Windows.Native.Input { Type = Platform.Windows.Native.INPUT_MOUSE, Dx = -1, MouseFlags = 1 };   // and back
        if (Platform.Windows.Native.SendInput(2, moves, sizeof(Platform.Windows.Native.Input)) == 0)
            Console.WriteLine("skip  the hook sees mouse input: this session has no desktop to send input to");
        else
        {
            var until = Environment.TickCount64 + 2000;
            while (platform.HookCalls == before && Environment.TickCount64 < until) Thread.Sleep(20);
            Check("the hook sees mouse input", platform.HookCalls > before);
        }
        Check("every key has a Windows key code", Enum.GetValues<Key>().Where(k => k is not (Key.None or Key.BrightnessUp or Key.BrightnessDown)).All(k => Platform.Windows.Native.Vk(k).Vk != 0));
        platform.OpenAtLogin = true;
        var on = platform.OpenAtLogin;
        platform.OpenAtLogin = false;
        Check("open at login can be set and cleared", on && !platform.OpenAtLogin);
        Console.WriteLine($"      {platform.SystemText}; Evoluent mouse: {platform.Mouse?.Product ?? "not connected"}");
    }
}
