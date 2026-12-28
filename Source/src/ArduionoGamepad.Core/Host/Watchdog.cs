namespace ArduionoGamepad.Core.Host;

/// <summary>Таймер контролирует один потребитель. После срабатывания новый сигнал снова запускает отсчёт.</summary>
internal sealed class Watchdog
{
    /// <summary>Допустимый перерыв между подтверждениями готовности стенда.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(500);
    private TimeSpan _last;
    /// <summary>Показывает, что текущий пропуск уже обработан.</summary>
    public bool Fired { get; private set; }

    /// <summary>Отмечает новое подтверждение. Запоздавшая отметка не сбрасывает предупреждение.</summary>
    public void Beat(TimeSpan timestamp)
    {
        if (timestamp < _last)
            return;
        _last = timestamp;
        Fired = false;
    }

    /// <summary>Возвращает неотрицательное время до ближайшей проверки.</summary>
    public TimeSpan Remaining(TimeSpan now) =>
        TimeSpan.FromTicks(Math.Max(0, (Timeout - (now - _last)).Ticks));

    /// <summary>Возвращает истину один раз за период отсутствия подтверждений.</summary>
    public bool Check(TimeSpan now)
    {
        if (Fired || Remaining(now) != TimeSpan.Zero)
            return false;
        Fired = true;
        return true;
    }
}
