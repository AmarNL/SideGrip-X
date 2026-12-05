namespace SideGripX.Core;

/// <summary>Decides when Auto Click clicks: once, after the pointer has moved and then stayed still. No system calls, so it can be tested alone.</summary>
public sealed class AutoClicker
{
    /// <summary>Smaller movements, such as a hand resting on the mouse, don't count.</summary>
    public const double MinDistance = 5;

    private double _distance, _lastMove;

    public void Moved(double dx, double dy, double time)
    {
        _distance += Math.Sqrt(dx * dx + dy * dy);
        _lastMove = time;
    }

    /// <summary>A button was pressed, or Auto Click shouldn't click for the movement so far.</summary>
    public void Reset() => _distance = 0;

    /// <summary>Null: nothing to do. Zero: click now. Otherwise: look again after this many seconds.</summary>
    public double? Check(double time, double delay)
    {
        if (_distance < MinDistance) return null;
        var wait = _lastMove + delay - time;
        if (wait > 0.001) return wait;
        _distance = 0;
        return 0;
    }
}

public static class SmartScroll
{
    /// <summary>Wheel clicks closer together than this move further.</summary>
    public const double Fast = 0.1, Most = 4;

    /// <summary>How much further one wheel click scrolls, from the seconds since the one before it.</summary>
    public static double Factor(double seconds) => seconds >= Fast || seconds <= 0 ? 1 : Math.Min(Most, Fast / seconds);
}
