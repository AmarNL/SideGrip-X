using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SideGripX.App;
using SideGripX.App.Platform;

namespace SideGripX.Tests;

/// <summary>Drives the real settings window without a display. Set SGX_SHOTS to a folder to keep screenshots.</summary>
public sealed class AppTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sgxui").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App.App>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private static void Shot(TopLevel w, string name)
    {
        Dispatcher.UIThread.RunJobs();
        if (Environment.GetEnvironmentVariable("SGX_SHOTS") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static T Get<T>(Window w, string name) where T : Control
    {
        w.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return w.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    }

    private static void InApp(Action body)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(AppTests));
        Assert.True(session.Dispatch(() => { body(); return true; }, CancellationToken.None).GetAwaiter().GetResult());
    }

    private (Model, SettingsWindow) Open(NullPlatform? platform = null)
    {
        Actions.Use(Os.Linux);
        platform ??= new NullPlatform { Mouse = new MouseInfo("Evoluent VerticalMouse 4", "USB", 0x197, 0x105) };
        var m = new Model(platform, _dir);
        var w = new SettingsWindow(m);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (m, w);
    }

    [Fact]
    public void EveryPageShows() => InApp(() =>
    {
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Application.Current!.RequestedThemeVariant = theme;
            var (m, w) = Open();
            m.Change(c => c.Features.UnionWith([Feature.tapHold, Feature.gestures, Feature.autoPause, Feature.appButtons, Feature.autoClick]));
            foreach (var tab in Enum.GetValues<Tab>())
            {
                w.ShowTab(tab);
                Assert.True(Get<ToggleButton>(w, "Tab" + tab).IsChecked);
                Shot(w, $"{tab.ToString().ToLowerInvariant()}-{theme.ToString().ToLowerInvariant()}");
            }
            w.Close();
            m.Stop();
        }
    });

    [Fact]
    public void PickingAnActionSavesIt() => InApp(() =>
    {
        var (m, w) = Open();
        var box = w.GetVisualDescendants().OfType<ComboBox>().First(c => Avalonia.Automation.AutomationProperties.GetName(c) == "Button 4");
        var reload = box.Items.OfType<ComboBoxItem>().First(i => i.Tag is 110);
        box.SelectedItem = reload;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(110, m.Config.Buttons.Primary[3].Action);
        Assert.Contains("\"action\": 110", File.ReadAllText(Path.Combine(_dir, "settings.json")));
        // Functions that are off aren't offered, and Secondary Functions isn't offered while holding it.
        Assert.DoesNotContain(box.Items.OfType<ComboBoxItem>(), i => i.Tag is 101);
        var second = w.GetVisualDescendants().OfType<ComboBox>().First(c => Avalonia.Automation.AutomationProperties.GetName(c) == "Secondary Button 1");
        Assert.DoesNotContain(second.Items.OfType<ComboBoxItem>(), i => i.Tag is 25);
        w.Close();
        m.Stop();
    });

    [Fact]
    public void FunctionsSwitchOnAndOff() => InApp(() =>
    {
        var (m, w) = Open();
        w.ShowTab(Tab.Functions);
        var gestures = Get<Border>(w, "Featuregestures").GetVisualDescendants().OfType<ToggleSwitch>().First();
        gestures.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(m.Config.Has(Feature.gestures));
        Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Move left");
        foreach (var f in Enum.GetValues<Feature>()) Get<Border>(w, "Feature" + f);   // every function has its own switch
        Get<Border>(w, "FeatureautoClick").GetVisualDescendants().OfType<ToggleSwitch>().First().IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var wait = Get<Control>(w, "AutoClickDelay").GetVisualDescendants().OfType<ComboBox>().First();
        wait.SelectedIndex = Array.IndexOf(Config.AutoClickDelays, 2.0);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, m.Config.AutoClickDelay);
        var scroll = w.GetVisualDescendants().OfType<ScrollViewer>().First();
        scroll.Offset = new Vector(0, scroll.Extent.Height);
        w.UpdateLayout();
        Shot(w, "functions-lower");
        w.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Turn All Off").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(m.Config.Features);
        w.Close();
        m.Stop();
    });

    [Fact]
    public void PausingAndTheBanner() => InApp(() =>
    {
        var (m, w) = Open(new NullPlatform { Allowed = false });
        Assert.Contains(w.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Allow…");
        w.ShowTab(Tab.General);
        Get<Border>(w, "Enabled").GetVisualDescendants().OfType<ToggleSwitch>().First().IsChecked = false;
        Assert.False(m.Enabled);
        Assert.True(m.Engine.Button(3, true));   // paused: the button works as normal
        Shot(w, "banner");
        w.Close();
        m.Stop();
    });

    [Fact]
    public void ImportExportAndReport() => InApp(() =>
    {
        var (m, w) = Open();
        m.Change(c => c.PointerLevel = 2);
        var saved = m.Export();
        m.RestoreDefaults();
        Assert.Equal(5, m.Config.PointerLevel);
        Assert.True(m.Import(saved));
        Assert.Equal(2, m.Config.PointerLevel);
        Assert.False(m.Import("not settings"));
        Assert.Contains("SideGrip-X", m.Report);
        Assert.Contains("Evoluent VerticalMouse 4", m.Report);
        w.Close();
        m.Stop();
    });

    [Fact]
    public void RecordedKeysUseMacCodes()
    {
        var s = Dialogs.Stroke(Avalonia.Input.Key.C, KeyModifiers.Control | KeyModifiers.Shift)!;
        Assert.Equal(8, s.Code);
        Assert.Equal(MacKeys.Control | MacKeys.Shift, s.Flags);
        Assert.Null(Dialogs.Stroke(Avalonia.Input.Key.LeftCtrl, KeyModifiers.Control));
        Assert.Equal(SideGripX.Core.Key.Return, Dialogs.Translate(Avalonia.Input.Key.Enter));
    }
}
