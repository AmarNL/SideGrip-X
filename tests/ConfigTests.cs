namespace SideGripX.Tests;

public class ConfigTests
{
    private const string V20 = """{"secondary":[{"macro":[],"action":1},{"macro":[],"action":9},{"macro":[],"action":2},{"macro":[],"action":12}],"reverseScroll":true,"primary":[{"macro":[],"action":1},{"macro":[],"action":6},{"macro":[],"action":2},{"macro":[],"action":12},{"macro":[],"action":4},{"macro":[],"action":25}],"pointerLevel":9,"scrollLevel":5}""";
    private const string V21 = """{"buttons":{"primary":[{"macro":[],"action":1},{"macro":[],"action":9},{"macro":[],"action":2},{"macro":[],"action":101},{"macro":[],"action":4},{"macro":[],"action":25}],"secondary":[{"macro":[],"action":1},{"macro":[],"action":9},{"macro":[],"action":2},{"macro":[],"action":12}]},"reverseScroll":false,"ignoreBounces":true,"heldWheel":"Scroll normally","pointerLevel":5,"scrollLevel":5,"apps":{}}""";
    // Saved by SideGrip 3.0 for Mac, with a recording, a hold action, an app and a few functions on.
    private const string Mac30 = """{"apps":{"com.apple.Safari":{"primary":[{"action":1,"macro":[]},{"action":9,"macro":[]},{"action":2,"macro":[]},{"action":113,"macro":[]},{"action":4,"macro":[]},{"action":25,"macro":[]}],"secondary":[{"action":1,"macro":[]},{"action":9,"macro":[]},{"action":2,"macro":[]},{"action":12,"macro":[]}]}},"buttons":{"primary":[{"action":1,"macro":[]},{"action":14,"macro":[{"code":8,"flags":1179648,"label":"⇧⌘C"}]},{"action":2,"macro":[]},{"action":12,"hold":110,"macro":[]},{"action":4,"macro":[]},{"action":106,"macro":[],"text":"Kind regards,\nAmar"}],"secondary":[{"action":1,"macro":[]},{"action":9,"macro":[]},{"action":2,"macro":[]},{"action":100,"macro":[],"path":"\/Applications"}]},"features":["appButtons","savedText","tapHold"],"gestures":[34,35,31,32],"heldWheel":"Change volume","pausedApps":["com.valve.steam"],"pointerLevel":3,"scrollLevel":7}""";

    [Fact]
    public void SettingsSurviveSaving()
    {
        var c = Config.Defaults;
        c.Features = [Feature.slowPointer, Feature.appButtons, Feature.tapHold];
        c.Buttons.Primary[3] = new(12) { Hold = 110 };
        c.Buttons.Primary[1] = new(14) { Macro = [new(8, MacKeys.Control | MacKeys.Shift, "Ctrl+Shift+C")] };
        c.Buttons.Secondary[2] = new(106) { Text = "Hello\nthere ✓" };
        c.Apps["firefox"] = Config.Defaults.Buttons;
        c.HeldWheel = WheelMode.Zoom;
        c.PausedApps = ["steam"];
        c.PointerLevel = 2;
        var back = Config.Load(c.Save());
        Assert.NotNull(back);
        Assert.Equal(c.Save(), back.Save());
        Assert.Equal(c, back);
        Assert.Equal(c.Buttons.Primary[1], back.Buttons.Primary[1]);
        Assert.Equal(c.Save(), Config.Load(c.Save(pretty: true))!.Save());
    }

    [Fact]
    public void ReadsMacSettings()
    {
        var c = Config.Load(Mac30);
        Assert.NotNull(c);
        Assert.Equal(3, c.PointerLevel);
        Assert.Equal(7, c.ScrollLevel);
        Assert.Equal(WheelMode.Volume, c.HeldWheel);
        Assert.Equal([Feature.appButtons, Feature.savedText, Feature.tapHold], c.Features.Order(Comparer<Feature>.Create((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()))));
        Assert.Equal(Mods.Shift | Mods.Super, MacKeys.ModsFor(c.Buttons.Primary[1].Macro[0].Flags));   // ⇧⌘ is Shift+Win
        Assert.Equal(Key.C, MacKeys.ChordFor(c.Buttons.Primary[1].Macro[0]).Key);
        Assert.Equal(110, c.Buttons.Primary[3].Hold);
        Assert.Equal("Kind regards,\nAmar", c.Buttons.Primary[5].Text);
        Assert.Equal("/Applications", c.Buttons.Secondary[3].Path);
        Assert.Equal(113, c.Apps["com.apple.Safari"].Primary[3].Action);
        Assert.Equal(["com.valve.steam"], c.PausedApps);
        // And writes them back the same way, so the Mac can read them.
        Assert.Equal(Config.Load(Mac30)!.Save(), Config.Load(c.Save())!.Save());
        Assert.Contains("\"macro\":[]", c.Save());
    }

    [Fact]
    public void SettingsFrom20AreKept()
    {
        var old = Config.Load(V20);
        Assert.NotNull(old);
        Assert.Equal(9, old.PointerLevel);
        Assert.Equal([Feature.reverseScroll], old.Features.ToHashSet());
        Assert.Equal(6, old.Buttons.Primary[1].Action);
    }

    [Fact]
    public void FunctionsUsedIn21StayOn()
    {
        Assert.Equal([Feature.ignoreBounces, Feature.slowPointer], Config.Load(V21)!.Features.ToHashSet());
    }

    [Fact]
    public void DamagedSettingsAreRefused()
    {
        Assert.Null(Config.Load(V20.Replace("9,\"scroll", "99,\"scroll")));
        Assert.Null(Config.Load("{}"));
        Assert.Null(Config.Load(""));
        Assert.Null(Config.Load("[1,2]"));
        Assert.Null(Config.Load(V21.Replace("{\"macro\":[],\"action\":25}", "")));
        Assert.Null(Config.Load(V21.Replace("\"action\":9", "\"action\":\"nine\"")));
    }

    [Fact]
    public void AutoClickDelayIsSavedAndChecked()
    {
        var c = Config.Defaults;
        Assert.Equal(1, c.AutoClickDelay);
        c.AutoClickDelay = 2;
        Assert.Equal(2, Config.Load(c.Save())!.AutoClickDelay);
        Assert.Null(Config.Load(c.Save().Replace("\"autoClickDelay\":2", "\"autoClickDelay\":60")));
        Assert.Equal(1, Config.Load(c.Save().Replace("\"autoClickDelay\":2,", ""))!.AutoClickDelay);   // older settings files
    }

    [Fact]
    public void ActionIdsAreTheSameOnEverySystem()
    {
        var ids = new[] { Os.Windows, Os.Linux }.Select(os => Actions.For(os).SelectMany(g => g.Item2).Select(a => a.Id).Order().ToArray()).ToArray();
        Assert.Equal(ids[0], ids[1]);
        Assert.Equal(ids[0].Length, ids[0].Distinct().Count());
        foreach (var id in new[] { 146, 147, 148, 152, 163, 164, 165 }) Assert.Contains(id, ids[0]);
    }
}
