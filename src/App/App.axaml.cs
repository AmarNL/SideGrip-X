using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SideGripX.App.Platform;
using SideGripX.Core;

namespace SideGripX.App;

/// <summary>Lives in the notification area, like SideGrip lives in the Mac's menu bar.</summary>
public sealed class App : Application
{
    public static WindowIcon Icon => new(AssetLoader.Open(new Uri("avares://SideGrip-X/Assets/app.png")));
    public static Model? Model { get; private set; }
    private static SettingsWindow? _window;
    private NativeMenuItem? _pause;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Actions.Use(Core.Platform.Current);
        // Tests make their own model and windows.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var model = Model = new Model(NullPlatform.ForThisSystem());
            desktop.ShutdownRequested += (_, _) => model.Stop();
            MakeTray(model, desktop);
            _ = Program.ListenAsync(() => Dispatcher.UIThread.Post(() => Show(null)));
            // Stay quiet when opened at login with everything already set up.
            var background = desktop.Args?.Contains("--background") == true;
            if (!background || !model.Status.Allowed || !model.OpenAtLogin) Show(null);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void MakeTray(Model model, IClassicDesktopStyleApplicationLifetime desktop)
    {
        var menu = new NativeMenu();
        void Add(string title, Action run) { var i = new NativeMenuItem(title); i.Click += (_, _) => run(); menu.Items.Add(i); }
        Add("Settings…", () => Show(Tab.Buttons));
        Add("Diagnostics…", () => Show(Tab.Diagnostics));
        Add("About SideGrip-X", () => Show(Tab.About));
        menu.Items.Add(new NativeMenuItemSeparator());
        _pause = new NativeMenuItem("Pause");
        _pause.Click += (_, _) => model.Enabled = !model.Enabled;
        menu.Items.Add(_pause);
        Add("Quit", () => desktop.Shutdown());
        model.Changed += () => _pause.Header = model.Enabled ? "Pause" : "Resume";
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://SideGrip-X/Assets/tray.png"))),
            ToolTipText = "SideGrip-X",
            Menu = menu,
            IsVisible = true,
        };
        tray.Clicked += (_, _) => Show(null);
        TrayIcon.SetIcons(this, [tray]);
    }

    /// <summary>Opens the settings window, on a page if given.</summary>
    public static void Show(Tab? tab)
    {
        if (Model is not { } model) return;
        if (tab is { } t) model.Tab = t;
        if (_window == null)
        {
            _window = new SettingsWindow(model);
            _window.Closed += (_, _) => _window = null;
            _window.Show();
        }
        else
        {
            _window.ShowTab(model.Tab);
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Show();
        }
        _window.Activate();
    }
}
