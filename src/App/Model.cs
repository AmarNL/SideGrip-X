using System.Reflection;
using Avalonia.Threading;
using SideGripX.App.Platform;
using SideGripX.Core;

namespace SideGripX.App;

public enum Tab { Buttons, Functions, General, Diagnostics, About }

public sealed record Status(bool Allowed, bool Receiving, bool CanIdentify, int Timeouts, MouseInfo? Mouse, double Pointer, double Scroll, bool SeesFrontApp);

/// <summary>The app's state. Everything happens on the UI thread except the engine, which runs on the mouse thread.</summary>
public sealed class Model
{
    public static readonly string Version = typeof(Model).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

    public IPlatform Platform { get; }
    public Engine Engine { get; }
    private readonly string _file;
    private readonly DispatcherTimer _timer, _front;

    public Config Config { get; private set; }
    public Tab Tab { get; set; } = Tab.Buttons;
    public string? EditingApp { get; set; }   // null means every app
    public Status Status { get; private set; }
    public int? LastPressed { get; private set; }
    public List<string> Log { get; } = [];
    public SortedDictionary<int, int> Counts { get; } = [];
    public int Bounces { get; private set; }
    public bool SeenButton6 { get; private set; }

    /// <summary>Settings or status changed: pages redraw.</summary>
    public event Action? Changed;
    /// <summary>A button was pressed: pages that show presses update.</summary>
    public event Action? Pressed;

    public Model(IPlatform platform, string? folder = null)
    {
        Platform = platform;
        folder ??= OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SideGrip-X")
            : Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "sidegrip-x");
        _file = Path.Combine(folder, "settings.json");
        Config = (File.Exists(_file) ? Config.Load(File.ReadAllText(_file)) : null) ?? Config.Defaults;
        Engine = new Engine(Config.Copy(), platform as IOutput ?? throw new ArgumentException("The platform must also send input.", nameof(platform)));
        Engine.Pressed += p => Dispatcher.UIThread.Post(() => Record(p));
        Engine.NextSpeed += () => Dispatcher.UIThread.Post(() => Change(c => c.PointerLevel = Config.NextSpeed(c.PointerLevel)));
        Status = new Status(false, false, false, 0, null, 1, 1, true);
        Refresh();
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Refresh());
        _timer.Start();
        _front = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) => Engine.App = Platform.FrontApp());
        _front.Start();
    }

    /// <summary>Notices a newly plugged-in mouse and newly given access.</summary>
    public void Refresh()
    {
        var allowed = Platform.Allowed;
        if (allowed) Platform.Start(Engine);
        var now = new Status(allowed, Platform.Receiving, Platform.CanIdentify, Platform.Timeouts, Platform.Mouse,
            Engine.PointerFactor, Engine.WheelFactor, !OperatingSystem.IsLinux() || SideGripX.App.Platform.Linux.LinuxPlatform.CanSeeFrontApp);
        if (now == Status) return;
        Status = now;
        Changed?.Invoke();
    }

    // --- Settings ---

    /// <summary>Changes a copy of the settings, so the engine never sees one half-changed.</summary>
    public void Change(Action<Config> edit)
    {
        var c = Config.Copy();
        edit(c);
        if (c.Equals(Config)) return;
        var dock = c.Has(Feature.dock) != Config.Has(Feature.dock);
        Config = c;
        Engine.Config = c.Copy();
        Save();
        Changed?.Invoke();
        if (dock) DockChanged?.Invoke();
    }

    public event Action? DockChanged;

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + ".new";
            File.WriteAllText(temp, Config.Save(pretty: true));
            File.Move(temp, _file, overwrite: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public bool Enabled
    {
        get => Engine.Enabled;
        set { Engine.Enabled = value; Refresh(); Changed?.Invoke(); }
    }

    public bool OpenAtLogin
    {
        get { try { return Platform.OpenAtLogin; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }
        set { try { Platform.OpenAtLogin = value; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } Changed?.Invoke(); }
    }

    // --- Buttons for one app ---

    public Buttons Buttons => EditingApp != null && Config.Apps.TryGetValue(EditingApp, out var b) ? b : Config.Buttons;

    public void SetButton(bool secondary, int index, Mapping m) => Change(c =>
    {
        var b = EditingApp != null && c.Apps.TryGetValue(EditingApp, out var app) ? app : c.Buttons;
        (secondary ? b.Secondary : b.Primary)[index] = m;
    });

    public string AppName(string id) => Platform.AppName(id);

    public void AddApp(string id)
    {
        Change(c => { if (!c.Apps.ContainsKey(id)) c.Apps[id] = c.Buttons.Copy(); });
        EditingApp = Config.Apps.Keys.FirstOrDefault(k => k.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? id;
        Changed?.Invoke();
    }

    public void RemoveApp()
    {
        if (EditingApp is not { } app) return;
        EditingApp = null;
        Change(c => c.Apps.Remove(app));
    }

    /// <summary>Resets only the buttons being shown. Speed, wheel and other apps keep their settings.</summary>
    public void ResetButtons() => Change(c =>
    {
        if (EditingApp != null) c.Apps[EditingApp] = c.Buttons.Copy();
        else c.Buttons = Config.Defaults.Buttons;
    });

    // --- Functions ---

    public void SetFeature(Feature f, bool on)
    {
        if (f == Feature.appButtons && !on) EditingApp = null;
        Change(c => { if (on) c.Features.Add(f); else c.Features.Remove(f); });
    }

    public void TurnAllOff()
    {
        EditingApp = null;
        Change(c => { c.Features.Clear(); c.HeldWheel = WheelMode.Normal; });
    }

    // --- Settings files ---

    public string Export() => Config.Save(pretty: true);

    public bool Import(string json)
    {
        if (Config.Load(json) is not { } loaded) return false;
        EditingApp = null;
        Change(c =>
        {
            c.Buttons = loaded.Buttons; c.Apps = loaded.Apps; c.PointerLevel = loaded.PointerLevel; c.ScrollLevel = loaded.ScrollLevel;
            c.HeldWheel = loaded.HeldWheel; c.Features = loaded.Features; c.Gestures = loaded.Gestures; c.PausedApps = loaded.PausedApps; c.AutoClickDelay = loaded.AutoClickDelay;
        });
        return true;
    }

    public void RestoreDefaults()
    {
        EditingApp = null;
        Import(Config.Defaults.Save());
    }

    // --- Diagnostics ---

    public static string ButtonName(int number) => ButtonProcessor.Label(number) is { } l ? $"Button {l}" : $"Extra button (number {number})";

    private void Record(Press p)
    {
        LastPressed = ButtonProcessor.Label(p.Number);
        if (p.Number == 5) SeenButton6 = true;
        Counts[p.Number] = Counts.GetValueOrDefault(p.Number) + 1;
        if (p.Bounce) Bounces++;
        Log.Insert(0, $"{DateTime.Now:HH:mm:ss}  {ButtonName(p.Number)}: {p.Action}{(p.Bounce ? "  (accidental repeat)" : "")}");
        if (Log.Count > 100) Log.RemoveAt(Log.Count - 1);
        Pressed?.Invoke();
    }

    public void ClearLog()
    {
        Log.Clear(); Counts.Clear(); Bounces = 0;
        Pressed?.Invoke();
    }

    public string Report
    {
        get
        {
            var s = Status;
            static string Yes(bool b) => b ? "yes" : "NO";
            var lines = new List<string>
            {
                $"SideGrip-X {Version}",
                Platform.SystemText,
                $"Access allowed: {Yes(s.Allowed)}",
                $"Receiving mouse events: {Yes(s.Receiving)}",
                $"Can tell mice apart: {Yes(s.CanIdentify)}",
                $"Times the system stopped waiting for the app: {s.Timeouts}",
                s.Mouse is { } m ? $"Mouse: {m.Product}, {m.Connection}, model {m.ProductId}, firmware {m.Version}" : "Mouse: not connected",
                $"Pointer speed {s.Pointer:0.##}, wheel speed {s.Scroll:0.##}",
                $"Accidental repeats: {Bounces}",
                $"Functions on: {(Config.Features.Count == 0 ? "none" : string.Join(", ", Config.Features.Select(f => f.ToString()).Order(StringComparer.Ordinal)))}",
            };
            lines.AddRange(Counts.Select(c => $"{ButtonName(c.Key)}: {c.Value} presses"));
            return string.Join("\n", lines.Append("").Concat(Log));
        }
    }

    public void Stop()
    {
        _timer.Stop();
        _front.Stop();
        Engine.Enabled = false;
        Platform.Dispose();
    }

    public void Notify() => Changed?.Invoke();
}
