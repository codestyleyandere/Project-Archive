namespace Sirus.Core.Host;

/// <summary>Single-consumer state. Once fired, the next heartbeat rearms it.</summary>
internal sealed class Watchdog
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(500);
    private TimeSpan _last;
    public bool Fired { get; private set; }

    public void Beat(TimeSpan timestamp)
    {
        if (timestamp < _last)
            return;
        _last = timestamp;
        Fired = false;
    }

    public TimeSpan Remaining(TimeSpan now) =>
        TimeSpan.FromTicks(Math.Max(0, (Timeout - (now - _last)).Ticks));

    public bool Check(TimeSpan now)
    {
        if (Fired || Remaining(now) != TimeSpan.Zero)
            return false;
        Fired = true;
        return true;
    }
}
