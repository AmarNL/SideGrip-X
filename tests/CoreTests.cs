namespace SideGripX.Tests;

public class CoreTests
{
    [Theory]
    [InlineData(30.0)] [InlineData(-90.0)] [InlineData(1.0)] [InlineData(347.0)] [InlineData(120.0)] [InlineData(-360.0)]
    public void SmoothScrollMovesExactlyThatFar(double total)
    {
        double left = total, sum = 0;
        var steps = 0;
        while (SmoothScroller.Step(left) != 0 && steps < 500) { var d = SmoothScroller.Step(left); left -= d; sum += d; steps++; }
        Assert.Equal(total, sum);
        Assert.True(steps < 60, $"{steps} steps");
    }

    [Fact]
    public void SmoothScrollerSendsEverything()
    {
        var sent = 0;
        using var done = new ManualResetEventSlim();
        using var s = new SmoothScroller((y, _) => { if (Interlocked.Add(ref sent, y) == 240) done.Set(); });
        s.Add(120, 0);
        s.Add(120, 0);
        Assert.True(done.Wait(3000));
    }

    [Theory]
    [InlineData(Os.Windows)] [InlineData(Os.Linux)]
    public void ActionIdsAreUniqueAndDefaultsExist(Os os)
    {
        var all = Actions.For(os).SelectMany(g => g.Item2).ToArray();
        Assert.Equal(all.Length, all.Select(a => a.Id).Distinct().Count());
        var ids = all.Select(a => a.Id).ToHashSet();
        Assert.All(Config.Defaults.Buttons.Primary.Concat(Config.Defaults.Buttons.Secondary), m => Assert.Contains(m.Action, ids));
        Assert.All(Config.Defaults.Gestures, g => Assert.Contains(g, ids));
        // Every id SideGrip for Mac uses is here too, so its settings files work.
        int[] mac = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 27, 28, 29, 30, 31, 32, 33, 34, 35, 37, 38, 39, 40, 41, 100, 101, 102, 103, 104, 105, 106];
        Assert.All(mac, id => Assert.Contains(id, ids));
    }

    [Fact]
    public void KeysRoundTripThroughMacCodes()
    {
        foreach (var key in Enum.GetValues<Key>())
            if (MacKeys.CodeFor(key) is { } code) Assert.Equal(key, MacKeys.KeyFor(code));
        Assert.Equal(Key.C, MacKeys.KeyFor(8));
        Assert.Equal(Mods.Ctrl | Mods.Shift, MacKeys.ModsFor(MacKeys.Control | MacKeys.Shift));
        Assert.Equal(MacKeys.Command | MacKeys.Option, MacKeys.FlagsFor(Mods.Super | Mods.Alt));
        Assert.Equal("Ctrl+Shift+C", MacKeys.Label(Key.C, Mods.Ctrl | Mods.Shift, Os.Windows));
        Assert.Equal("Win+E", MacKeys.Label(Key.E, Mods.Super, Os.Windows));
        Assert.Equal("Super+←", MacKeys.Label(Key.Left, Mods.Super, Os.Linux));
    }
}
