using O = SideGripX.Core.Outcome;

namespace SideGripX.Tests;

/// <summary>The same checks as SideGrip for Mac's tests, so both behave alike.</summary>
public class ButtonTests
{
    private double _clock;
    private O Down(ButtonProcessor p, int n) => p.Down(n, ++_clock);
    private O Up(ButtonProcessor p, int n) => p.Up(n, ++_clock);
    private static readonly O Pass = O.PassIt, Swallow = O.SwallowIt;
    private static O Run(int action) => new O.Run(new Mapping(action));

    // Button numbers: button1=0 button2=2 button3=1 button4=4 button5=3 button6=5
    [Fact]
    public void Defaults()
    {
        var p = new ButtonProcessor(Config.Defaults);
        Assert.True(Down(p, 0) == Pass && p.Drag(0) == Pass && Up(p, 0) == Pass, "button 1 is a plain left click");
        Assert.True(Down(p, 1) == Pass && Up(p, 1) == Pass, "button 3 is a plain right click");
        Assert.True(Down(p, 2) == Run(9) && p.Drag(2) == Swallow && Up(p, 2) == Swallow, "button 2 double-clicks once");
        Assert.True(Down(p, 4) == Run(12) && Up(p, 4) == Swallow, "button 4 is Forward");
        Assert.True(Down(p, 3) == Run(4) && Up(p, 3) == Swallow, "button 5 is Back");
        Assert.True(Down(p, 7) == Pass && Up(p, 7) == Pass, "unknown buttons are left alone");
    }

    [Fact]
    public void SecondaryRewriteAndModifiers()
    {
        var c = Config.Defaults;
        c.Buttons.Secondary[0] = new(6);     // 6+1 = Copy
        c.Buttons.Primary[1] = new(1);       // 2 = Left Click
        c.Buttons.Primary[4] = new(38);      // 5 = Shift
        c.Buttons.Primary[3] = new(15);      // 4 = Ctrl-click
        var p = new ButtonProcessor(c);
        Assert.True(Down(p, 5) == Swallow && p.Drag(5) == Swallow && p.SecondaryHeld, "button 6 alone does nothing");
        Assert.Equal(Run(6), Down(p, 0));
        Assert.True(Up(p, 5) == Swallow && Up(p, 0) == Swallow && !p.SecondaryHeld, "release order 6 then 1 stays consistent");
        Assert.True(Down(p, 0) == Pass && Up(p, 0) == Pass, "button 1 is normal again");
        var left = new O.Rewrite(0, Mods.None);
        Assert.True(Down(p, 2) == left && p.Drag(2) == left && Up(p, 2) == left, "button 2 as left click can drag");
        Assert.True(Down(p, 3) == new O.HoldModifier(Mods.Shift) && p.Drag(3) == Swallow && Up(p, 3) == new O.ReleaseModifier(Mods.Shift), "modifier held and released");
        var ctrlClick = new O.Rewrite(0, Mods.Ctrl);
        Assert.True(Down(p, 4) == ctrlClick && Up(p, 4) == ctrlClick, "Ctrl-click");
        Down(p, 2);
        p.Config.Buttons.Primary[1] = new(0);
        Assert.Equal(left, Up(p, 2));        // changing settings mid-press still releases the click
    }

    [Fact]
    public void SlowPointerAndAppButtons()
    {
        var c = Config.Defaults;
        c.Features = [Feature.slowPointer, Feature.appButtons];
        c.Buttons.Primary[3] = new(101);
        c.Apps["firefox"] = Config.Defaults.Buttons;
        c.Apps["firefox"].Primary[4] = new(113);
        var p = new ButtonProcessor(c);
        Assert.True(Down(p, 4) == new O.SlowPointer(true) && p.Drag(4) == Swallow && Up(p, 4) == new O.SlowPointer(false), "slow pointer");
        p.App = "firefox";
        Assert.True(Down(p, 3) == Run(113) && Up(p, 3) == Swallow, "an app can have its own buttons");
        p.App = "Firefox";
        Assert.True(Down(p, 3) == Run(113) && Up(p, 3) == Swallow, "app names ignore case");
        p.App = "nautilus";
        Assert.True(Down(p, 3) == Run(4) && Up(p, 3) == Swallow, "other apps use the normal buttons");
        c.Features.Remove(Feature.appButtons);
        p.App = "firefox";
        Assert.True(Down(p, 3) == Run(4) && Up(p, 3) == Swallow, "app buttons need their switch");
    }

    [Fact]
    public void Bounces()
    {
        var p = new ButtonProcessor(Config.Defaults);
        p.Down(0, 100); p.Up(0, 100.1);
        Assert.True(p.Down(0, 100.11) == Pass && p.LastWasBounce, "a bounce is noticed but allowed by default");
        p.Up(0, 100.2);
        p.Config.Features = [Feature.ignoreBounces];
        Assert.True(p.Down(0, 100.21) == Swallow && p.Up(0, 100.22) == Swallow, "a bounce is blocked when asked");
        Assert.True(p.Down(0, 100.30) == Pass && !p.LastWasBounce && p.Up(0, 100.35) == Pass, "a real double click still works");
    }

    private static ButtonProcessor With(Feature[] features, Mapping m)
    {
        var c = Config.Defaults;
        c.Features = [.. features];
        c.Buttons.Primary[3] = m;
        return new ButtonProcessor(c);
    }

    [Theory]
    [InlineData(101)] [InlineData(102)] [InlineData(103)] [InlineData(104)] [InlineData(105)] [InlineData(106)]
    public void FunctionsDoNothingWhileOff(int id)
    {
        var p = With([], new(id));
        Assert.True(Down(p, 4) == Pass && p.Drag(4) == Pass && Up(p, 4) == Pass, $"{Actions.Get(id)!.Name} does nothing while switched off");
    }

    [Fact]
    public void EveryFunctionStartsOff()
    {
        Assert.Empty(Config.Defaults.Features);
        Assert.Equal(WheelMode.Normal, Config.Defaults.HeldWheel);
    }

    [Fact]
    public void TapOrHold()
    {
        var both = new Mapping(12) { Hold = 110 };
        var p = With([Feature.tapHold], both);
        Assert.True(p.Down(4, 1) == O.Wait && p.Up(4, 1.1) == new O.Run(both) && p.HoldDue(4, 1) == null, "a tap runs the tap action");
        Assert.True(p.Down(4, 2) == O.Wait && p.HoldDue(4, 2) == new Mapping(110) && p.HoldDue(4, 2) == null && p.Up(4, 3) == Swallow, "a hold runs the hold action once");
        p = With([], both);
        Assert.True(Down(p, 4) == new O.Run(both) && Up(p, 4) == Swallow, "no waiting when tap or hold is off");
        p = With([Feature.tapHold], new Mapping(1) { Hold = 110 });
        Assert.Equal(Pass, Down(p, 4) is O.Rewrite r && r.Button == 0 ? Pass : Swallow);   // clicks can't have a hold action
    }

    [Fact]
    public void DragLock()
    {
        var p = With([Feature.dragLock], new(102));
        Assert.True(Down(p, 4) == new O.DragLock(true) && Up(p, 4) == Swallow && p.DragLocked, "drag lock stays on after letting go");
        Assert.True(Down(p, 0) == new O.DragLock(false) && Up(p, 0) == Swallow && !p.DragLocked && Down(p, 0) == Pass && Up(p, 0) == Pass, "the next click releases it");
    }

    [Fact]
    public void ClickLock()
    {
        var p = new ButtonProcessor(Config.Defaults);
        Assert.True(p.Down(0, 10) == Pass && p.Up(0, 12) == Pass, "off: a long press is a normal click");
        p.Config.Features.Add(Feature.clickLock);
        Assert.True(p.Down(0, 20) == Pass && p.Up(0, 20.5) == Pass, "a short press is a normal click");
        Assert.True(p.Down(0, 30) == Pass && p.Up(0, 31.2) == O.Lock && p.DragLocked, "a long press keeps the button held");
        Assert.True(p.Down(0, 40) == new O.DragLock(false) && p.Up(0, 40.1) == Swallow && !p.DragLocked, "the next click lets go");
        Assert.True(p.Down(1, 50) == Pass && p.Up(1, 52) == Pass, "the right button is never locked");
    }

    [Fact]
    public void Gestures()
    {
        var p = With([Feature.gestures], new(103));
        Assert.True(Down(p, 4) == Swallow && p.Drag(4, -40, 3) == Swallow && p.Drag(4, -40, 3) == Run(34) && p.Drag(4, -90) == Swallow && Up(p, 4) == Swallow, "a gesture fires once");
        Down(p, 4);
        Assert.True(p.Drag(4, 5, -70) == Run(31) && Up(p, 4) == Swallow, "gesture up is the overview");
        Down(p, 4);
        Assert.True(p.Drag(4, 70, 5) == Run(35) && Up(p, 4) == Swallow, "gesture right");
        Down(p, 4);
        Assert.True(p.Drag(4, 0, 61) == Run(32) && Up(p, 4) == Swallow, "gesture down");
    }

    [Fact]
    public void HoldToScrollAndPause()
    {
        var p = With([Feature.holdScroll], new(104));
        Assert.True(Down(p, 4) == new O.HoldScroll(true) && p.Drag(4, 2, 9) == new O.ScrollBy(2, 9) && Up(p, 4) == new O.HoldScroll(false), "hold to scroll");
        p = With([Feature.autoPause], new(12));
        p.Config.PausedApps = ["game"];
        p.App = "game";
        Assert.True(Down(p, 4) == Pass && Up(p, 4) == Pass, "paused in chosen apps");
        p.App = "other";
        Assert.True(Down(p, 4) == Run(12) && Up(p, 4) == Swallow, "works in other apps");
    }

    [Fact]
    public void ResetForgetsPresses()
    {
        var p = With([Feature.dragLock], new(102));
        Down(p, 4);
        p.Reset();
        Assert.False(p.DragLocked);
        Assert.False(p.IsHeld(4));
    }

    [Fact]
    public void Labels()
    {
        Assert.Equal([1, 3, 2, 5, 4, 6], Enumerable.Range(0, 6).Select(n => ButtonProcessor.Label(n)!.Value));
        Assert.Null(ButtonProcessor.Label(6));
    }
}
