using System.Runtime.InteropServices;
using SideGripX.Core;

namespace SideGripX.App.Platform.Linux;

/// <summary>The kernel's input interface: evdev to read the mouse, uinput to make events.</summary>
internal static unsafe partial class Native
{
    public const int O_RDONLY = 0, O_WRONLY = 1, O_NONBLOCK = 0x800, O_CLOEXEC = 0x80000;
    public const ushort EV_SYN = 0, EV_KEY = 1, EV_REL = 2, EV_MSC = 4;
    public const ushort SYN_REPORT = 0;
    public const ushort REL_X = 0, REL_Y = 1, REL_HWHEEL = 6, REL_WHEEL = 8, REL_WHEEL_HI_RES = 11, REL_HWHEEL_HI_RES = 12;
    public const ushort BTN_LEFT = 0x110, BTN_TASK = 0x117;
    public const short POLLIN = 1;

    public const uint EVIOCGID = 0x80084502, EVIOCGRAB = 0x40044590;
    public static uint EVIOCGNAME(int len) => 0x80000000 | ((uint)len << 16) | 0x4506;
    public static uint EVIOCGBIT(int ev, int len) => 0x80000000 | ((uint)len << 16) | 0x4500 | (uint)(0x20 + ev);
    public const uint UI_SET_EVBIT = 0x40045564, UI_SET_KEYBIT = 0x40045565, UI_SET_RELBIT = 0x40045566, UI_DEV_CREATE = 0x5501, UI_DEV_DESTROY = 0x5502;

    [StructLayout(LayoutKind.Sequential)]
    public struct InputEvent
    {
        public long Sec, Usec;
        public ushort Type, Code;
        public int Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd { public int Fd; public short Events, Revents; }

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    public static partial int Open(string path, int flags);
    [LibraryImport("libc", EntryPoint = "close")]
    public static partial int Close(int fd);
    [LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
    public static partial nint Read(int fd, void* buffer, nint count);
    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    public static partial nint Write(int fd, void* buffer, nint count);
    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    public static partial int Ioctl(int fd, nuint request, nint arg);
    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    public static partial int Ioctl(int fd, nuint request, void* arg);
    [LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
    public static partial int Poll(PollFd* fds, nuint count, int timeout);
    [LibraryImport("libc", EntryPoint = "access", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Access(string path, int mode);
    public const int R_OK = 4, W_OK = 2;

    /// <summary>Bits from EVIOCGBIT, such as which buttons or axes a device has.</summary>
    public static bool HasBit(int fd, int ev, int code)
    {
        var bits = stackalloc byte[96];
        if (Ioctl(fd, EVIOCGBIT(ev, 96), bits) < 0) return false;
        return (bits[code / 8] & (1 << (code % 8))) != 0;
    }

    /// <summary>The kernel's key code for each key.</summary>
    public static ushort Code(Key key) => key switch
    {
        >= Key.F1 and <= Key.F10 => (ushort)(59 + (key - Key.F1)),
        Key.F11 => 87, Key.F12 => 88,
        Key.D0 => 11,
        >= Key.D1 and <= Key.D9 => (ushort)(2 + (key - Key.D1)),
        Key.Q => 16, Key.W => 17, Key.E => 18, Key.R => 19, Key.T => 20, Key.Y => 21, Key.U => 22, Key.I => 23, Key.O => 24, Key.P => 25,
        Key.A => 30, Key.S => 31, Key.D => 32, Key.F => 33, Key.G => 34, Key.H => 35, Key.J => 36, Key.K => 37, Key.L => 38,
        Key.Z => 44, Key.X => 45, Key.C => 46, Key.V => 47, Key.B => 48, Key.N => 49, Key.M => 50,
        Key.Escape => 1, Key.Minus => 12, Key.Equal => 13, Key.Backspace => 14, Key.Tab => 15,
        Key.BracketLeft => 26, Key.BracketRight => 27, Key.Return => 28, Key.Ctrl => 29,
        Key.Semicolon => 39, Key.Quote => 40, Key.Grave => 41, Key.Shift => 42, Key.Backslash => 43,
        Key.Comma => 51, Key.Period => 52, Key.Slash => 53, Key.Alt => 56, Key.Space => 57,
        Key.Print => 99, Key.Home => 102, Key.Up => 103, Key.PageUp => 104, Key.Left => 105, Key.Right => 106,
        Key.End => 107, Key.Down => 108, Key.PageDown => 109, Key.Insert => 110, Key.Delete => 111,
        Key.Mute => 113, Key.VolumeDown => 114, Key.VolumeUp => 115, Key.Super => 125,
        Key.BrowserBack => 158, Key.BrowserForward => 159, Key.NextTrack => 163, Key.PlayPause => 164, Key.PreviousTrack => 165,
        Key.BrightnessDown => 224, Key.BrightnessUp => 225,
        _ => 0,
    };

    /// <summary>For typing text without a helper program: the key and Shift for each character on a US keyboard.</summary>
    public static (Key Key, bool Shift)? Typed(char c)
    {
        if (c is >= 'a' and <= 'z') return (Key.A + (c - 'a'), false);
        if (c is >= 'A' and <= 'Z') return (Key.A + (c - 'A'), true);
        if (c is >= '0' and <= '9') return (Key.D0 + (c - '0'), false);
        const string plain = " \n\t-=[]\\;',./`", shifted = "_+{}|:\"<>?~", digits = ")!@#$%^&*(";
        Key[] plainKeys = [Key.Space, Key.Return, Key.Tab, Key.Minus, Key.Equal, Key.BracketLeft, Key.BracketRight, Key.Backslash, Key.Semicolon, Key.Quote, Key.Comma, Key.Period, Key.Slash, Key.Grave];
        Key[] shiftedKeys = [Key.Minus, Key.Equal, Key.BracketLeft, Key.BracketRight, Key.Backslash, Key.Semicolon, Key.Quote, Key.Comma, Key.Period, Key.Slash, Key.Grave];
        if (plain.IndexOf(c) is var i and >= 0) return (plainKeys[i], false);
        if (shifted.IndexOf(c) is var j and >= 0) return (shiftedKeys[j], true);
        if (digits.IndexOf(c) is var d and >= 0) return (Key.D0 + d, true);
        return null;
    }
}
