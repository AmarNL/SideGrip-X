namespace SideGripX.Tests;

/// <summary>Records what the engine asks the system to do.</summary>
internal sealed class FakeOutput : IOutput
{
    public readonly List<string> Log = [];
    public void Button(int button, bool down) { lock (Log) Log.Add($"button {button} {(down ? "down" : "up")}"); }
    public void Key(Key key, bool down) { lock (Log) Log.Add($"{key} {(down ? "down" : "up")}"); }
    public void Wheel(int vertical, int horizontal) { lock (Log) Log.Add($"wheel {vertical},{horizontal}"); }
    public void Open(string path) => Log.Add($"open {path}");
    public void RunCommand(string command) => Log.Add($"run {command}");
    public void TypeText(string text) => Log.Add($"type {text}");
    public string Take() { lock (Log) { var s = string.Join(", ", Log); Log.Clear(); return s; } }
}

public class EngineTests
{
    private readonly FakeOutput _out = new();
    private double _now;
    private readonly List<Action> _timers = [];

    public EngineTests() => Actions.Use(Os.Linux);

    private Engine Make(Config c) => new(c, _out, () => _now += 0.1, (_, run) => _timers.Add(run));

    [Fact]
    public void DefaultsTypeKeysAndPassClicks()
    {
        var e = Make(Config.Defaults);
        Assert.True(e.Button(0, true));
        Assert.True(e.Button(0, false));
        Assert.False(e.Button(3, true));     // button 5 is Back
        Assert.False(e.Button(3, false));
        Assert.Equal("BrowserBack down, BrowserBack up", _out.Take());
        Assert.False(e.Button(2, true));     // button 2 double-clicks
        Assert.False(e.Button(2, false));
        Assert.Equal("button 0 down, button 0 up, button 0 down, button 0 up", _out.Take());
    }

    [Fact]
    public void KeysWithModifiersAndRewrites()
    {
        var c = Config.Defaults;
        c.Buttons.Primary[3] = new(112);    // button 4: Reopen Closed Tab, Ctrl+Shift+T
        c.Buttons.Primary[1] = new(15);     // button 2: Left Click + Ctrl
        c.Buttons.Primary[4] = new(39);     // button 5: Ctrl key
        var e = Make(c);
        e.Button(4, true); e.Button(4, false);
        Assert.Equal("Ctrl down, Shift down, T down, T up, Shift up, Ctrl up", _out.Take());
        e.Button(2, true); e.Button(2, false);
        Assert.Equal("Ctrl down, button 0 down, button 0 up, Ctrl up", _out.Take());
        e.Button(3, true);
        e.Button(4, true); e.Button(4, false);   // Ctrl is already held, so it isn't pressed again
        e.Button(3, false);
        Assert.Equal("Ctrl down, Shift down, T down, T up, Shift up, Ctrl up", _out.Take());
    }

    [Fact]
    public void MacroOpenTextAndCommands()
    {
        var c = Config.Defaults;
        c.Features = [Feature.savedText, Feature.shortcuts];
        c.Buttons.Primary[3] = new(14) { Macro = [new(8, MacKeys.Control, "⌃C"), new(9, MacKeys.Command, "⌘V")] };
        c.Buttons.Primary[4] = new(100) { Path = "/home/amar" };
        c.Buttons.Primary[1] = new(106) { Text = "Hello" };
        c.Buttons.Primary[0] = new(105) { Text = "notify-send hi" };
        var e = Make(c);
        foreach (var n in new[] { 4, 3, 2, 0 }) { e.Button(n, true); e.Button(n, false); }
        Assert.Equal("Ctrl down, C down, C up, Ctrl up, Super down, V down, V up, Super up, open /home/amar, type Hello, run notify-send hi", _out.Take());
    }

    [Fact]
    public void SpeedAndSlowPointer()
    {
        var c = Config.Defaults;
        c.Features = [Feature.slowPointer];
        c.Buttons.Primary[3] = new(101);
        var e = Make(c);
        Assert.Equal((10, -4), e.Move(10, -4));        // level 5 changes nothing
        e.Config.PointerLevel = 9;
        Assert.Equal((30, 0), e.Move(10, 0));
        var slow = new List<bool>();
        e.SlowChanged += slow.Add;
        e.Button(4, true);
        Assert.Equal((3, 0), e.Move(4, 0));             // a quarter of the chosen speed
        Assert.Equal((0, 0), e.Move(1, 0));             // parts of a pixel add up
        Assert.Equal((3, 0), e.Move(3, 0));
        e.Button(4, false);
        Assert.Equal([true, false], slow);
        Assert.Equal(1.0 * 3, e.PointerFactor);
    }

    [Fact]
    public void WheelSpeedReverseAndHeldWheel()
    {
        var c = Config.Defaults;
        var e = Make(c);
        Assert.True(e.Wheel(120, 0));                   // untouched
        c.ScrollLevel = 8;
        Assert.False(e.Wheel(120, 0));
        Assert.Equal("wheel 240,0", _out.Take());
        c.ScrollLevel = 5;
        c.Features.Add(Feature.reverseScroll);
        Assert.False(e.Wheel(120, 0));
        Assert.Equal("wheel -120,0", _out.Take());
        c.Features.Clear();
        e.Button(5, true);                              // Secondary Functions held
        c.HeldWheel = WheelMode.Volume;
        Assert.False(e.Wheel(-120, 0));
        Assert.Equal("VolumeDown down, VolumeDown up", _out.Take());
        c.HeldWheel = WheelMode.Zoom;
        e.Wheel(120, 0);
        Assert.Equal("Ctrl down, Equal down, Equal up, Ctrl up", _out.Take());
        c.HeldWheel = WheelMode.Horizontal;
        e.Wheel(120, 0);
        Assert.Equal("wheel 0,-120", _out.Take());
        e.Button(5, false);
        Assert.True(e.Wheel(120, 0));
    }

    [Fact]
    public void PausedAppsAndSwitchingOff()
    {
        var c = Config.Defaults;
        c.Features = [Feature.autoPause, Feature.dragLock];
        c.PausedApps = ["steam"];
        c.ScrollLevel = 9;
        c.Buttons.Primary[3] = new(102);
        var e = Make(c);
        e.App = "steam";
        Assert.True(e.Button(3, true));
        Assert.False(e.Wheel(120, 0));
        Assert.Equal("wheel 360,0", _out.Take());
        e.App = "firefox";
        Assert.False(e.Button(4, true));
        Assert.Equal("button 0 down", _out.Take());
        e.Enabled = false;                             // lets go of the locked drag
        Assert.Equal("button 0 up", _out.Take());
        Assert.True(e.Button(4, true));
        Assert.False(e.Wheel(120, 0));                 // the wheel speed stays, as it's a setting of the mouse
        Assert.Equal("wheel 360,0", _out.Take());
        c.ScrollLevel = 5;
        c.Features.Add(Feature.reverseScroll);
        Assert.True(e.Wheel(120, 0));
    }

    [Fact]
    public void TapHoldGesturesAndHoldScroll()
    {
        var c = Config.Defaults;
        c.Features = [Feature.tapHold, Feature.gestures, Feature.holdScroll];
        c.Buttons.Primary[3] = new(12) { Hold = 110 };   // button 4: Forward, hold for Reload
        c.Buttons.Primary[4] = new(103);                 // button 5: gestures
        c.Buttons.Primary[1] = new(104);                 // button 2: hold to scroll
        var e = Make(c);
        e.Button(4, true); e.Button(4, false);
        Assert.Equal("BrowserForward down, BrowserForward up", _out.Take());
        _timers.ForEach(t => t()); _timers.Clear();
        Assert.Equal("", _out.Take());                   // the tap already ran
        e.Button(4, true);
        _timers.ForEach(t => t()); _timers.Clear();
        e.Button(4, false);
        Assert.Equal("Ctrl down, R down, R up, Ctrl up", _out.Take());

        e.Button(3, true);
        Assert.Equal((-30, 0), e.Move(-30, 0));          // the pointer still moves during a gesture
        e.Move(-40, 0);
        e.Button(3, false);
        Assert.Equal("Ctrl down, Alt down, Left down, Left up, Alt up, Ctrl up", _out.Take());

        e.Button(2, true);
        Assert.True(e.Frozen);
        Assert.Null(e.Move(3, 5));
        e.Button(2, false);
        Assert.False(e.Frozen);
        Assert.Equal("wheel 10,6", _out.Take());
    }

    [Fact]
    public void SmoothScrollSendsTheWholeDistance()
    {
        var c = Config.Defaults;
        c.Features = [Feature.smoothScroll];
        var e = Make(c);
        Assert.False(e.Wheel(120, 0));
        var deadline = DateTime.UtcNow.AddSeconds(3);
        int Sum() { lock (_out.Log) return _out.Log.Sum(l => int.Parse(l.Split(' ', ',')[1])); }
        while (Sum() < 120 && DateTime.UtcNow < deadline) Thread.Sleep(10);
        Assert.Equal(120, Sum());
        Assert.True(_out.Log.Count > 5);
    }

    [Fact]
    public void ClickLockKeepsTheButtonDown()
    {
        var c = Config.Defaults;
        c.Features = [Feature.clickLock];
        var e = Make(c);                                 // the clock moves 0.1 s per event
        Assert.True(e.Button(0, true));
        _now += 1;
        Assert.False(e.Button(0, false));                // held long enough: the release is kept back
        Assert.Equal("", _out.Take());
        Assert.False(e.Button(0, true));                 // the next click lets go
        Assert.False(e.Button(0, false));
        Assert.Equal("button 0 up", _out.Take());
    }

    [Fact]
    public void AutoClickClicksOnceWhenThePointerStops()
    {
        var c = Config.Defaults;
        var e = Make(c);
        e.Move(10, 0);
        Assert.Empty(_timers);                           // off
        c.Features = [Feature.autoClick];
        c.AutoClickDelay = 0.5;
        e.Move(2, 0);
        e.Move(10, 0);
        Assert.Single(_timers);                          // one check at a time
        Run();
        Assert.Equal("", _out.Take());                   // not still for long enough yet
        _now += 1;
        Run();
        Assert.Equal("button 0 down, button 0 up", _out.Take());
        Assert.Empty(_timers);
        e.Move(1, 1);                                    // too small to count
        _now += 1;
        Run();
        Assert.Equal("", _out.Take());
        e.Move(20, 0);
        e.Button(1, true); e.Button(1, false);           // a real click cancels it
        _now += 1;
        Run();
        Assert.Equal("", _out.Take());

        void Run() { var t = _timers.ToList(); _timers.Clear(); t.ForEach(x => x()); }
    }

    [Fact]
    public void SmartScrollMovesFurtherWhenRolledQuickly()
    {
        Assert.Equal(1, SmartScroll.Factor(0.2));
        Assert.Equal(2, SmartScroll.Factor(0.05), 3);
        Assert.Equal(4, SmartScroll.Factor(0.001));
        var c = Config.Defaults;
        c.Features = [Feature.smartScroll];
        var e = Make(c);                                 // the clock moves 0.1 s per event: slow
        Assert.True(e.Wheel(120, 0));
        Assert.True(e.Wheel(120, 0));
        var fast = new Engine(c, _out, () => _now += 0.025, (_, run) => run());
        Assert.True(fast.Wheel(120, 0));                 // the first wheel click is normal
        Assert.False(fast.Wheel(120, 0));
        Assert.True(fast.Wheel(-120, 0));                // a new direction starts normal
        Assert.Equal("wheel 480,0", _out.Take());
    }

    [Fact]
    public void ChangePointerSpeedAsksTheApp()
    {
        var c = Config.Defaults;
        c.Buttons.Primary[3] = new(165);
        var e = Make(c);
        var asked = 0;
        e.NextSpeed += () => asked++;
        e.Button(4, true); e.Button(4, false);
        Assert.Equal(1, asked);
        Assert.Equal([5, 8, 2, 2], new[] { 2, 5, 8, 9 }.Select(Config.NextSpeed));
        Assert.Equal(8, Config.NextSpeed(6));
    }
}
