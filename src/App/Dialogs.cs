using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SideGripX.App.Platform;
using SideGripX.Core;
using AKey = Avalonia.Input.Key;
using Key = SideGripX.Core.Key;

namespace SideGripX.App;

/// <summary>A small window with a title, a body and buttons on the bottom right.</summary>
public sealed class Dialog : Window
{
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _error = Ui.Wrapped("", "danger", 12);
    public StackPanel Body { get; } = new() { Spacing = 9 };

    public Dialog(string title, double width = 400)
    {
        (Title, Width, SizeToContent, CanResize, ShowInTaskbar) = (title, width, SizeToContent.Height, false, false);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Icon = App.Icon;
        _error.IsVisible = false;
        Content = new StackPanel { Margin = new Thickness(20), Spacing = 12, Children = { Ui.Wrapped(title, "bold", 15), Body, _error, _buttons } };
    }

    protected override Type StyleKeyOverride => typeof(Window);

    public void Fail(string message) => (_error.Text, _error.IsVisible) = (message, true);

    /// <summary>The blue or red button answers Return, and Cancel answers Escape.</summary>
    public Button AddButton(string text, string style, Action run)
    {
        var b = Ui.Button(text, run, style);
        (b.IsDefault, b.IsCancel) = (style != "capsule", text is "Cancel" or "OK");
        _buttons.Children.Add(b);
        return b;
    }

    public void AddSpacer() => _buttons.Children.Add(new Control { Width = 1 });
}

/// <summary>Small dialogs built in code. Each returns null or false when cancelled.</summary>
public static class Dialogs
{
    public static readonly FilePickerFileType Json = new("SideGrip settings") { Patterns = ["*.json"], MimeTypes = ["application/json"] };

    public static async Task Tell(Window owner, string title, string message)
    {
        var d = new Dialog(title);
        d.Body.Children.Add(Ui.Wrapped(message, "secondary"));
        d.AddButton("OK", "primary", () => d.Close());
        await d.ShowDialog(owner);
    }

    public static async Task<bool> Confirm(Window owner, string title, string message, string action)
    {
        var d = new Dialog(title);
        d.Body.Children.Add(Ui.Wrapped(message, "secondary"));
        d.AddButton("Cancel", "capsule", () => d.Close(false));
        d.AddButton(action, "primary", () => d.Close(true));
        return await d.ShowDialog<bool?>(owner) == true;
    }

    /// <summary>Records keys pressed one after another, such as Ctrl+C then Ctrl+V.</summary>
    public static async Task<List<KeyStroke>?> Record(Window owner, List<KeyStroke> start)
    {
        var keys = new List<KeyStroke>(start);
        var d = new Dialog("Press the keys to record", 380);
        var shown = Ui.Wrapped("", "", 14);
        (shown.TextAlignment, shown.HorizontalAlignment) = (TextAlignment.Center, HorizontalAlignment.Center);
        void Show() => shown.Text = keys.Count == 0 ? "Waiting…" : string.Join("  ", keys.Select(k => k.Label));
        Show();
        d.Body.Children.Add(new Border { Height = 60, Child = shown, Padding = new Thickness(8) }.With("log"));
        var clear = d.AddButton("Clear", "capsule", () => { keys.Clear(); Show(); });
        var cancel = d.AddButton("Cancel", "capsule", () => d.Close(null));
        var save = d.AddButton("Save", "primary", () => d.Close(keys));
        // Every key is recorded, Return and Escape too, so the buttons are for the mouse only.
        foreach (var b in new[] { clear, cancel, save }) (b.Focusable, b.IsDefault, b.IsCancel) = (false, false, false);
        d.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            e.Handled = true;
            if (Stroke(e.Key, e.KeyModifiers) is { } s) { keys.Add(s); Show(); }
        }, RoutingStrategies.Tunnel);
        return await d.ShowDialog<List<KeyStroke>?>(owner);
    }

    /// <summary>A key and its modifiers, saved with Mac key codes so the recording works on every system.</summary>
    public static KeyStroke? Stroke(AKey key, KeyModifiers mods)
    {
        var k = Translate(key);
        if (k == Key.None || MacKeys.CodeFor(k) is not { } code) return null;
        var m = (mods.HasFlag(KeyModifiers.Shift) ? Mods.Shift : 0) | (mods.HasFlag(KeyModifiers.Control) ? Mods.Ctrl : 0)
            | (mods.HasFlag(KeyModifiers.Alt) ? Mods.Alt : 0) | (mods.HasFlag(KeyModifiers.Meta) ? Mods.Super : 0);
        return new KeyStroke(code, MacKeys.FlagsFor(m), MacKeys.Label(k, m, Core.Platform.Current));
    }

    public static Key Translate(AKey key) => key switch
    {
        >= AKey.A and <= AKey.Z => Key.A + (key - AKey.A),
        >= AKey.D0 and <= AKey.D9 => Key.D0 + (key - AKey.D0),
        >= AKey.NumPad0 and <= AKey.NumPad9 => Key.D0 + (key - AKey.NumPad0),
        >= AKey.F1 and <= AKey.F12 => Key.F1 + (key - AKey.F1),
        AKey.Left => Key.Left, AKey.Right => Key.Right, AKey.Up => Key.Up, AKey.Down => Key.Down,
        AKey.Enter => Key.Return, AKey.Escape => Key.Escape, AKey.Back => Key.Backspace, AKey.Delete => Key.Delete,
        AKey.Tab => Key.Tab, AKey.Space => Key.Space, AKey.PageUp => Key.PageUp, AKey.PageDown => Key.PageDown,
        AKey.Home => Key.Home, AKey.End => Key.End, AKey.Insert => Key.Insert,
        AKey.OemMinus or AKey.Subtract => Key.Minus, AKey.OemPlus or AKey.Add => Key.Equal,
        AKey.OemOpenBrackets => Key.BracketLeft, AKey.OemCloseBrackets => Key.BracketRight,
        AKey.OemPipe or AKey.OemBackslash => Key.Backslash, AKey.OemSemicolon => Key.Semicolon, AKey.OemQuotes => Key.Quote,
        AKey.OemComma => Key.Comma, AKey.OemPeriod or AKey.Decimal => Key.Period, AKey.OemQuestion or AKey.Divide => Key.Slash,
        AKey.OemTilde => Key.Grave, AKey.PrintScreen => Key.Print,
        _ => Key.None,
    };

    public static async Task<string?> Text(Window owner, string title, string value, string note, bool multiline)
    {
        var d = new Dialog(title, 420);
        var box = new TextBox { Text = value, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = multiline ? 100 : double.NaN };
        d.Body.Children.AddRange([box, Ui.Wrapped(note, "secondary", 12)]);
        d.AddButton("Cancel", "capsule", () => d.Close(null));
        var save = d.AddButton("Save", "primary", () => d.Close(box.Text ?? ""));
        if (multiline) save.IsDefault = false;   // Return starts a new line
        d.Opened += (_, _) => { box.Focus(); box.CaretIndex = box.Text?.Length ?? 0; };
        return await d.ShowDialog<string?>(owner);
    }

    /// <summary>Picks a running app, or takes a typed program name.</summary>
    public static async Task<string?> ChooseApp(Window owner, IPlatform platform)
    {
        var d = new Dialog("Add an app", 420);
        var apps = platform.RunningApps();
        var list = new ListBox { Height = 220, ItemsSource = apps.Select(a => a.Name == a.Id ? a.Name : $"{a.Name}  ({a.Id})").ToList() }.With("blue");
        var typed = new TextBox { PlaceholderText = OperatingSystem.IsWindows() ? "Program name, such as chrome" : "Window class, such as firefox" };
        d.Body.Children.AddRange([
            Ui.Wrapped(apps.Count > 0 ? "Open apps:" : "No open apps were found. Type the app's name below.", "secondary", 12),
            list,
            Ui.Wrapped("Or type its name:", "secondary", 12),
            typed,
        ]);
        list.IsVisible = apps.Count > 0;
        list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) typed.Text = apps[list.SelectedIndex].Id; };
        list.DoubleTapped += (_, _) => { if (list.SelectedIndex >= 0) d.Close(apps[list.SelectedIndex].Id); };
        d.AddButton("Cancel", "capsule", () => d.Close(null));
        d.AddButton("Add", "primary", () =>
        {
            var name = typed.Text?.Trim();
            if (string.IsNullOrEmpty(name)) d.Fail("Choose or type an app.");
            else d.Close(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name);
        });
        return await d.ShowDialog<string?>(owner);
    }

    // --- Files ---

    public static async Task<string?> OpenFile(Window owner, string title, bool json)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = json ? [Json, FilePickerFileTypes.All] : null });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task<string?> OpenFolder(Window owner, string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task<string?> SaveFile(Window owner, string title, string name)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = title, SuggestedFileName = name, DefaultExtension = "json", FileTypeChoices = [Json] });
        return file?.TryGetLocalPath();
    }

    /// <summary>An app, a file or a folder to open with a button.</summary>
    public static async Task<string?> ChooseOpen(Window owner)
    {
        var d = new Dialog("Open with a button");
        d.Body.Children.Add(Ui.Wrapped("Choose a program or file, or a folder.", "secondary"));
        d.AddButton("Cancel", "capsule", () => d.Close(null));
        d.AddButton("Folder…", "capsule", async () => { if (await OpenFolder(owner, "Choose a folder") is { } f) d.Close(f); });
        d.AddButton("App or File…", "primary", async () => { if (await OpenFile(owner, "Choose an app or file", false) is { } f) d.Close(f); });
        return await d.ShowDialog<string?>(owner);
    }
}
