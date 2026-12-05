using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace SideGripX.App.Platform.Linux;

/// <summary>Asks the X server which window is in front. Works on X11, and for X11 apps on Wayland.</summary>
internal static unsafe partial class X11
{
    private const string Lib = "libX11.so.6";
    private static nint _display;
    private static nuint _active, _clients;
    private static bool _tried;
    private static readonly object Lock = new();

    [StructLayout(LayoutKind.Sequential)]
    private struct ClassHint { public nint Name, Class; }

    [LibraryImport(Lib)] private static partial nint XOpenDisplay(nint name);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nuint XInternAtom(nint display, string name, int onlyIfExists);
    [LibraryImport(Lib)] private static partial nuint XDefaultRootWindow(nint display);
    [LibraryImport(Lib)] private static partial int XGetWindowProperty(nint display, nuint window, nuint property, nint offset, nint length, int delete, nuint type,
        out nuint actualType, out int actualFormat, out nuint items, out nuint bytesAfter, out nint data);
    [LibraryImport(Lib)] private static partial int XGetClassHint(nint display, nuint window, ClassHint* hint);
    [LibraryImport(Lib)] private static partial int XFree(nint data);
    [LibraryImport(Lib)] private static partial nint XSetErrorHandler(nint handler);

    /// <summary>A window that closes while being asked about is not a reason to stop the app.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int IgnoreError(nint display, nint error) => 0;

    private static bool Ready()
    {
        if (_tried) return _display != 0;
        _tried = true;
        if (Environment.GetEnvironmentVariable("DISPLAY") is not { Length: > 0 }) return false;
        try
        {
            _display = XOpenDisplay(0);
            if (_display == 0) return false;
            XSetErrorHandler((nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&IgnoreError);
            _active = XInternAtom(_display, "_NET_ACTIVE_WINDOW", 0);
            _clients = XInternAtom(_display, "_NET_CLIENT_LIST", 0);
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { _display = 0; return false; }
    }

    public static bool Available { get { lock (Lock) return Ready(); } }

    private static nuint[] Windows(nuint property)
    {
        const nuint anyType = 0;
        if (XGetWindowProperty(_display, XDefaultRootWindow(_display), property, 0, 4096, 0, anyType, out _, out var format, out var count, out _, out var data) != 0 || data == 0) return [];
        try
        {
            if (format != 32) return [];
            var result = new nuint[(int)count];
            for (var i = 0; i < result.Length; i++) result[i] = ((nuint*)data)[i];   // format 32 is stored as C longs
            return result;
        }
        finally { XFree(data); }
    }

    private static string? Class(nuint window)
    {
        if (window == 0) return null;
        ClassHint hint;
        if (XGetClassHint(_display, window, &hint) == 0) return null;
        var name = Marshal.PtrToStringUTF8(hint.Class);
        if (hint.Name != 0) XFree(hint.Name);
        if (hint.Class != 0) XFree(hint.Class);
        return string.IsNullOrEmpty(name) ? null : name;
    }

    /// <summary>The window class of the window in front, such as "firefox".</summary>
    public static string? FrontClass()
    {
        lock (Lock)
        {
            if (!Ready()) return null;
            var w = Windows(_active);
            return w.Length > 0 ? Class(w[0]) : null;
        }
    }

    /// <summary>The window classes of every open window.</summary>
    public static IReadOnlyList<string> OpenClasses()
    {
        lock (Lock)
        {
            if (!Ready()) return [];
            return Windows(_clients).Select(Class).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
