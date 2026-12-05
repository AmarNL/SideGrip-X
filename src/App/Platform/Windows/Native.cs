using System.Runtime.InteropServices;
using SideGripX.Core;

namespace SideGripX.App.Platform.Windows;

internal static unsafe partial class Native
{
    public const int WH_MOUSE_LL = 14;
    public const uint WM_INPUT = 0x00FF, WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204,
        WM_RBUTTONUP = 0x0205, WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208, WM_MOUSEWHEEL = 0x020A, WM_XBUTTONDOWN = 0x020B,
        WM_XBUTTONUP = 0x020C, WM_MOUSEHWHEEL = 0x020E, WM_USER = 0x0400, WM_QUIT = 0x0012;
    public const uint LLMHF_INJECTED = 1, LLMHF_LOWER_IL_INJECTED = 2;
    public const uint RIDEV_INPUTSINK = 0x100, RID_INPUT = 0x10000003, RIM_TYPEMOUSE = 0, RIDI_DEVICENAME = 0x20000007;
    public const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    public const uint MOUSEEVENTF_LEFTDOWN = 2, MOUSEEVENTF_LEFTUP = 4, MOUSEEVENTF_RIGHTDOWN = 8, MOUSEEVENTF_RIGHTUP = 0x10,
        MOUSEEVENTF_MIDDLEDOWN = 0x20, MOUSEEVENTF_MIDDLEUP = 0x40, MOUSEEVENTF_XDOWN = 0x80, MOUSEEVENTF_XUP = 0x100,
        MOUSEEVENTF_WHEEL = 0x800, MOUSEEVENTF_HWHEEL = 0x1000;
    public const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_UNICODE = 4;
    public static readonly nint HWND_MESSAGE = -3;

    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MouseHook { public Point Pt; public uint MouseData, Flags, Time; public nuint ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Msg { public nint Hwnd; public uint Message; public nuint WParam; public nint LParam; public uint Time; public Point Pt; public uint Private; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WndClassEx
    {
        public uint Size, Style; public nint WndProc; public int ClassExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background, MenuName, ClassName, IconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputDevice { public ushort UsagePage, Usage; public uint Flags; public nint Target; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputHeader { public uint Type, Size; public nint Device; public nuint WParam; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawMouse { public ushort Flags, Pad; public ushort ButtonFlags, ButtonData; public uint RawButtons; public int LastX, LastY; public uint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputDeviceList { public nint Device; public uint Type; }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct Input
    {
        [FieldOffset(0)] public uint Type;
        // Mouse
        [FieldOffset(8)] public int Dx;
        [FieldOffset(12)] public int Dy;
        [FieldOffset(16)] public uint MouseData;
        [FieldOffset(20)] public uint MouseFlags;
        [FieldOffset(32)] public nuint MouseExtra;
        // Keyboard
        [FieldOffset(8)] public ushort Vk;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint KeyFlags;
        [FieldOffset(24)] public nuint KeyExtra;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HidAttributes { public uint Size; public ushort VendorID, ProductID, VersionNumber; }

    [LibraryImport("user32.dll", SetLastError = true)] public static partial nint SetWindowsHookExW(int id, nint proc, nint module, uint thread);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32.dll")] public static partial nint CallNextHookEx(nint hook, int code, nuint wParam, nint lParam);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorPos(out Point p);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetCursorPos(int x, int y);
    [LibraryImport("user32.dll", SetLastError = true)] public static partial uint SendInput(uint count, Input* inputs, int size);
    [LibraryImport("user32.dll")] public static partial uint MapVirtualKeyW(uint code, uint type);
    [LibraryImport("user32.dll")] public static partial int GetMessageW(out Msg msg, nint hwnd, uint min, uint max);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool TranslateMessage(in Msg msg);
    [LibraryImport("user32.dll")] public static partial nint DispatchMessageW(in Msg msg);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool PostThreadMessageW(uint thread, uint msg, nuint w, nint l);
    [LibraryImport("user32.dll")] public static partial ushort RegisterClassExW(in WndClassEx c);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(uint exStyle, string className, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32.dll")] public static partial nint DefWindowProcW(nint hwnd, uint msg, nuint w, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyWindow(nint hwnd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterRawInputDevices(RawInputDevice* devices, uint count, uint size);
    [LibraryImport("user32.dll")] public static partial uint GetRawInputData(nint raw, uint command, void* data, ref uint size, uint headerSize);
    [LibraryImport("user32.dll")] public static partial uint GetRawInputBuffer(void* data, ref uint size, uint headerSize);
    [LibraryImport("user32.dll")] public static partial uint GetRawInputDeviceInfoW(nint device, uint command, char* data, ref uint size);
    [LibraryImport("user32.dll")] public static partial uint GetRawInputDeviceList(RawInputDeviceList* list, ref uint count, uint size);
    [LibraryImport("user32.dll")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] public static partial uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [LibraryImport("kernel32.dll")] public static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)] public static partial nint GetModuleHandleW(string? name);
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial nint CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool CloseHandle(nint handle);
    [LibraryImport("hid.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool HidD_GetAttributes(nint device, ref HidAttributes attributes);
    [LibraryImport("hid.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool HidD_GetProductString(nint device, char* buffer, uint size);

    /// <summary>Windows' virtual key code for each key, and whether it is an extended key.</summary>
    public static (ushort Vk, bool Extended) Vk(Key key) => key switch
    {
        >= Key.A and <= Key.Z => ((ushort)('A' + (key - Key.A)), false),
        >= Key.D0 and <= Key.D9 => ((ushort)('0' + (key - Key.D0)), false),
        >= Key.F1 and <= Key.F12 => ((ushort)(0x70 + (key - Key.F1)), false),
        Key.Left => (0x25, true), Key.Up => (0x26, true), Key.Right => (0x27, true), Key.Down => (0x28, true),
        Key.PageUp => (0x21, true), Key.PageDown => (0x22, true), Key.End => (0x23, true), Key.Home => (0x24, true),
        Key.Insert => (0x2D, true), Key.Delete => (0x2E, true),
        Key.Return => (0x0D, false), Key.Escape => (0x1B, false), Key.Backspace => (0x08, false), Key.Tab => (0x09, false), Key.Space => (0x20, false),
        Key.Minus => (0xBD, false), Key.Equal => (0xBB, false), Key.BracketLeft => (0xDB, false), Key.BracketRight => (0xDD, false),
        Key.Backslash => (0xDC, false), Key.Semicolon => (0xBA, false), Key.Quote => (0xDE, false), Key.Comma => (0xBC, false),
        Key.Period => (0xBE, false), Key.Slash => (0xBF, false), Key.Grave => (0xC0, false),
        Key.Print => (0x2C, true), Key.BrowserBack => (0xA6, true), Key.BrowserForward => (0xA7, true),
        Key.Super => (0x5B, true), Key.Ctrl => (0x11, false), Key.Alt => (0x12, false), Key.Shift => (0x10, false),
        Key.Mute => (0xAD, true), Key.VolumeDown => (0xAE, true), Key.VolumeUp => (0xAF, true),
        Key.NextTrack => (0xB0, true), Key.PreviousTrack => (0xB1, true), Key.PlayPause => (0xB3, true),
        _ => (0, false),
    };
}
