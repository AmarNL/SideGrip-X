using System.Runtime.InteropServices;
using System.Text;
using static SideGripX.App.Platform.Linux.Native;

namespace SideGripX.App.Platform.Linux;

/// <summary>A pretend mouse or keyboard made with /dev/uinput. Apps see its events as real input.</summary>
internal sealed unsafe class VirtualDevice : IDisposable
{
    private readonly int _fd;
    private readonly object _lock = new();

    private VirtualDevice(int fd) => _fd = fd;

    public static VirtualDevice? Create(string name, ushort product, Action<int> setup, ushort vendor = 0x5347, ushort bus = 0x06)
    {
        var fd = Open("/dev/uinput", O_WRONLY | O_NONBLOCK | O_CLOEXEC);
        if (fd < 0) return null;
        setup(fd);
        // The older setup struct works on every kernel: name[80], id, ff_effects_max, then four tables of 64 ints.
        var dev = new byte[1116];
        Encoding.ASCII.GetBytes(name, 0, Math.Min(name.Length, 79), dev, 0);
        BitConverter.TryWriteBytes(dev.AsSpan(80), bus);      // virtual unless a test pretends otherwise
        BitConverter.TryWriteBytes(dev.AsSpan(82), vendor);    // "SG"
        BitConverter.TryWriteBytes(dev.AsSpan(84), product);
        BitConverter.TryWriteBytes(dev.AsSpan(86), (ushort)1);
        fixed (byte* p = dev)
        {
            if (Native.Write(fd, p, dev.Length) != dev.Length || Ioctl(fd, UI_DEV_CREATE, 0) < 0) { Close(fd); return null; }
        }
        return new VirtualDevice(fd);
    }

    public static VirtualDevice? Mouse(string name = "SideGrip-X Mouse", ushort product = 1, ushort vendor = 0x5347, ushort bus = 0x06) => Create(name, product, fd =>
    {
        Ioctl(fd, UI_SET_EVBIT, EV_KEY);
        Ioctl(fd, UI_SET_EVBIT, EV_REL);
        for (int b = BTN_LEFT; b <= BTN_TASK; b++) Ioctl(fd, UI_SET_KEYBIT, b);
        foreach (var r in new[] { REL_X, REL_Y, REL_HWHEEL, REL_WHEEL, REL_WHEEL_HI_RES, REL_HWHEEL_HI_RES }) Ioctl(fd, UI_SET_RELBIT, r);
    }, vendor, bus);

    public static VirtualDevice? Keyboard() => Create("SideGrip-X Keyboard", 2, fd =>
    {
        Ioctl(fd, UI_SET_EVBIT, EV_KEY);
        for (var k = 1; k < 249; k++) Ioctl(fd, UI_SET_KEYBIT, k);
    });

    /// <summary>Sends events as one report, so apps see them together.</summary>
    public bool Send(params ReadOnlySpan<(ushort Type, ushort Code, int Value)> events)
    {
        var all = stackalloc InputEvent[events.Length + 1];
        for (var i = 0; i < events.Length; i++) all[i] = new InputEvent { Type = events[i].Type, Code = events[i].Code, Value = events[i].Value };
        all[events.Length] = new InputEvent { Type = EV_SYN, Code = SYN_REPORT };
        var size = sizeof(InputEvent) * (events.Length + 1);
        lock (_lock) return Native.Write(_fd, all, size) == size;
    }

    public void Dispose()
    {
        Ioctl(_fd, UI_DEV_DESTROY, 0);
        Close(_fd);
    }
}
