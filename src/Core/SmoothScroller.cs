namespace SideGripX.Core;

/// <summary>Spreads each wheel click over several small movements. Units are the system's wheel units.</summary>
public sealed class SmoothScroller(Action<int, int> send) : IDisposable   // vertical, horizontal
{
    private readonly object _lock = new();
    private double _y, _x;
    private Timer? _timer;

    /// <summary>The next movement: quick at first, then easing out. Never zero while a whole unit is left.</summary>
    public static int Step(double left)
    {
        if (Math.Abs(left) < 1) return 0;
        var size = Math.Round(Math.Max(1, Math.Abs(left) * 0.2));
        return (int)(left < 0 ? -size : size);
    }

    public void Add(double y, double x)
    {
        lock (_lock)
        {
            // Changing direction should respond at once, not finish the old scroll first.
            _y = _y * y < 0 ? y : _y + y;
            _x = _x * x < 0 ? x : _x + x;
            _timer ??= new Timer(_ => Tick(), null, 0, 8);
        }
    }

    private void Tick()
    {
        int y, x;
        lock (_lock)
        {
            y = Step(_y); x = Step(_x);
            if (y == 0 && x == 0)
            {
                _timer?.Dispose();
                _timer = null;
                _y = _x = 0;
                return;
            }
            _y -= y; _x -= x;
        }
        send(y, x);
    }

    public void Dispose() { lock (_lock) { _timer?.Dispose(); _timer = null; } }
}
