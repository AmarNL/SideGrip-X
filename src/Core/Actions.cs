namespace SideGripX.Core;

public enum ActionKind
{
    Disabled, Click, DoubleClick, Key, Media, Macro, Open, Secondary, Modifier,
    SlowPointer, DragLock, Gesture, HoldScroll, Shortcut, Text, Run, PointerSpeed,
}

/// <summary>Optional functions. Every one is off until the person turns it on. The names are saved in settings.</summary>
public enum Feature { tapHold, dragLock, gestures, holdScroll, slowPointer, shortcuts, savedText, appButtons, smoothScroll, reverseScroll, ignoreBounces, autoPause, dock, smartScroll, autoClick, clickLock }

public sealed record ActionDef(int Id, string Name, ActionKind Kind)
{
    public int Button { get; init; }              // for clicks: 0 left, 1 right, 2 middle
    public Mods Mods { get; init; }               // for clicks and modifier keys
    public Chord[] Keys { get; init; } = [];      // for keys, pressed one after another
    public Key Media { get; init; }
    public string Command { get; init; } = "";    // for Run

    /// <summary>The function that must be switched on before this action works.</summary>
    public Feature? Feature => Kind switch
    {
        ActionKind.SlowPointer => Core.Feature.slowPointer,
        ActionKind.DragLock => Core.Feature.dragLock,
        ActionKind.Gesture => Core.Feature.gestures,
        ActionKind.HoldScroll => Core.Feature.holdScroll,
        ActionKind.Shortcut => Core.Feature.shortcuts,
        ActionKind.Text => Core.Feature.savedText,
        _ => null,
    };

    /// <summary>Finishes at once and needs nothing else chosen, so it can be a hold or gesture action.</summary>
    public bool IsSimple => Kind is ActionKind.Key or ActionKind.Media or ActionKind.DoubleClick or ActionKind.Run or ActionKind.PointerSpeed;
}

/// <summary>What a button can do. The ids are SideGrip's, and are saved in people's settings, so never reuse one.</summary>
public static class Actions
{
    public const int MacroID = 14, SecondaryID = 25, OpenID = 100;

    public static IReadOnlyList<(string Name, ActionDef[] Actions)> Groups { get; private set; } = For(Platform.Current);
    public static IReadOnlyList<ActionDef> All { get; private set; } = Groups.SelectMany(g => g.Actions).ToArray();
    private static Dictionary<int, ActionDef> _byId = All.ToDictionary(a => a.Id);

    public static ActionDef? Get(int id) => _byId.GetValueOrDefault(id);

    /// <summary>For tests: use another system's actions.</summary>
    public static void Use(Os os)
    {
        Groups = For(os);
        All = Groups.SelectMany(g => g.Actions).ToArray();
        _byId = All.ToDictionary(a => a.Id);
    }

    private static ActionDef K(int id, string name, Key key, Mods mods = Mods.None) => new(id, name, ActionKind.Key) { Keys = [new(key, mods)] };
    private static ActionDef Media(int id, string name, Key key) => new(id, name, ActionKind.Media) { Media = key };

    public static (string, ActionDef[])[] For(Os os)
    {
        var win = os == Os.Windows;
        const Mods ctrl = Mods.Ctrl, ctrlShift = Mods.Ctrl | Mods.Shift;
        return
        [
            ("Mouse", [
                new(1, "Left Click", ActionKind.Click) { Button = 0 },
                new(2, "Right Click", ActionKind.Click) { Button = 1 },
                new(37, "Middle Click", ActionKind.Click) { Button = 2 },
                new(9, "Double Click", ActionKind.DoubleClick),
                new(15, "Left Click + Ctrl", ActionKind.Click) { Button = 0, Mods = Mods.Ctrl },
                new(16, "Left Click + Alt", ActionKind.Click) { Button = 0, Mods = Mods.Alt },
                new(17, "Left Click + Shift", ActionKind.Click) { Button = 0, Mods = Mods.Shift },
                new(101, "Slow Pointer While Held", ActionKind.SlowPointer),
                new(102, "Drag Lock", ActionKind.DragLock),
                new(103, "Gestures", ActionKind.Gesture),
                new(104, "Hold to Scroll", ActionKind.HoldScroll),
                new(165, "Change Pointer Speed", ActionKind.PointerSpeed),
                new(25, "Secondary Functions", ActionKind.Secondary),
                new(0, "Disabled", ActionKind.Disabled),
            ]),
            ("Custom", [
                new(14, "Keystroke Recording", ActionKind.Macro),
                new(100, "Open App, File or Folder", ActionKind.Open),
                new(105, "Run Command", ActionKind.Shortcut),
                new(106, "Type Saved Text", ActionKind.Text),
            ]),
            ("Browser and Tabs", [
                K(4, "Back", Key.BrowserBack),
                K(12, "Forward", Key.BrowserForward),
                K(110, "Reload", Key.R, ctrl),
                K(111, "New Tab", Key.T, ctrl),
                K(112, "Reopen Closed Tab", Key.T, ctrlShift),
                K(113, "Previous Tab", Key.Tab, ctrlShift),
                K(114, "Next Tab", Key.Tab, ctrl),
                K(115, "Zoom In", Key.Equal, ctrl),
                K(116, "Zoom Out", Key.Minus, ctrl),
            ]),
            ("Editing", [
                K(6, "Copy", Key.C, ctrl),
                K(7, "Cut", Key.X, ctrl),
                K(21, "Paste", Key.V, ctrl),
                K(120, "Select All", Key.A, ctrl),
                K(33, "Undo", Key.Z, ctrl),
                win ? K(121, "Redo", Key.Y, ctrl) : K(121, "Redo", Key.Z, ctrlShift),
                K(122, "Save", Key.S, ctrl),
                K(11, "Find", Key.F, ctrl),
            ]),
            ("Sound and Screen", [
                Media(130, "Play/Pause", Key.PlayPause),
                Media(131, "Next Track", Key.NextTrack),
                Media(132, "Previous Track", Key.PreviousTrack),
                Media(133, "Volume Up", Key.VolumeUp),
                Media(134, "Volume Down", Key.VolumeDown),
                Media(135, "Mute", Key.Mute),
                Media(136, "Brightness Up", Key.BrightnessUp),
                Media(137, "Brightness Down", Key.BrightnessDown),
            ]),
            ("Windows and Desktop", win
                ? [
                    K(31, "Task View", Key.Tab, Mods.Super),
                    K(32, "Switch Windows", Key.Tab, Mods.Ctrl | Mods.Alt),
                    K(34, "Previous Desktop", Key.Left, Mods.Ctrl | Mods.Super),
                    K(35, "Next Desktop", Key.Right, Mods.Ctrl | Mods.Super),
                    K(27, "Show/Hide Desktop", Key.D, Mods.Super),
                    K(28, "Start Menu", Key.Super),
                    K(140, "Next Window", Key.Tab, Mods.Alt),
                    K(141, "Full Screen", Key.F11),
                    K(5, "Close", Key.W, ctrl),
                    K(146, "Close Window", Key.F4, Mods.Alt),
                    K(18, "Minimize", Key.Down, Mods.Super),
                    K(147, "Maximize", Key.Up, Mods.Super),
                    K(142, "Search", Key.S, Mods.Super),
                    K(148, "Run", Key.R, Mods.Super),
                    K(143, "Lock Screen", Key.L, Mods.Super),
                    K(144, "Emoji Picker", Key.Period, Mods.Super),
                    K(13, "Properties", Key.Return, Mods.Alt),
                    K(3, "File Explorer", Key.E, Mods.Super),
                    K(24, "Screenshot to File", Key.Print, Mods.Super),
                    K(22, "Screenshot to Clipboard", Key.Print),
                    K(145, "Screenshot Toolbar", Key.S, Mods.Super | Mods.Shift),
                ]
                : [
                    K(31, "Activities Overview", Key.Super),
                    K(32, "Show Apps", Key.A, Mods.Super),
                    K(34, "Previous Workspace", Key.Left, Mods.Ctrl | Mods.Alt),
                    K(35, "Next Workspace", Key.Right, Mods.Ctrl | Mods.Alt),
                    K(27, "Show/Hide Desktop", Key.D, Mods.Super),
                    K(28, "Notifications", Key.V, Mods.Super),
                    K(140, "Next Window", Key.Tab, Mods.Alt),
                    K(141, "Full Screen", Key.F11),
                    K(5, "Close", Key.W, ctrl),
                    K(146, "Close Window", Key.F4, Mods.Alt),
                    K(18, "Minimize", Key.H, Mods.Super),
                    K(147, "Maximize", Key.Up, Mods.Super),
                    K(142, "Search", Key.Super),
                    K(148, "Run", Key.F2, Mods.Alt),
                    K(143, "Lock Screen", Key.L, Mods.Super),
                    K(144, "Emoji Picker", Key.Period, ctrl),
                    K(13, "Properties", Key.I, ctrl),
                    new(3, "Files", ActionKind.Run) { Command = "xdg-open \"$HOME\"" },
                    K(24, "Screenshot to File", Key.Print, Mods.Shift),
                    K(22, "Screenshot to Clipboard", Key.Print, Mods.Ctrl),
                    K(145, "Screenshot Toolbar", Key.Print),
                ]),
            ("Keys", [
                K(23, "Enter", Key.Return),
                K(10, "Escape", Key.Escape),
                K(8, "Backspace", Key.Backspace),
                K(164, "Delete", Key.Delete),
                K(29, "Spacebar", Key.Space),
                K(30, "Tab", Key.Tab),
                K(20, "Page Up", Key.PageUp),
                K(19, "Page Down", Key.PageDown),
                K(150, "Home", Key.Home),
                K(151, "End", Key.End),
                new(38, "Shift Key", ActionKind.Modifier) { Mods = Mods.Shift },
                new(39, "Ctrl Key", ActionKind.Modifier) { Mods = Mods.Ctrl },
                new(40, "Alt Key", ActionKind.Modifier) { Mods = Mods.Alt },
                new(41, win ? "Windows Key" : "Super Key", ActionKind.Modifier) { Mods = Mods.Super },
            ]),
            ("Function Keys", Enumerable.Range(0, 12).Select(i => K(152 + i, $"F{i + 1}", Key.F1 + i)).ToArray()),
        ];
    }
}
