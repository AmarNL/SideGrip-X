using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SideGripX.Core;

namespace SideGripX.App;

/// <summary>The settings window: the same five pages as SideGrip for Mac.</summary>
public sealed partial class SettingsWindow : Window
{
    private readonly Model _m;
    private readonly Border _banner = new Border { Margin = new Thickness(0, 0, 0, 12) }.With("banner");
    private readonly ContentControl _page = new();
    private readonly Dictionary<Tab, ToggleButton> _tabs = [];
    private int _quiet;
    private readonly List<(int Label, TextBlock Title)> _rowTitles = [];
    private TextBlock? _lastPressed;

    public SettingsWindow(Model model)
    {
        _m = model;
        (Title, Width, Height, CanResize, Icon) = ("SideGrip-X Settings", 860, 620, false, App.Icon);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var segments = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var tab in Enum.GetValues<Tab>())
        {
            var b = new ToggleButton { Content = tab.ToString() }.With("tab").Named("Tab" + tab);
            b.Click += (_, _) => ShowTab(tab);
            _tabs[tab] = b;
            segments.Children.Add(b);
        }
        var bar = new Border { Child = segments, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) }.With("segments");
        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(_banner, Dock.Top);
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.AddRange([_banner, bar, _page]);
        Content = root;

        model.Changed += Refresh;
        model.Pressed += OnPressed;
        Closed += (_, _) => { model.Changed -= Refresh; model.Pressed -= OnPressed; };
        // With "Show in the taskbar" on, closing keeps the app in the taskbar, like an app in the Mac's Dock.
        Closing += (_, e) =>
        {
            if (!_m.Config.Has(Feature.dock) || e.IsProgrammatic) return;
            e.Cancel = true;
            WindowState = WindowState.Minimized;
        };
        ShowTab(model.Tab);
    }

    public void ShowTab(Tab tab)
    {
        _m.Tab = tab;
        foreach (var (t, b) in _tabs) b.IsChecked = t == tab;
        Build();
    }

    /// <summary>Redraws the page after a change, keeping the scroll position.</summary>
    private void Refresh()
    {
        if (_quiet > 0) return;
        Build();
    }

    /// <summary>For changes the page already shows, such as moving a slider.</summary>
    private void Quiet(Action change)
    {
        _quiet++;
        try { change(); } finally { _quiet--; }
    }

    private void Build()
    {
        var offset = (_page.Content as ScrollViewer)?.Offset;
        Banner();
        _rowTitles.Clear();
        _lastPressed = null;
        Control page = _m.Tab switch
        {
            Tab.Buttons => ButtonsPage(),
            Tab.Functions => Scroll(FunctionsPage()),
            Tab.General => Scroll(GeneralPage()),
            Tab.Diagnostics => DiagnosticsPage(),
            _ => AboutPage(),
        };
        _page.Content = page;
        if (offset is { } o && page is ScrollViewer s) Avalonia.Threading.Dispatcher.UIThread.Post(() => s.Offset = o, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private static ScrollViewer Scroll(Control c) => new() { Content = new Border { Child = c, Padding = new Thickness(60, 0, 60, 16) } };

    private void Banner()
    {
        _banner.IsVisible = !_m.Status.Allowed;
        if (!_banner.IsVisible) return;
        var allow = Ui.Button("Allow…", async () =>
        {
            var message = await _m.Platform.AllowAsync();
            _m.Refresh();
            if (message != null) await Dialogs.Tell(this, "SideGrip-X", message);
        }, "primary");
        _banner.Child = Ui.Columns("Auto,*,Auto", Ui.Text("⚠", "warning", 15).Also(t => t.Margin = new Thickness(0, 0, 8, 0)), Ui.Wrapped(_m.Platform.AllowText), allow);
    }

    private void OnPressed()
    {
        foreach (var (label, title) in _rowTitles) Highlight(title, label == _m.LastPressed);
        if (_lastPressed != null) _lastPressed.Text = LastPressedText;
        if (_m.Tab == Tab.Diagnostics) Build();
    }

    private string LastPressedText => _m.LastPressed is { } n ? $"Last pressed: button {n}" : "Press a mouse button to test it";

    private static void Highlight(TextBlock t, bool on)
    {
        t.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        t.Classes.Set("accent", on);
    }

    // --- Buttons ---

    private Control ButtonsPage()
    {
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var reset = Ui.Button("Reset Buttons…", async () =>
        {
            var ok = _m.EditingApp is { } app
                ? await Dialogs.Confirm(this, $"Reset the buttons for {_m.AppName(app)}?", "They will match the buttons for all apps.", "Reset")
                : await Dialogs.Confirm(this, "Reset all buttons to their defaults?", "Speed and wheel settings, and buttons set for individual apps, won't change.", "Reset");
            if (ok) _m.ResetButtons();
        });
        DockPanel.SetDock(reset, Dock.Right);
        top.Children.Add(reset);
        if (_m.Config.Has(Feature.appButtons))
        {
            var apps = _m.Config.Apps.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList();
            var choices = apps.Select(a => ((string?)a, _m.AppName(a))).Prepend(((string?)null, "All apps"));
            var picker = Ui.Choice(choices, _m.EditingApp, app => { _m.EditingApp = app; Build(); }, 200).Named("App");
            AutomationProperties.SetName(picker, "Settings for");
            var add = Ui.Button("Add App…", async () => { if (await Dialogs.ChooseApp(this, _m.Platform) is { } id) _m.AddApp(id); });
            var remove = _m.EditingApp == null ? null : Ui.Button("Remove", () => _m.RemoveApp());
            top.Children.Add(Ui.Line(8, Ui.Text("Settings for"), picker, add, remove));
        }
        else top.Children.Add(new Control());

        var connected = _m.Status.Mouse != null;
        var image = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://SideGrip-X/Assets/mouse.png"))), Width = 300 };
        AutomationProperties.SetName(image, "Mouse with buttons numbered 1 to 6");
        _lastPressed = Ui.Text(LastPressedText, "secondary").Also(t => t.HorizontalAlignment = HorizontalAlignment.Center);
        var left = Ui.Column(10,
            new Border { Child = image }.With("picture"),
            Ui.Line(6, Ui.Text(connected ? "✓" : "✕", connected ? "success" : "secondary"), Ui.Text(connected ? "Evoluent mouse connected" : "No Evoluent mouse connected", connected ? "success" : "secondary"))
                .Also(l => l.HorizontalAlignment = HorizontalAlignment.Center),
            _lastPressed,
            OperatingSystem.IsWindows() && !_m.SeenButton6
                ? Ui.Wrapped("Windows only reports button 6 with Evoluent's own driver. Any other button can be Secondary Functions.", "secondary", 11).Also(t => (t.MaxWidth, t.TextAlignment) = (300, TextAlignment.Center))
                : null);

        var right = new StackPanel { Spacing = 6 };
        var b = _m.Buttons;
        for (var i = 0; i < 6; i++) right.Children.Add(MappingRow($"Button {i + 1}", b.Primary[i], false, i, i + 1));
        right.Children.Add(Ui.Text("Hold the Secondary Functions button and press", "bold").Also(t => t.Margin = new Thickness(0, 10, 0, 2)));
        for (var i = 0; i < 4; i++) right.Children.Add(MappingRow($"Button {i + 1}", b.Secondary[i], true, i, null));

        var body = Ui.Columns("Auto,24,*", left, null, right);
        var page = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        page.Children.AddRange([top, body]);
        return page;
    }

    private Control MappingRow(string title, Mapping mapping, bool secondary, int index, int? label)
    {
        var name = Ui.Text(title).Also(t => t.Width = 65);
        if (label is { } l) { _rowTitles.Add((l, name)); Highlight(name, _m.LastPressed == l); }
        bool IsOff(ActionDef a) => a.Feature is { } f && !_m.Config.Has(f);

        var items = new List<ComboBoxItem>();
        foreach (var (group, actions) in Actions.Groups)
        {
            var offered = actions.Where(a => (!secondary || a.Id != Actions.SecondaryID) && (!IsOff(a) || a.Id == mapping.Action)).ToList();
            if (offered.Count == 0) continue;
            items.Add(new ComboBoxItem { Content = group, IsEnabled = false }.With("header"));
            items.AddRange(offered.Select(a => new ComboBoxItem { Content = IsOff(a) ? $"{a.Name} (off)" : a.Name, Tag = a.Id }));
        }
        var box = new ComboBox { Width = 205, ItemsSource = items, MaxDropDownHeight = 420 };
        box.SelectedItem = items.FirstOrDefault(i => i.Tag is int id && id == mapping.Action);
        AutomationProperties.SetName(box, (secondary ? "Secondary " : "") + title);
        box.SelectionChanged += async (_, _) =>
        {
            if (box.SelectedItem is not ComboBoxItem { Tag: int id } || id == mapping.Action) return;
            // Runs only when the person picks from the menu, never when settings are loaded or reset.
            var m = mapping.Copy();
            (m.Action, m.Text) = (id, null);   // a saved text is never a command
            switch (m.Kind)
            {
                case ActionKind.Macro when m.Macro.Count == 0: m.Macro = await Dialogs.Record(this, []) ?? []; break;
                case ActionKind.Open when m.Path == null: m.Path = await Dialogs.ChooseOpen(this); break;
                case ActionKind.Text: m.Text = await Dialogs.Text(this, "Text to type", "", TextNote, true); break;
                case ActionKind.Shortcut: m.Text = await Dialogs.Text(this, "Command to run", "", CommandNote, false); break;
            }
            _m.SetButton(secondary, index, m);
        };

        Control? extra = mapping.Kind switch
        {
            ActionKind.Macro => Ui.Button(mapping.Macro.Count == 0 ? "Record…" : Ui.Short(string.Join(" ", mapping.Macro.Select(k => k.Label))), async () =>
            {
                if (await Dialogs.Record(this, mapping.Macro) is { } keys) _m.SetButton(secondary, index, mapping.Copy().Also(m => m.Macro = keys));
            }),
            ActionKind.Open => Ui.Button(mapping.Path is { } p ? Ui.Short(Path.GetFileName(p.TrimEnd('/', '\\')) is { Length: > 0 } f ? f : p) : "Choose…", async () =>
            {
                if (await Dialogs.ChooseOpen(this) is { } path) _m.SetButton(secondary, index, mapping.Copy().Also(m => m.Path = path));
            }),
            ActionKind.Text => Ui.Button(mapping.Text is { } t ? Ui.Short(t) : "Write…", async () =>
            {
                if (await Dialogs.Text(this, "Text to type", mapping.Text ?? "", TextNote, true) is { } text) _m.SetButton(secondary, index, mapping.Copy().Also(m => m.Text = text));
            }),
            ActionKind.Shortcut => Ui.Button(mapping.Text is { } c ? Ui.Short(c) : "Command…", async () =>
            {
                if (await Dialogs.Text(this, "Command to run", mapping.Text ?? "", CommandNote, false) is { } command) _m.SetButton(secondary, index, mapping.Copy().Also(m => m.Text = command));
            }),
            _ => null,
        };
        if (extra is Button eb) ToolTip.SetTip(eb, mapping.Kind == ActionKind.Macro ? string.Join(" ", mapping.Macro.Select(k => k.Label)) : mapping.Path ?? mapping.Text);

        Control? hold = null;
        if (_m.Config.Has(Feature.tapHold) && mapping.CanHold)
        {
            var simple = Actions.All.Where(a => a.IsSimple).Select(a => ((int?)a.Id, a.Name)).Prepend(((int?)null, "Same as tap"));
            hold = Ui.Line(6, Ui.Text("Hold", "secondary"), Ui.Choice(simple, mapping.Hold, h => _m.SetButton(secondary, index, mapping.Copy().Also(m => m.Hold = h)), 140));
        }
        return Ui.Line(8, name, box, extra, hold);
    }

    private static string TextNote => "This is saved on this computer without protection, so don't use it for passwords.";
    private static string CommandNote => OperatingSystem.IsWindows()
        ? "Runs as if typed after cmd /c, for example: notepad, or a script's full path."
        : "Runs with /bin/sh, for example: gnome-calculator, or a script's full path.";

    // --- Functions ---

    private static (string Title, string Detail) Describe(Feature f) => f switch
    {
        Feature.tapHold => ("Tap or hold", "Give a button a second action for when you hold it."),
        Feature.dragLock => ("Drag lock", "Click once to start dragging, and again to let go."),
        Feature.gestures => ("Gestures", "Hold a button and move the mouse."),
        Feature.holdScroll => ("Hold to scroll", "Hold a button and move the mouse to scroll."),
        Feature.slowPointer => ("Slow pointer", "Hold a button to move the pointer slowly."),
        Feature.shortcuts => ("Run commands", "Run a program or script with a button."),
        Feature.savedText => ("Type saved text", "Type something you use often, such as your address."),
        Feature.appButtons => ("Different buttons for each app", "For example, different buttons in your browser and your file manager."),
        Feature.smoothScroll => ("Smooth scrolling", "The wheel glides instead of jumping."),
        Feature.reverseScroll => ("Reverse scroll direction", "For this mouse only."),
        Feature.ignoreBounces => ("Ignore accidental repeat clicks", "For when single clicks sometimes count as double clicks."),
        Feature.autoPause => ("Pause in chosen apps", "The mouse works normally there, for example in games."),
        Feature.smartScroll => ("Smart scrolling", "The wheel moves further when you roll it quickly."),
        Feature.autoClick => ("Auto click", "Clicks for you when the pointer stops moving."),
        Feature.clickLock => ("Click lock", "Hold the left button for a second to keep it held, then click again to let go. For dragging without holding."),
        Feature.dock => ("Show in the taskbar", OperatingSystem.IsWindows() ? "As well as in the notification area." : "As well as in the system tray."),
        _ => (f.ToString(), ""),
    };

    private Control Toggle(Feature f)
    {
        var (title, detail) = Describe(f);
        return Ui.Toggle(title, detail, _m.Config.Has(f), on => _m.SetFeature(f, on)).Named("Feature" + f);
    }

    private Control FunctionsPage()
    {
        var c = _m.Config;
        var buttons = new List<Control?> { Toggle(Feature.tapHold), Toggle(Feature.dragLock), Toggle(Feature.holdScroll), Toggle(Feature.slowPointer),
            Toggle(Feature.shortcuts), Toggle(Feature.savedText), Toggle(Feature.appButtons), Toggle(Feature.gestures) };
        if (c.Has(Feature.gestures))
        {
            var simple = Actions.All.Where(a => a.IsSimple).Select(a => (a.Id, a.Name)).ToList();
            string[] names = ["Left", "Right", "Up", "Down"];
            for (var i = 0; i < 4; i++)
            {
                var n = i;
                buttons.Add(Ui.Row($"Move {names[i].ToLowerInvariant()}", null, Ui.Choice(simple, c.Gestures[i], id => Quiet(() => _m.Change(x => x.Gestures[n] = id)))));
            }
        }
        var clicking = new List<Control?> { Toggle(Feature.clickLock), Toggle(Feature.autoClick) };
        if (c.Has(Feature.autoClick))
            clicking.Add(Ui.Row("Wait before clicking", null, Ui.Choice(Config.AutoClickDelays.Select(d => (d, d == 1 ? "1 second" : $"{d:0.#} seconds")), c.AutoClickDelay,
                d => Quiet(() => _m.Change(x => x.AutoClickDelay = d)))).Named("AutoClickDelay"));
        var other = new List<Control?> { Toggle(Feature.ignoreBounces), Toggle(Feature.dock), Toggle(Feature.autoPause) };
        if (c.Has(Feature.autoPause))
        {
            foreach (var id in c.PausedApps) other.Add(Ui.Row(_m.AppName(id), null, Ui.Button("Remove", () => _m.Change(x => x.PausedApps.Remove(id)))));
            other.Add(Ui.Row("", null, Ui.Button("Add App…", async () =>
            {
                if (await Dialogs.ChooseApp(this, _m.Platform) is { } id && !_m.Config.PausedApps.Contains(id, StringComparer.OrdinalIgnoreCase)) _m.Change(x => x.PausedApps.Add(id));
            })).Also(r => ((Grid)r.Child!).Children[1].HorizontalAlignment = HorizontalAlignment.Left));
        }
        return Ui.Column(4,
            Ui.Section(null, [Ui.Row("Everything here is off until you turn it on.", null, Ui.Button("Turn All Off", () => _m.TurnAllOff()))]),
            Ui.Section("Buttons", buttons, "After turning one on, choose it for a button on the Buttons page."),
            Ui.Section("Clicking", clicking),
            Ui.Section("Wheel", [Toggle(Feature.smoothScroll), Toggle(Feature.smartScroll), Toggle(Feature.reverseScroll),
                Ui.Row("While holding the Secondary Functions button", null, Ui.Choice(WheelModes.All.Select(w => (w.Mode, w.Text)), c.HeldWheel, w => Quiet(() => _m.Change(x => x.HeldWheel = w))))]),
            Ui.Section("Other", other));
    }

    // --- General ---

    private Control GeneralPage()
    {
        var c = _m.Config;
        Control Speed(string title, int level, Action<Config, int> set)
        {
            var slider = new Slider { Minimum = 0, Maximum = Config.Levels.Length - 1, Value = level, TickFrequency = 1, IsSnapToTickEnabled = true, TickPlacement = TickPlacement.BottomRight, Width = 300 };
            AutomationProperties.SetName(slider, title);
            slider.ValueChanged += (_, e) => Quiet(() => _m.Change(x => set(x, (int)Math.Round(e.NewValue))));
            return Ui.Row(title, null, Ui.Text("Slow", "secondary", 11), slider, Ui.Text("Fast", "secondary", 11));
        }
        return Ui.Column(4,
            Ui.Section(null, [
                Ui.Toggle("Open at login", null, _m.OpenAtLogin, on => _m.OpenAtLogin = on).Named("Login"),
                Ui.Toggle("Change what the buttons do", null, _m.Enabled, on => _m.Enabled = on).Named("Enabled"),
            ]),
            Ui.Section("Speed (this mouse only)", [
                Speed("Pointer speed", c.PointerLevel, (x, v) => x.PointerLevel = v),
                Speed("Wheel speed", c.ScrollLevel, (x, v) => x.ScrollLevel = v),
            ]),
            Ui.Section("Settings", [
                Ui.Row("Save a copy or move to another computer", "Works with SideGrip for Mac too.", Ui.Button("Export…", Export), Ui.Button("Import…", Import)),
                Ui.Row("Start again", null, Ui.Button("Restore Defaults…", async () =>
                {
                    if (await Dialogs.Confirm(this, "Restore the default settings?", "This also removes the buttons you set for individual apps.", "Restore")) _m.RestoreDefaults();
                })),
            ]));
    }

    private async Task Export()
    {
        if (await Dialogs.SaveFile(this, "Export Settings", "SideGrip Settings.json") is not { } path) return;
        try { await File.WriteAllTextAsync(path, _m.Export()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Dialogs.Tell(this, "The settings weren't saved.", e.Message); }
    }

    private async Task Import()
    {
        if (await Dialogs.OpenFile(this, "Import Settings", true) is not { } path) return;
        string text;
        try { text = await File.ReadAllTextAsync(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { text = ""; }
        if (!_m.Import(text)) await Dialogs.Tell(this, "That file isn't a SideGrip settings file.", "Choose a file made with Export… in SideGrip or SideGrip-X.");
    }

    // --- Diagnostics ---

    private Control DiagnosticsPage()
    {
        var s = _m.Status;
        var rows = new StackPanel { Spacing = 8 };
        rows.Children.Add(Ui.Check(s.Mouse != null, "Mouse", s.Mouse is { } m ? $"{m.Product}, {m.Connection}, firmware {m.Version}" : "Not connected. Check the cable or receiver."));
        rows.Children.Add(OperatingSystem.IsLinux()
            ? Ui.Check(s.Allowed, "Access", s.Allowed ? "Allowed" : "Not allowed. Click Allow… above.")
            : Ui.Check(s.Allowed, "Access", "No permission needed"));
        rows.Children.Add(Ui.Check(s.Receiving, "Mouse events", s.Receiving ? "Being received" : !_m.Enabled ? "Paused" : s.Mouse == null ? "Waiting for the mouse" : "Not being received"));
        rows.Children.Add(Ui.Check(s.CanIdentify, "Tell mice apart", _m.Platform.CanIdentifyText));
        rows.Children.Add(Ui.Check(s.Timeouts == 0, "Response", s.Timeouts == 0 ? "No delays" : $"Windows stopped waiting for the app {s.Timeouts} times, and it was set up again"));
        rows.Children.Add(Ui.Check(_m.Bounces == 0, "Switches", _m.Bounces == 0 ? "No accidental repeats seen" : $"{_m.Bounces} accidental repeats. A switch may be wearing out."));
        if (!s.SeesFrontApp)
            rows.Children.Add(Ui.Check(false, "App in front", "Can't be seen on this desktop, so buttons for each app and pausing in chosen apps don't work.", info: true));
        if (OperatingSystem.IsWindows())
            rows.Children.Add(Ui.Check(_m.SeenButton6, "Button 6", _m.SeenButton6 ? "Reported by Windows" : "Not reported yet. Windows needs Evoluent's driver for it.", info: true));
        rows.Children.Add(Ui.Text($"Speed in use: pointer {s.Pointer:0.##}, wheel {s.Scroll:0.##}", "secondary"));

        var log = new StackPanel { Spacing = 3 };
        if (_m.Log.Count == 0) log.Children.Add(Ui.Text("Press the mouse buttons to see them here.", "secondary"));
        foreach (var line in _m.Log) log.Children.Add(new TextBlock { Text = line, FontFamily = Ui.Mono, FontSize = 12 });
        var logBox = new Border { Child = new ScrollViewer { Content = log } }.With("log");

        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var buttons = Ui.Line(8, Ui.Button("Clear", () => _m.ClearLog()), Ui.Button("Copy Report", async () =>
        {
            if (Clipboard is { } clip) await clip.SetTextAsync(_m.Report);
        }));
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.AddRange([buttons, Ui.Text("Nothing here is saved or sent.", "secondary")]);

        var page = new DockPanel();
        var heading = Ui.Text("Button presses", "bold").Also(t => t.Margin = new Thickness(0, 12, 0, 6));
        DockPanel.SetDock(rows, Dock.Top);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        page.Children.AddRange([rows, heading, footer, logBox]);
        return page;
    }

    // --- About ---

    private static Control AboutPage()
    {
        var icon = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://SideGrip-X/Assets/app.png"))), Width = 128, Height = 128 };
        var left = Ui.Column(8, icon, Ui.Text("SideGrip-X", "title", 26), Ui.Text($"Version {Model.Version}", "secondary"), Ui.Text("Updated by Amar Rassam"));
        foreach (var c in left.Children) c.HorizontalAlignment = HorizontalAlignment.Center;
        var right = Ui.Column(12,
            Ui.Wrapped("A good mouse needs a good app", "title", 20),
            Ui.Wrapped("There was nothing wrong with my mouse. The problem was its app. It was made in 2018 for Intel Macs, and my Mac can't run its driver."),
            Ui.Wrapped("A good mouse shouldn't end up in a drawer because of old software. So the app was rebuilt from scratch, with all six buttons and new functions the old one never had."),
            Ui.Wrapped("SideGrip-X is the same app for Windows and Linux. Settings files move freely between them and the Mac."),
            Ui.Wrapped("The mouse was always good. Now its app is too."),
            Ui.Wrapped("Amar Rassam").Also(t => t.FontStyle = FontStyle.Italic),
            Ui.Wrapped("Works with Evoluent VerticalMouse models that have six buttons. Based on how Evoluent's version 1.4.1 worked. Not made or supported by Evoluent.", "secondary", 12)
                .Also(t => t.Margin = new Thickness(0, 10, 0, 0)));
        right.Width = 420;
        var both = Ui.Line(36, left, right);
        (both.HorizontalAlignment, both.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return both;
    }
}
