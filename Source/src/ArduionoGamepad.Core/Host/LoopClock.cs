namespace ArduionoGamepad.Core.Host;

/// <summary>Считает сроки от начала сеанса. Один медленный шаг не сдвигает все последующие.</summary>
public sealed class LoopClock(TimeProvider time)
{
    /// <summary>Проектное число тактов стенда в секунду.</summary>
    public const int Frequency = 30;
    private readonly long _start = time.GetTimestamp();

    // Считаем следующую границу от общего старта, чтобы задержки отдельных тактов не складывались.
    internal static TimeSpan NextDeadline(TimeSpan elapsed)
    {
        long next = checked(elapsed.Ticks * Frequency / TimeSpan.TicksPerSecond + 1);
        return TimeSpan.FromTicks(checked(next * TimeSpan.TicksPerSecond + Frequency - 1) / Frequency);
    }

    /// <summary>Ожидает ближайшую границу с поддержкой отмены и заменяемых часов.</summary>
    public async ValueTask WaitAsync(CancellationToken ct)
    {
        var deadline = NextDeadline(time.GetElapsedTime(_start));
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var remaining = deadline - time.GetElapsedTime(_start);
            if (remaining <= TimeSpan.Zero)
                return;
            // Таймер Windows может округлить дробное число миллисекунд вниз.
            var delay = TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds));
            await Task.Delay(delay, time, ct).ConfigureAwait(false);
        }
    }
}
