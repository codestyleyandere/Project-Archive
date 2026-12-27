namespace Sirus.Core.Host;

/// <summary>Absolute deadlines prevent a slow iteration from shifting every following tick.</summary>
public sealed class LoopClock(TimeProvider time)
{
    public const int Frequency = 30;
    private readonly long _start = time.GetTimestamp();

    internal static TimeSpan NextDeadline(TimeSpan elapsed)
    {
        long next = checked(elapsed.Ticks * Frequency / TimeSpan.TicksPerSecond + 1);
        return TimeSpan.FromTicks(checked(next * TimeSpan.TicksPerSecond + Frequency - 1) / Frequency);
    }

    public async ValueTask WaitAsync(CancellationToken ct)
    {
        var deadline = NextDeadline(time.GetElapsedTime(_start));
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var remaining = deadline - time.GetElapsedTime(_start);
            if (remaining <= TimeSpan.Zero)
                return;
            // Win32 timers may round a fractional millisecond down.
            var delay = TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds));
            await Task.Delay(delay, time, ct).ConfigureAwait(false);
        }
    }
}
