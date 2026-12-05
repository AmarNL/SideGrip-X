namespace SideGripX.Core;

public enum Os { Windows, Linux }

public static class Platform
{
    public static Os Current => OperatingSystem.IsWindows() ? Os.Windows : Os.Linux;
}

/// <summary>Every key SideGrip-X can press. Each backend turns these into its own key codes.</summary>
public enum Key
{
    None,
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    Left, Right, Up, Down, Return, Escape, Backspace, Delete, Tab, Space,
    PageUp, PageDown, Home, End, Insert,
    Minus, Equal, BracketLeft, BracketRight, Backslash, Semicolon, Quote, Comma, Period, Slash, Grave,
    Print, BrowserBack, BrowserForward,
    Super, Ctrl, Alt, Shift,
    VolumeUp, VolumeDown, Mute, PlayPause, NextTrack, PreviousTrack, BrightnessUp, BrightnessDown,
}

[Flags]
public enum Mods { None = 0, Shift = 1, Ctrl = 2, Alt = 4, Super = 8 }

public readonly record struct Chord(Key Key, Mods Mods = Mods.None);

/// <summary>Settings store keys as Mac key codes and flags, so a settings file works on every system.</summary>
public static class MacKeys
{
    public const ulong Shift = 0x20000, Control = 0x40000, Option = 0x80000, Command = 0x100000;

    private static readonly (ushort Code, Key Key)[] Table =
    [
        (0, Key.A), (11, Key.B), (8, Key.C), (2, Key.D), (14, Key.E), (3, Key.F), (5, Key.G), (4, Key.H), (34, Key.I),
        (38, Key.J), (40, Key.K), (37, Key.L), (46, Key.M), (45, Key.N), (31, Key.O), (35, Key.P), (12, Key.Q), (15, Key.R),
        (1, Key.S), (17, Key.T), (32, Key.U), (9, Key.V), (13, Key.W), (7, Key.X), (16, Key.Y), (6, Key.Z),
        (29, Key.D0), (18, Key.D1), (19, Key.D2), (20, Key.D3), (21, Key.D4), (23, Key.D5), (22, Key.D6), (26, Key.D7), (28, Key.D8), (25, Key.D9),
        (122, Key.F1), (120, Key.F2), (99, Key.F3), (118, Key.F4), (96, Key.F5), (97, Key.F6), (98, Key.F7), (100, Key.F8),
        (101, Key.F9), (109, Key.F10), (103, Key.F11), (111, Key.F12),
        (123, Key.Left), (124, Key.Right), (126, Key.Up), (125, Key.Down), (36, Key.Return), (53, Key.Escape),
        (51, Key.Backspace), (117, Key.Delete), (48, Key.Tab), (49, Key.Space),
        (116, Key.PageUp), (121, Key.PageDown), (115, Key.Home), (119, Key.End), (114, Key.Insert),
        (27, Key.Minus), (24, Key.Equal), (33, Key.BracketLeft), (30, Key.BracketRight), (42, Key.Backslash),
        (41, Key.Semicolon), (39, Key.Quote), (43, Key.Comma), (47, Key.Period), (44, Key.Slash), (50, Key.Grave),
        (105, Key.Print),
    ];

    private static readonly Dictionary<ushort, Key> ToKey = Table.ToDictionary(t => t.Code, t => t.Key);
    private static readonly Dictionary<Key, ushort> ToCode = Table.ToDictionary(t => t.Key, t => t.Code);

    public static Key KeyFor(ushort code) => ToKey.GetValueOrDefault(code);
    public static ushort? CodeFor(Key key) => ToCode.TryGetValue(key, out var c) ? c : null;

    // Control is Ctrl, Option is Alt and Command is the Windows or Super key, by where they sit on the keyboard.
    public static Mods ModsFor(ulong flags) =>
        ((flags & Shift) != 0 ? Mods.Shift : 0) | ((flags & Control) != 0 ? Mods.Ctrl : 0)
        | ((flags & Option) != 0 ? Mods.Alt : 0) | ((flags & Command) != 0 ? Mods.Super : 0);

    public static ulong FlagsFor(Mods mods) =>
        (mods.HasFlag(Mods.Shift) ? Shift : 0) | (mods.HasFlag(Mods.Ctrl) ? Control : 0)
        | (mods.HasFlag(Mods.Alt) ? Option : 0) | (mods.HasFlag(Mods.Super) ? Command : 0);

    public static Chord ChordFor(KeyStroke s) => new(KeyFor(s.Code), ModsFor(s.Flags));

    public static string Label(Key key, Mods mods, Os os)
    {
        var parts = new List<string>();
        if (mods.HasFlag(Mods.Ctrl)) parts.Add("Ctrl");
        if (mods.HasFlag(Mods.Alt)) parts.Add("Alt");
        if (mods.HasFlag(Mods.Shift)) parts.Add("Shift");
        if (mods.HasFlag(Mods.Super)) parts.Add(os == Os.Windows ? "Win" : "Super");
        parts.Add(key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
            Key.Return => "Enter", Key.Escape => "Esc", Key.PageUp => "PgUp", Key.PageDown => "PgDn",
            Key.Minus => "-", Key.Equal => "=", Key.BracketLeft => "[", Key.BracketRight => "]", Key.Backslash => "\\",
            Key.Semicolon => ";", Key.Quote => "'", Key.Comma => ",", Key.Period => ".", Key.Slash => "/", Key.Grave => "`",
            Key.Left => "←", Key.Right => "→", Key.Up => "↑", Key.Down => "↓",
            _ => key.ToString(),
        });
        return string.Join("+", parts);
    }
}
