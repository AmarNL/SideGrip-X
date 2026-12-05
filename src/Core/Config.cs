using System.Text.Json;
using System.Text.Json.Nodes;

namespace SideGripX.Core;

/// <summary>One recorded key. Code and flags are Mac values, so recordings move between systems.</summary>
public sealed record KeyStroke(ushort Code, ulong Flags, string Label);

public sealed class Mapping : IEquatable<Mapping>
{
    public int Action { get; set; }
    public List<KeyStroke> Macro { get; set; } = [];
    public string? Path { get; set; }      // for "Open App, File or Folder"
    public string? Text { get; set; }      // the saved text, or the command
    public int? Hold { get; set; }         // action when the button is held instead of tapped

    public Mapping(int action) => Action = action;

    public ActionKind Kind => Actions.Get(Action)?.Kind ?? ActionKind.Disabled;
    public string Name => Actions.Get(Action)?.Name ?? "Unknown";

    /// <summary>Clicks can't have a hold action, because holding a click is how you drag.</summary>
    public bool CanHold => Kind is ActionKind.Key or ActionKind.Media or ActionKind.Macro or ActionKind.Open or ActionKind.DoubleClick
        or ActionKind.Shortcut or ActionKind.Text or ActionKind.Disabled or ActionKind.Run or ActionKind.PointerSpeed;

    public Mapping Copy() => new(Action) { Macro = [.. Macro], Path = Path, Text = Text, Hold = Hold };

    public bool Equals(Mapping? o) => o is not null && Action == o.Action && Path == o.Path && Text == o.Text && Hold == o.Hold && Macro.SequenceEqual(o.Macro);
    public override bool Equals(object? o) => Equals(o as Mapping);
    public override int GetHashCode() => HashCode.Combine(Action, Path, Text, Hold, Macro.Count);
    public override string ToString() => $"Mapping({Action})";
    public static bool operator ==(Mapping? a, Mapping? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(Mapping? a, Mapping? b) => !(a == b);
}

public sealed class Buttons
{
    public Mapping[] Primary { get; set; }     // buttons 1...6
    public Mapping[] Secondary { get; set; }   // secondary button + 1...4

    public Buttons(Mapping[] primary, Mapping[] secondary) { Primary = primary; Secondary = secondary; }
    public Buttons Copy() => new(Primary.Select(m => m.Copy()).ToArray(), Secondary.Select(m => m.Copy()).ToArray());
}

/// <summary>What the wheel does while the Secondary Functions button is held. The texts are saved in settings.</summary>
public enum WheelMode { Normal, Horizontal, Volume, Zoom }

public static class WheelModes
{
    public static readonly (WheelMode Mode, string Text)[] All =
        [(WheelMode.Normal, "Scroll normally"), (WheelMode.Horizontal, "Scroll sideways"), (WheelMode.Volume, "Change volume"), (WheelMode.Zoom, "Zoom in and out")];
    public static string Text(this WheelMode m) => All.First(a => a.Mode == m).Text;
    public static WheelMode? Parse(string? text) => All.FirstOrDefault(a => a.Text == text) is { Text: not null } a ? a.Mode : null;
}

/// <summary>All settings. Saved as the same JSON as SideGrip for Mac, so settings files move between systems.</summary>
public sealed class Config
{
    public Buttons Buttons { get; set; }
    public Dictionary<string, Buttons> Apps { get; set; } = [];   // by app: bundle id on a Mac, program name here
    public int PointerLevel { get; set; }
    public int ScrollLevel { get; set; }
    public WheelMode HeldWheel { get; set; }
    public HashSet<Feature> Features { get; set; } = [];
    public int[] Gestures { get; set; } = [34, 35, 31, 32];      // actions for left, right, up, down
    public List<string> PausedApps { get; set; } = [];
    public double AutoClickDelay { get; set; } = 1;              // seconds the pointer must stay still

    public Config(Buttons buttons, int pointerLevel = 5, int scrollLevel = 5)
    {
        Buttons = buttons;
        PointerLevel = pointerLevel;
        ScrollLevel = scrollLevel;
    }

    public bool Has(Feature f) => Features.Contains(f);

    /// <summary>How much faster or slower than normal, for each of SideGrip's ten speed steps. Step 5 changes nothing.</summary>
    public static readonly double[] Levels = [0.25, 0.4, 0.55, 0.7, 0.85, 1, 1.25, 1.5, 2, 3];

    /// <summary>The steps Change Pointer Speed goes through: slow, normal and fast.</summary>
    public static readonly int[] SpeedSteps = [2, 5, 8];

    /// <summary>The next step up, or the first after the fastest. A speed between steps goes to the next one up.</summary>
    public static int NextSpeed(int level) => SpeedSteps.FirstOrDefault(s => s > level, SpeedSteps[0]);

    /// <summary>The choices for how long the pointer stays still before Auto Click clicks.</summary>
    public static readonly double[] AutoClickDelays = [0.5, 1, 1.5, 2, 3];

    public static Config Defaults => new(new Buttons(
        new[] { 1, 9, 2, 12, 4, 25 }.Select(a => new Mapping(a)).ToArray(),
        new[] { 1, 9, 2, 12 }.Select(a => new Mapping(a)).ToArray()));

    /// <summary>Guards against damaged or hand-edited settings files.</summary>
    public bool IsValid => Apps.Values.Append(Buttons).All(b => b.Primary.Length == 6 && b.Secondary.Length == 4)
        && Gestures.Length == 4 && PointerLevel is >= 0 and < 10 && ScrollLevel is >= 0 and < 10 && AutoClickDelay is >= 0.3 and <= 5;

    public Config Copy() => Load(Save()) ?? Defaults;

    public override bool Equals(object? o) => o is Config c && c.Save() == Save();
    public override int GetHashCode() => Save().GetHashCode();

    // --- Saving, in the same format as SideGrip for Mac ---

    public string Save(bool pretty = false)
    {
        static JsonObject M(Mapping m)
        {
            var o = new JsonObject { ["action"] = m.Action, ["macro"] = new JsonArray(m.Macro.Select(k => (JsonNode)new JsonObject { ["code"] = k.Code, ["flags"] = k.Flags, ["label"] = k.Label }).ToArray()) };
            if (m.Path != null) o["path"] = m.Path;
            if (m.Text != null) o["text"] = m.Text;
            if (m.Hold != null) o["hold"] = m.Hold;
            return o;
        }
        static JsonObject B(Buttons b) => new()
        {
            ["primary"] = new JsonArray(b.Primary.Select(m => (JsonNode)M(m)).ToArray()),
            ["secondary"] = new JsonArray(b.Secondary.Select(m => (JsonNode)M(m)).ToArray()),
        };
        var apps = new JsonObject();
        foreach (var (k, v) in Apps.OrderBy(a => a.Key, StringComparer.Ordinal)) apps[k] = B(v);
        var root = new JsonObject
        {
            ["apps"] = apps,
            ["autoClickDelay"] = AutoClickDelay,
            ["buttons"] = B(Buttons),
            ["features"] = new JsonArray(Features.Select(f => f.ToString()).Order(StringComparer.Ordinal).Select(f => (JsonNode)f).ToArray()),
            ["gestures"] = new JsonArray(Gestures.Select(g => (JsonNode)g).ToArray()),
            ["heldWheel"] = HeldWheel.Text(),
            ["pausedApps"] = new JsonArray(PausedApps.Select(p => (JsonNode)p).ToArray()),
            ["pointerLevel"] = PointerLevel,
            ["scrollLevel"] = ScrollLevel,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = pretty });
    }

    /// <summary>Also reads settings saved by VerticalMouse 2.0 and 2.1 on a Mac. Null if the file isn't valid.</summary>
    public static Config? Load(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o) return null;
            static Mapping M(JsonNode? n)
            {
                var o = (JsonObject)n!;
                return new Mapping((int)o["action"]!)
                {
                    Macro = ((JsonArray)o["macro"]!).Select(k => new KeyStroke((ushort)k!["code"]!, (ulong)k["flags"]!, (string)k["label"]!)).ToList(),
                    Path = (string?)o["path"],
                    Text = (string?)o["text"],
                    Hold = (int?)o["hold"],
                };
            }
            static Buttons B(JsonNode? n) => new(((JsonArray)n!["primary"]!).Select(M).ToArray(), ((JsonArray)n["secondary"]!).Select(M).ToArray());

            var buttons = o["buttons"] is { } b ? B(b) : new Buttons(((JsonArray)o["primary"]!).Select(M).ToArray(), ((JsonArray)o["secondary"]!).Select(M).ToArray());
            var c = new Config(buttons, (int)o["pointerLevel"]!, (int)o["scrollLevel"]!);
            if (o["apps"] is JsonObject apps) foreach (var (k, v) in apps) c.Apps[k] = B(v);
            c.HeldWheel = WheelModes.Parse((string?)o["heldWheel"]) ?? WheelMode.Normal;
            if (o["gestures"] is JsonArray g) c.Gestures = g.Select(x => (int)x!).ToArray();
            if (o["autoClickDelay"] is { } d) c.AutoClickDelay = (double)d;
            if (o["pausedApps"] is JsonArray p) c.PausedApps = p.Select(x => (string)x!).ToList();
            if (o["features"] is JsonArray f)
                foreach (var name in f.Select(x => (string?)x)) { if (Enum.TryParse<Feature>(name, out var feature)) c.Features.Add(feature); }
            else
            {
                // Older versions had no switches. Keep on whatever was in use.
                if ((bool?)o["reverseScroll"] == true) c.Features.Add(Feature.reverseScroll);
                if ((bool?)o["ignoreBounces"] == true) c.Features.Add(Feature.ignoreBounces);
                if (c.Apps.Count > 0) c.Features.Add(Feature.appButtons);
                foreach (var m in c.Apps.Values.Append(c.Buttons).SelectMany(x => x.Primary.Concat(x.Secondary)))
                    if (Actions.Get(m.Action)?.Feature is { } used) c.Features.Add(used);
            }
            return c.IsValid ? c : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException or InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            return null;
        }
    }
}
