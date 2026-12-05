namespace SideGripX.Core;

public abstract record Outcome
{
    public sealed record Pass : Outcome;                        // leave the event alone
    public sealed record Rewrite(int Button, Mods Mods) : Outcome; // turn it into this click
    public sealed record Swallow : Outcome;                     // hide it from apps
    public sealed record Run(Mapping Mapping) : Outcome;        // hide it and do this once
    public sealed record HoldModifier(Mods Mods) : Outcome;
    public sealed record ReleaseModifier(Mods Mods) : Outcome;
    public sealed record SlowPointer(bool On) : Outcome;
    public sealed record WaitForHold : Outcome;                 // tap or hold: not known yet
    public sealed record DragLock(bool On) : Outcome;
    public sealed record HoldScroll(bool On) : Outcome;
    public sealed record ScrollBy(double Dx, double Dy) : Outcome;
    public sealed record LockHeld : Outcome;                    // hide the release and keep the left button down, as a locked drag

    public static readonly Outcome PassIt = new Pass(), SwallowIt = new Swallow(), Wait = new WaitForHold(), Lock = new LockHeld();
}

/// <summary>Decides what each physical button press means. No system calls, so it can be tested alone.
/// Button numbers count from 0 like the mouse reports them: 0 left, 1 right, 2 middle, 3 and 4 side, 5 the sixth.</summary>
public sealed class ButtonProcessor(Config config, string? app = null)
{
    /// <summary>A switch that reopens and closes faster than a finger can is worn, not double-clicked.</summary>
    public const double BounceWindow = 0.03, HoldDelay = 0.35, GestureDistance = 60, ClickLockDelay = 1;

    public Config Config { get; set; } = config;
    public string? App { get; set; } = app;   // the program in front
    private readonly Dictionary<int, Mapping> _active = [];
    private readonly Dictionary<int, double> _waiting = [];          // tap-or-hold presses, by press time
    private readonly Dictionary<int, (double X, double Y)> _travel = []; // gestures in progress
    private readonly Dictionary<int, double> _lastUp = [];
    private readonly Dictionary<int, double> _downAt = [];
    public bool LastWasBounce { get; private set; }
    public bool DragLocked { get; private set; }

    /// <summary>The mouse's button number -> the number printed in Evoluent's diagrams.</summary>
    public static int? Label(int number) => number switch { 0 => 1, 2 => 2, 1 => 3, 4 => 4, 3 => 5, 5 => 6, _ => null };

    public bool SecondaryHeld => _active.Values.Any(m => m.Kind == ActionKind.Secondary);
    public bool Paused => Config.Has(Feature.autoPause) && App != null && Config.PausedApps.Contains(App, StringComparer.OrdinalIgnoreCase);
    public string ActionName(int number) => _active.TryGetValue(number, out var m) ? m.Name : "Not changed";
    public bool IsHeld(int number) => _active.ContainsKey(number);
    public bool Holds(ActionKind kind) => _active.Values.Any(m => m.Kind == kind);
    public bool AnyHeld => _active.Count > 0 || DragLocked;

    private Buttons ButtonsNow => Config.Has(Feature.appButtons) && App != null && Config.Apps.FirstOrDefault(a => string.Equals(a.Key, App, StringComparison.OrdinalIgnoreCase)).Value is { } b ? b : Config.Buttons;

    public Outcome Down(int number, double time)
    {
        LastWasBounce = _lastUp.TryGetValue(number, out var up) && time - up < BounceWindow;
        if (DragLocked)                          // any button lets go of a locked drag
        {
            DragLocked = false;
            _active[number] = new Mapping(0);
            return new Outcome.DragLock(false);
        }
        if (LastWasBounce && Config.Has(Feature.ignoreBounces))
        {
            _active[number] = new Mapping(0);
            return Outcome.SwallowIt;
        }
        if (Label(number) is not { } label || Paused) return Outcome.PassIt;
        var buttons = ButtonsNow;
        var mapping = SecondaryHeld && label <= buttons.Secondary.Length ? buttons.Secondary[label - 1] : buttons.Primary[label - 1];
        // An action whose function is switched off leaves the button as a normal mouse button.
        if (Actions.Get(mapping.Action)?.Feature is { } f && !Config.Has(f)) return Outcome.PassIt;
        _active[number] = mapping;
        _downAt[number] = time;
        if (Config.Has(Feature.tapHold) && mapping.Hold != null && mapping.CanHold)
        {
            _waiting[number] = time;
            return Outcome.Wait;
        }
        switch (mapping.Kind)
        {
            case ActionKind.Click: return Held(number);
            case ActionKind.Disabled or ActionKind.Secondary: return Outcome.SwallowIt;
            case ActionKind.Modifier: return new Outcome.HoldModifier(Actions.Get(mapping.Action)!.Mods);
            case ActionKind.SlowPointer: return new Outcome.SlowPointer(true);
            case ActionKind.DragLock: DragLocked = true; return new Outcome.DragLock(true);
            case ActionKind.Gesture: _travel[number] = (0, 0); return Outcome.SwallowIt;
            case ActionKind.HoldScroll: return new Outcome.HoldScroll(true);
            default: return new Outcome.Run(mapping);
        }
    }

    /// <summary>Called once the hold delay has passed. Returns what to do if the button is still down.</summary>
    public Mapping? HoldDue(int number, double pressedAt)
    {
        if (!_waiting.TryGetValue(number, out var t) || t != pressedAt || !_active.TryGetValue(number, out var m) || m.Hold is not { } hold) return null;
        _waiting.Remove(number);
        return new Mapping(hold);
    }

    public Outcome Drag(int number, double dx = 0, double dy = 0)
    {
        if (_active.TryGetValue(number, out var m) && m.Kind == ActionKind.HoldScroll) return new Outcome.ScrollBy(dx, dy);
        if (_travel.TryGetValue(number, out var t))
        {
            t = (t.X + dx, t.Y + dy);
            _travel[number] = t;
            if (Math.Max(Math.Abs(t.X), Math.Abs(t.Y)) < GestureDistance) return Outcome.SwallowIt;
            _travel.Remove(number);             // one gesture per press
            var direction = Math.Abs(t.X) > Math.Abs(t.Y) ? (t.X < 0 ? 0 : 1) : (t.Y < 0 ? 2 : 3);
            return new Outcome.Run(new Mapping(Config.Gestures[direction]));
        }
        return Held(number);
    }

    /// <summary>Uses whatever was decided at press time, even if settings or the app changed since.</summary>
    private Outcome Held(int number)
    {
        if (!_active.TryGetValue(number, out var m)) return Outcome.PassIt;
        if (m.Kind == ActionKind.Click && Actions.Get(m.Action) is { } a)
            return a.Button == number && a.Mods == Mods.None ? Outcome.PassIt : new Outcome.Rewrite(a.Button, a.Mods);
        return Outcome.SwallowIt;
    }

    public Outcome Up(int number, double time)
    {
        _lastUp[number] = time;
        _travel.Remove(number);
        var outcome = Held(number);
        _active.Remove(number, out var mapping);
        _downAt.Remove(number, out var downAt);
        // Click lock: a left click held long enough stays held until the next press.
        if (Config.Has(Feature.clickLock) && mapping?.Kind == ActionKind.Click && Actions.Get(mapping.Action) is { Button: 0, Mods: Mods.None }
            && time - downAt >= ClickLockDelay)
        {
            DragLocked = true;
            return Outcome.Lock;
        }
        if (_waiting.Remove(number) && mapping != null)
            return mapping.Kind == ActionKind.Disabled ? Outcome.SwallowIt : new Outcome.Run(mapping);   // it was a tap
        return mapping?.Kind switch
        {
            ActionKind.Modifier => new Outcome.ReleaseModifier(Actions.Get(mapping.Action)!.Mods),
            ActionKind.SlowPointer => new Outcome.SlowPointer(false),
            ActionKind.HoldScroll => new Outcome.HoldScroll(false),
            _ => outcome,
        };
    }

    /// <summary>Forgets half-finished presses, for when the app pauses.</summary>
    public void Reset()
    {
        _active.Clear(); _waiting.Clear(); _travel.Clear(); _downAt.Clear();
        DragLocked = false;
    }
}
