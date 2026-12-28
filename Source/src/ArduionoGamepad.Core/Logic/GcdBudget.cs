using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Logic;

// Проверяет возраст учебного снимка и оставшееся время общего восстановления в миллисекундах.

/// <summary>Проверка времени общего восстановления на одном тестовом снимке.</summary>
public readonly record struct GcdBudget
{
    /// <summary>Отметка исходного снимка на шкале стенда.</summary>
    public long SampleMs { get; }
    /// <summary>Разность между временем проверки и отметкой снимка в миллисекундах.</summary>
    public long AgeMs { get; }
    /// <summary>Длина проверяемого интервала в миллисекундах.</summary>
    public int HorizonMs { get; }
    /// <summary>Остаток с учётом прошедшего времени. Нижняя граница равна нулю.</summary>
    public int RemainingMs { get; }
    /// <summary>Истина для инициализированной оценки по снимку младше 500 мс без сдвига в будущее.</summary>
    public bool IsFresh => HorizonMs > 0 && AgeMs is >= 0 and < 500;
    /// <summary>Остаток укладывается в интервал и данные ещё пригодны для проверки.</summary>
    public bool WithinHorizon => IsFresh && RemainingMs <= HorizonMs;

    /// <summary>Проверяет значения времени и рассчитывает остаток без изменения переданного снимка.</summary>
    public GcdBudget(WorldSnapshot snapshot, long nowMs, int horizonMs = 1250)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (horizonMs is < 1000 or > 1500)
            throw new ArgumentOutOfRangeException(nameof(horizonMs));
        ArgumentOutOfRangeException.ThrowIfNegative(snapshot.GcdRemainingMs);
        ArgumentOutOfRangeException.ThrowIfNegative(snapshot.TimestampMs);
        ArgumentOutOfRangeException.ThrowIfNegative(nowMs);

        SampleMs = snapshot.TimestampMs;
        AgeMs = nowMs - SampleMs;
        HorizonMs = horizonMs;
        RemainingMs = (int)Math.Max(0L, snapshot.GcdRemainingMs - Math.Max(0L, AgeMs));
    }
}
