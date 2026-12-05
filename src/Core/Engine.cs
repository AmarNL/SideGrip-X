namespace SideGripX.Core;

/// <summary>What each system does for the engine. Wheel units are 120 per wheel click, up and right positive.</summary>
public interface IOutput
{
    /// <summary>0 left, 1 right, 2 middle, 3 and 4 side.</summary>
    void Button(int button, bool down);
    void Key(Key key, bool down);
    void Wheel(int vertical, int horizontal);
    void Open(string path);
    void RunCommand(string command);
    void TypeText(string text);
}

/// <summary>One button press, for the Diagnostics page.</summary>
public sealed record Press(int Number, string Action, bool Bounce);

/// <summary>Turns the mouse's events into what the settings ask for. The same on every system:
/// each backend only reads the mouse and does what <see cref="IOutput"/> asks.</summary>
public sealed class Engine
{
    private readonly object _lock = new();
    private readonly IOutput _out;
    private readonly ButtonProcessor _processor;
    private readonly Func<double> _clock;
    private readonly Action<double, Action> _after;
    private readonly SmoothScroller _smooth;
    private Mods _heldMods;
    private bool _slow, _frozen, _enabled = true;
    private double _moveX, _moveY, _wheelY, _wheelX;   // parts of a pixel or wheel unit not sent yet
    private readonly AutoClicker _autoClick = new();
    private bool _autoClickWaiting;
    private double _lastWheel = double.NegativeInfinity;
    private int _lastWheelDirection;

    /// <summary>Called on the mouse thread. Keep handlers quick.</summary>
    public event Action<Press>? Pressed;
    public event Action<bool>? SlowChanged;
    /// <summary>Change Pointer Speed was pressed. The app moves the pointer speed to its next step.</summary>
    public event Action? NextSpeed;

    public Engine(Config config, IOutput output, Func<double>? clock = null, Action<double, Action>? after = null)
    {
        _out = output;
        _processor = new ButtonProcessor(config);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _clock = clock ?? (() => watch.Elapsed.TotalSeconds);
        _after = after ?? ((seconds, run) => Task.Delay(TimeSpan.FromSeconds(seconds)).ContinueWith(_ => run()));
        _smooth = new SmoothScroller((y, x) => _out.Wheel(y, x));
    }

    public Config Config
    {
        get { lock (_lock) return _processor.Config; }
        set { lock (_lock) _processor.Config = value; }
    }

    /// <summary>The program in front, to choose its own buttons or pause in it.</summary>
    public string? App
    {
        get { lock (_lock) return _processor.App; }
        set { lock (_lock) _processor.App = value; }
    }

    public bool Slow { get { lock (_lock) return _slow; } }
    /// <summary>The pointer stays still while a button scrolls with the mouse.</summary>
    public bool Frozen { get { lock (_lock) return _frozen; } }

    /// <summary>When off, every event goes through untouched. Turning off lets go of anything still held.</summary>
    public bool Enabled
    {
        get { lock (_lock) return _enabled; }
        set
        {
            Mods held; bool locked, slow;
            lock (_lock)
            {
                if (_enabled == value) return;
                _enabled = value;
                if (value) return;
                held = _heldMods; locked = _processor.DragLocked; slow = _slow;
                _heldMods = Mods.None; _slow = false; _frozen = false;
                _processor.Reset();
            }
            SetMods(held, false);
            if (locked) _out.Button(0, false);
            if (slow) SlowChanged?.Invoke(false);
        }
    }

    /// <summary>How much the pointer moves now: the chosen speed, or a quarter of it while slow pointer is held.</summary>
    public double PointerFactor { get { lock (_lock) return Config.Levels[_processor.Config.PointerLevel] * (_slow ? 0.25 : 1); } }
    public double WheelFactor { get { lock (_lock) return Config.Levels[_processor.Config.ScrollLevel]; } }

    /// <summary>A button went down or up. Returns true if the event should reach apps unchanged.</summary>
    public bool Button(int number, bool down)
    {
        var time = _clock();
        Outcome outcome;
        Press? press = null;
        lock (_lock)
        {
            if (!_enabled) return true;
            if (down)
            {
                _autoClick.Reset();
                outcome = _processor.Down(number, time);
                press = new Press(number, _processor.ActionName(number), _processor.LastWasBounce);
            }
            else outcome = _processor.Up(number, time);
        }
        if (press != null) Pressed?.Invoke(press);
        switch (outcome)
        {
            case Outcome.Pass: return true;
            case Outcome.Rewrite r:
                if (down) { SetMods(r.Mods, true); _out.Button(r.Button, true); }
                else { _out.Button(r.Button, false); SetMods(r.Mods, false); }
                return false;
            case Outcome.Run run: Run(run.Mapping); return false;
            case Outcome.WaitForHold:
                _after(ButtonProcessor.HoldDelay, () =>
                {
                    Mapping? due;
                    lock (_lock) due = _processor.HoldDue(number, time);
                    if (due != null) Run(due);
                });
                return false;
            case Outcome.DragLock d: _out.Button(0, d.On); return false;
            case Outcome.LockHeld: return false;   // the left button stays down until the next press
            case Outcome.HoldScroll h: lock (_lock) _frozen = h.On; return false;
            case Outcome.HoldModifier m: SetMods(m.Mods, true); return false;
            case Outcome.ReleaseModifier m: SetMods(m.Mods, false); return false;
            case Outcome.SlowPointer s:
                lock (_lock) _slow = s.On;
                SlowChanged?.Invoke(s.On);
                return false;
            default: return false;   // swallow
        }
    }

    /// <summary>The mouse moved. Returns how far the pointer should move, or null to keep it still.</summary>
    public (int Dx, int Dy)? Move(double dx, double dy)
    {
        var outcomes = new List<Outcome>();
        double factor;
        bool frozen, autoClick = false;
        var delay = 0.0;
        lock (_lock)
        {
            // The speed is a setting of the mouse, so it stays when paused, as on a Mac.
            if (_enabled) for (var n = 0; n < 8; n++) if (_processor.IsHeld(n)) outcomes.Add(_processor.Drag(n, dx, dy));
            frozen = _frozen;
            factor = Config.Levels[_processor.Config.PointerLevel] * (_slow ? 0.25 : 1);
            if (AutoClickAllowed)
            {
                _autoClick.Moved(dx * factor, dy * factor, _clock());
                autoClick = !_autoClickWaiting;
                _autoClickWaiting = true;
                delay = _processor.Config.AutoClickDelay;
            }
        }
        if (autoClick) _after(delay, AutoClick);
        foreach (var o in outcomes)
        {
            if (o is Outcome.Run run) Run(run.Mapping);
            else if (o is Outcome.ScrollBy s) ScrollBy(s.Dx, s.Dy);
        }
        if (frozen) return null;
        lock (_lock)
        {
            _moveX += dx * factor; _moveY += dy * factor;
            var x = (int)Math.Truncate(_moveX); var y = (int)Math.Truncate(_moveY);
            _moveX -= x; _moveY -= y;
            return (x, y);
        }
    }

    /// <summary>Auto Click only clicks a pointer moved by this mouse, with no buttons held.</summary>
    private bool AutoClickAllowed => _enabled && _processor.Config.Has(Feature.autoClick) && !_processor.Paused && !_frozen && !_processor.AnyHeld;

    private void AutoClick()
    {
        double? next;
        lock (_lock)
        {
            if (!AutoClickAllowed) { _autoClick.Reset(); next = null; }
            else next = _autoClick.Check(_clock(), _processor.Config.AutoClickDelay);
            _autoClickWaiting = next > 0;
        }
        if (next == 0) { _out.Button(0, true); _out.Button(0, false); }
        else if (next is { } wait) _after(wait, AutoClick);
    }

    /// <summary>Moving the mouse while hold to scroll is held. Two wheel units per pixel is about one pixel of scrolling.</summary>
    private void ScrollBy(double dx, double dy) => _out.Wheel((int)Math.Round(dy * 2), (int)Math.Round(dx * 2));

    /// <summary>The wheel turned. Returns true if the event should reach apps unchanged.</summary>
    public bool Wheel(int vertical, int horizontal)
    {
        Config c; bool held, basic;
        lock (_lock)
        {
            c = _processor.Config; held = _processor.SecondaryHeld;
            basic = !_enabled || _processor.Paused;   // then only the wheel speed applies
        }
        if (basic) held = false;
        if (held && vertical != 0)
        {
            var up = vertical > 0;
            switch (c.HeldWheel)
            {
                case WheelMode.Volume: Tap(new Chord(up ? Key.VolumeUp : Key.VolumeDown)); return false;
                case WheelMode.Zoom: Tap(new Chord(up ? Key.Equal : Key.Minus, Mods.Ctrl)); return false;
                case WheelMode.Horizontal: (vertical, horizontal) = (0, -vertical); break;   // wheel up scrolls left, as on a Mac
            }
        }
        var changed = held && c.HeldWheel == WheelMode.Horizontal;
        var smooth = c.Has(Feature.smoothScroll) && !basic;
        if (c.Has(Feature.reverseScroll) && !basic) { vertical = -vertical; horizontal = -horizontal; changed = true; }
        var factor = Config.Levels[c.ScrollLevel];
        if (c.Has(Feature.smartScroll) && !basic && (vertical != 0 || horizontal != 0))
        {
            var time = _clock();
            var direction = Math.Sign(vertical) * 2 + Math.Sign(horizontal);
            lock (_lock)
            {
                if (direction == _lastWheelDirection) factor *= SmartScroll.Factor(time - _lastWheel);
                _lastWheel = time; _lastWheelDirection = direction;
            }
        }
        if (factor != 1 || smooth)
        {
            lock (_lock)
            {
                _wheelY = _wheelY * vertical < 0 ? 0 : _wheelY;   // a new direction starts fresh
                _wheelX = _wheelX * horizontal < 0 ? 0 : _wheelX;
                _wheelY += vertical * factor; _wheelX += horizontal * factor;
                vertical = (int)Math.Truncate(_wheelY); horizontal = (int)Math.Truncate(_wheelX);
                _wheelY -= vertical; _wheelX -= horizontal;
            }
            changed = true;
        }
        if (!changed) return true;
        if (smooth) _smooth.Add(vertical, horizontal);
        else if (vertical != 0 || horizontal != 0) _out.Wheel(vertical, horizontal);
        return false;
    }

    private void Run(Mapping m)
    {
        var def = Actions.Get(m.Action);
        switch (m.Kind)
        {
            case ActionKind.DoubleClick:
                for (var i = 0; i < 2; i++) { _out.Button(0, true); _out.Button(0, false); }
                break;
            case ActionKind.Key:
                foreach (var chord in def!.Keys) Tap(chord);
                break;
            case ActionKind.Macro:
                foreach (var stroke in m.Macro) if (MacKeys.ChordFor(stroke) is { Key: not Key.None } chord) Tap(chord);
                break;
            case ActionKind.Media: Tap(new Chord(def!.Media)); break;
            case ActionKind.Open: if (!string.IsNullOrEmpty(m.Path)) _out.Open(m.Path); break;
            case ActionKind.Shortcut: if (!string.IsNullOrWhiteSpace(m.Text)) _out.RunCommand(m.Text); break;
            case ActionKind.Text: if (!string.IsNullOrEmpty(m.Text)) _out.TypeText(m.Text); break;
            case ActionKind.Run: _out.RunCommand(def!.Command); break;
            case ActionKind.PointerSpeed: NextSpeed?.Invoke(); break;
        }
    }

    private static readonly (Mods Mod, Key Key)[] ModKeys = [(Mods.Ctrl, Key.Ctrl), (Mods.Alt, Key.Alt), (Mods.Shift, Key.Shift), (Mods.Super, Key.Super)];

    /// <summary>Presses a key with its modifiers. Modifiers a button is already holding stay down.</summary>
    private void Tap(Chord chord)
    {
        Mods already;
        lock (_lock) already = _heldMods;
        var extra = chord.Mods & ~already;
        foreach (var (mod, key) in ModKeys) if (extra.HasFlag(mod)) _out.Key(key, true);
        _out.Key(chord.Key, true);
        _out.Key(chord.Key, false);
        foreach (var (mod, key) in ModKeys.Reverse()) if (extra.HasFlag(mod)) _out.Key(key, false);
    }

    private void SetMods(Mods mods, bool down)
    {
        if (mods == Mods.None) return;
        lock (_lock) _heldMods = down ? _heldMods | mods : _heldMods & ~mods;
        foreach (var (mod, key) in down ? ModKeys : ModKeys.Reverse()) if (mods.HasFlag(mod)) _out.Key(key, down);
    }
}
