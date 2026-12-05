using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using SideGripX.Core;
using static SideGripX.App.Platform.Windows.Native;

namespace SideGripX.App.Platform.Windows;

/// <summary>Watches all mouse input with a low-level hook, and uses raw input to tell which mouse each event came from.
/// Events from the Evoluent mouse are changed or hidden; everything else passes untouched.</summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsPlatform : IPlatform, IOutput
{
    private const nuint Marker = 0x45564F4C;   // marks the events this app makes
    private static WindowsPlatform? _instance;

    private readonly object _lock = new();
    private readonly HashSet<nint> _evoluent = [], _others = [];
    private Thread? _thread;
    private uint _threadId;
    private nint _hook, _window;
    private Engine? _engine;
    private bool _lastWasEvoluent, _rawInput, _button6;
    private long _hookCalls, _checkedCalls;
    private Point _checkedPos;
    private int _timeouts;
    private byte[] _buffer = new byte[16 * 1024];

    // --- Starting ---

    public bool Start(Engine engine)
    {
        lock (_lock)
        {
            _engine = engine;
            if (_thread != null) { CheckHook(); return true; }
            _instance = this;
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() => Run(ready)) { Name = "mouse events", IsBackground = true, Priority = ThreadPriority.Highest };
            _thread.Start();
            ready.Wait(5000);
            return _hook != 0;
        }
    }

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = GetCurrentThreadId();
        var module = GetModuleHandleW(null);
        var name = "SideGripX.Events";
        fixed (char* className = name)
        {
            var wc = new WndClassEx { Size = (uint)sizeof(WndClassEx), WndProc = (nint)(delegate* unmanaged<nint, uint, nuint, nint, nint>)&WndProc, Instance = module, ClassName = (nint)className };
            RegisterClassExW(wc);
            _window = CreateWindowExW(0, name, "SideGrip-X", 0, 0, 0, 0, 0, HWND_MESSAGE, 0, module, 0);
        }
        var device = new RawInputDevice { UsagePage = 1, Usage = 2, Flags = RIDEV_INPUTSINK, Target = _window };
        _rawInput = _window != 0 && RegisterRawInputDevices(&device, 1, (uint)sizeof(RawInputDevice));
        _hook = SetWindowsHookExW(WH_MOUSE_LL, (nint)(delegate* unmanaged<int, nuint, nint, nint>)&HookProc, module, 0);
        ready.Set();
        while (GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            if (msg.Hwnd == 0 && msg.Message == WM_USER) { Reinstall(); continue; }
            TranslateMessage(msg);
            DispatchMessageW(msg);
        }
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        if (_window != 0) DestroyWindow(_window);
    }

    private void Reinstall()
    {
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        _hook = SetWindowsHookExW(WH_MOUSE_LL, (nint)(delegate* unmanaged<int, nuint, nint, nint>)&HookProc, GetModuleHandleW(null), 0);
    }

    /// <summary>Windows quietly removes a hook that answered too slowly. If the pointer moved but the hook heard nothing, put it back.</summary>
    private void CheckHook()
    {
        GetCursorPos(out var pos);
        var calls = Interlocked.Read(ref _hookCalls);
        var moved = pos.X != _checkedPos.X || pos.Y != _checkedPos.Y;
        if (moved && calls == _checkedCalls && _checkedCalls > 0)
        {
            _timeouts++;
            PostThreadMessageW(_threadId, WM_USER, 0, 0);
        }
        (_checkedPos, _checkedCalls) = (pos, calls);
    }

    // --- Telling mice apart ---

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nuint w, nint l)
    {
        if (msg == WM_INPUT && _instance is { } me)
        {
            uint size = 0;
            GetRawInputData(l, RID_INPUT, null, ref size, (uint)sizeof(RawInputHeader));
            var data = stackalloc byte[(int)Math.Max(size, 64)];
            if (GetRawInputData(l, RID_INPUT, data, ref size, (uint)sizeof(RawInputHeader)) != uint.MaxValue) me.Raw((RawInputHeader*)data);
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    /// <summary>Reads raw input that arrived before this hook call, so the event can be matched to its mouse.</summary>
    private void DrainRaw()
    {
        fixed (byte* buffer = _buffer)
        {
            while (true)
            {
                var size = (uint)_buffer.Length;
                var count = GetRawInputBuffer(buffer, ref size, (uint)sizeof(RawInputHeader));
                if (count == 0 || count == uint.MaxValue) return;
                var p = buffer;
                for (var i = 0; i < count; i++)
                {
                    var header = (RawInputHeader*)p;
                    Raw(header);
                    p += (header->Size + 7) & ~7u;   // each block is aligned to 8 bytes
                }
            }
        }
    }

    private void Raw(RawInputHeader* header)
    {
        if (header->Type != RIM_TYPEMOUSE) return;
        _lastWasEvoluent = IsEvoluent(header->Device);
        if (!_lastWasEvoluent) return;
        // Windows has no message for a sixth button. Some drivers still report it here.
        var mouse = (RawMouse*)((byte*)header + sizeof(RawInputHeader));
        var six = (mouse->RawButtons & 0x20) != 0;
        if (six != _button6)
        {
            if (six) _sixSeen = true;
            _button6 = six;
            var engine = _engine;
            ThreadPool.QueueUserWorkItem(_ => engine?.Button(5, six));
        }
    }

    private bool IsEvoluent(nint device)
    {
        if (device == 0) return false;   // made by software
        if (_evoluent.Contains(device)) return true;
        if (_others.Contains(device)) return false;
        var yes = DeviceName(device) is { } name && Matches(name);
        (yes ? _evoluent : _others).Add(device);
        return yes;
    }

    private static string? DeviceName(nint device)
    {
        uint size = 0;
        GetRawInputDeviceInfoW(device, RIDI_DEVICENAME, null, ref size);
        if (size == 0) return null;
        var name = stackalloc char[(int)size + 1];
        return GetRawInputDeviceInfoW(device, RIDI_DEVICENAME, name, ref size) == uint.MaxValue ? null : new string(name);
    }

    /// <summary>Device names look like \\?\HID#VID_1A7C&amp;PID_0197#..., or with VID&amp;00021A7C over Bluetooth.</summary>
    internal static bool Matches(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, @"VID[_&](000[12])?1A7C[_&]PID[_&](0191|0192|0195|0196|0197)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    // --- The hook ---

    [UnmanagedCallersOnly]
    private static nint HookProc(int code, nuint w, nint l)
    {
        var me = _instance;
        if (code >= 0 && me != null)
        {
            try { if (me.Handle((uint)w, (MouseHook*)l)) return 1; }
            catch (Exception e) { Trace.WriteLine(e); }   // never let an error stop the mouse
        }
        return CallNextHookEx(0, code, w, l);
    }

    /// <summary>Returns true to hide the event from apps.</summary>
    private bool Handle(uint message, MouseHook* e)
    {
        Interlocked.Increment(ref _hookCalls);
        if ((e->Flags & (LLMHF_INJECTED | LLMHF_LOWER_IL_INJECTED)) != 0 || e->ExtraInfo == Marker) return false;
        if (_rawInput) DrainRaw();
        if (!_lastWasEvoluent || _engine is not { } engine) return false;
        switch (message)
        {
            case WM_MOUSEMOVE:
            {
                GetCursorPos(out var old);
                int dx = e->Pt.X - old.X, dy = e->Pt.Y - old.Y;
                if (engine.Move(dx, dy) is not { } m) return true;           // kept still
                if (m.Dx == dx && m.Dy == dy) return false;
                SetCursorPos(old.X + m.Dx, old.Y + m.Dy);
                return true;
            }
            case WM_LBUTTONDOWN or WM_LBUTTONUP: return !engine.Button(0, message == WM_LBUTTONDOWN);
            case WM_RBUTTONDOWN or WM_RBUTTONUP: return !engine.Button(1, message == WM_RBUTTONDOWN);
            case WM_MBUTTONDOWN or WM_MBUTTONUP: return !engine.Button(2, message == WM_MBUTTONDOWN);
            case WM_XBUTTONDOWN or WM_XBUTTONUP: return !engine.Button((e->MouseData >> 16) == 1 ? 3 : 4, message == WM_XBUTTONDOWN);
            case WM_MOUSEWHEEL: return !engine.Wheel((short)(e->MouseData >> 16), 0);
            case WM_MOUSEHWHEEL: return !engine.Wheel(0, (short)(e->MouseData >> 16));
            default: return false;
        }
    }

    // --- What the engine asks for ---

    private static void Send(ReadOnlySpan<Input> inputs)
    {
        fixed (Input* p = inputs) SendInput((uint)inputs.Length, p, sizeof(Input));
    }

    private static Input MouseInput(uint flags, uint data = 0) => new() { Type = INPUT_MOUSE, MouseFlags = flags, MouseData = data, MouseExtra = Marker };

    public void Button(int button, bool down)
    {
        var flags = button switch
        {
            0 => down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP,
            1 => down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP,
            2 => down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP,
            _ => down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP,
        };
        Send([MouseInput(flags, button switch { 3 => 1u, 4 => 2u, _ => 0u })]);
    }

    public void Key(Key key, bool down)
    {
        if (key is Core.Key.BrightnessUp or Core.Key.BrightnessDown) { if (down) Brightness(key == Core.Key.BrightnessUp ? 10 : -10); return; }
        var (vk, extended) = Vk(key);
        if (vk == 0) return;
        Send([new Input
        {
            Type = INPUT_KEYBOARD, Vk = vk, Scan = (ushort)MapVirtualKeyW(vk, 0), KeyExtra = Marker,
            KeyFlags = (extended ? KEYEVENTF_EXTENDEDKEY : 0) | (down ? 0 : KEYEVENTF_KEYUP),
        }]);
    }

    public void Wheel(int vertical, int horizontal)
    {
        if (vertical != 0) Send([MouseInput(MOUSEEVENTF_WHEEL, (uint)vertical)]);
        if (horizontal != 0) Send([MouseInput(MOUSEEVENTF_HWHEEL, (uint)horizontal)]);
    }

    /// <summary>Types each character directly, so any language works and the clipboard is left alone.</summary>
    public void TypeText(string text) => Task.Run(() =>
    {
        var inputs = new List<Input>();
        foreach (var c in text.Replace("\r\n", "\n"))
        {
            if (c == '\n')
            {
                inputs.Add(new Input { Type = INPUT_KEYBOARD, Vk = 0x0D, KeyExtra = Marker });
                inputs.Add(new Input { Type = INPUT_KEYBOARD, Vk = 0x0D, KeyFlags = KEYEVENTF_KEYUP, KeyExtra = Marker });
                continue;
            }
            inputs.Add(new Input { Type = INPUT_KEYBOARD, Scan = c, KeyFlags = KEYEVENTF_UNICODE, KeyExtra = Marker });
            inputs.Add(new Input { Type = INPUT_KEYBOARD, Scan = c, KeyFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP, KeyExtra = Marker });
        }
        Send(inputs.ToArray());
    });

    public void Open(string path) => Task.Run(() =>
    {
        try { using var _ = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    });

    public void RunCommand(string command) => Task.Run(() =>
    {
        try { using var _ = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", command]) { UseShellExecute = false, CreateNoWindow = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    });

    /// <summary>Windows has no brightness key to press, so this sets the built-in screen's brightness directly.</summary>
    private static void Brightness(int change) => Task.Run(() =>
    {
        var script = "$b=(Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightness -ErrorAction Stop | Select-Object -First 1).CurrentBrightness;" +
            $"Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightnessMethods | Invoke-CimMethod -MethodName WmiSetBrightness -Arguments @{{Timeout=1;Brightness=[byte][math]::Max(0,[math]::Min(100,$b+({change})))}}";
        try { using var _ = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", script]) { UseShellExecute = false, CreateNoWindow = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    });

    // --- Status ---

    public MouseInfo? Mouse
    {
        get
        {
            uint count = 0;
            GetRawInputDeviceList(null, ref count, (uint)sizeof(RawInputDeviceList));
            if (count == 0) return null;
            var list = new RawInputDeviceList[count];
            fixed (RawInputDeviceList* p = list)
                if (GetRawInputDeviceList(p, ref count, (uint)sizeof(RawInputDeviceList)) == uint.MaxValue) return null;
            foreach (var d in list.Take((int)count))
            {
                if (d.Type != RIM_TYPEMOUSE || DeviceName(d.Device) is not { } name || !Matches(name)) continue;
                var bluetooth = name.Contains("{00001124", StringComparison.OrdinalIgnoreCase) || name.Contains("BTH", StringComparison.OrdinalIgnoreCase);
                var product = "Evoluent VerticalMouse";
                var attributes = new HidAttributes { Size = (uint)sizeof(HidAttributes) };
                var handle = CreateFileW(name, 0, 3, 0, 3, 0, 0);   // no access needed for these details
                if (handle != -1)
                {
                    var text = stackalloc char[128];
                    if (HidD_GetProductString(handle, text, 256)) product = new string(text).Trim();
                    HidD_GetAttributes(handle, ref attributes);
                    CloseHandle(handle);
                }
                return new MouseInfo(product, bluetooth ? "Bluetooth" : "USB", attributes.ProductID, attributes.VersionNumber);
            }
            return null;
        }
    }

    internal long HookCalls => Interlocked.Read(ref _hookCalls);
    public bool Allowed => true;
    public string AllowText => "";
    public Task<string?> AllowAsync() => Task.FromResult<string?>(null);
    public bool Receiving => _hook != 0;
    public bool CanIdentify => _rawInput;
    public string CanIdentifyText => _rawInput ? "Supported: only the Evoluent mouse is changed" : "Not available, so buttons can't be changed";
    public int Timeouts => _timeouts;
    /// <summary>Whether Windows has reported the sixth button at all.</summary>
    public bool SeenButton6 => _sixSeen;
    private bool _sixSeen;

    public string? FrontApp()
    {
        var window = GetForegroundWindow();
        if (window == 0) return null;
        GetWindowThreadProcessId(window, out var pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (ArgumentException) { return null; }
    }

    public IReadOnlyList<RunningApp> RunningApps()
    {
        var apps = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle == 0 || p.Id == Environment.ProcessId || apps.ContainsKey(p.ProcessName)) continue;
                    apps[p.ProcessName] = new RunningApp(p.ProcessName, Describe(p) ?? p.ProcessName);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string? Describe(Process p)
    {
        try { return p.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } d ? d : null; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return null; }
    }

    private readonly ConditionalWeakTable<string, string> _names = new();

    public string AppName(string id)
    {
        if (_names.TryGetValue(id, out var known)) return known;
        var name = id;
        foreach (var p in Process.GetProcessesByName(id))
            using (p) if (Describe(p) is { } d) { name = d; break; }
        _names.AddOrUpdate(id, name);
        return name;
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool OpenAtLogin
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("SideGrip-X") != null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("SideGrip-X", $"\"{Environment.ProcessPath}\" --background");
            else k.DeleteValue("SideGrip-X", false);
        }
    }

    public string SystemText => $"Windows {Environment.OSVersion.Version}, {RuntimeInformation.OSArchitecture}";

    public void Dispose()
    {
        if (_thread == null) return;
        PostThreadMessageW(_threadId, WM_QUIT, 0, 0);
        _thread.Join(1000);
        _thread = null;
    }
}
