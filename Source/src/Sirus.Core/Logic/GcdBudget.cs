using Sirus.Core.Model;

namespace Sirus.Core.Logic;

public readonly record struct GcdBudget
{
    public long SampleMs { get; }
    public long AgeMs { get; }
    public int HorizonMs { get; }
    public int RemainingMs { get; }
    public bool IsFresh => HorizonMs > 0 && AgeMs is >= 0 and < 500;
    public bool WithinHorizon => IsFresh && RemainingMs <= HorizonMs;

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
