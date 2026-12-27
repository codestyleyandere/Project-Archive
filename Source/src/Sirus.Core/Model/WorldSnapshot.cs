using System.Collections.Frozen;

namespace Sirus.Core.Model;

public sealed record WorldSnapshot(
    WoWGuid PlayerGuid, Vec3 Position, float Facing,
    int Health, int MaxHealth, int Power, int MaxPower,
    WoWGuid TargetGuid, bool TargetInRange, float TargetDistance,
    bool GcdActive, int GcdRemainingMs, bool IsCasting,
    IReadOnlyList<Aura> Auras, IReadOnlyDictionary<int, int> CooldownsMs,
    long TimestampMs)
{
    // Defensive copies must cover both construction and 'with' expressions.
    private readonly IReadOnlyList<Aura> _auras = Freeze(Auras);
    private readonly IReadOnlyDictionary<int, int> _cooldowns = CooldownsMs.ToFrozenDictionary();
    private readonly float _facing = Heading.Normalize(Facing);

    public IReadOnlyList<Aura> Auras
    {
        get => _auras;
        init => _auras = Freeze(value);
    }

    public IReadOnlyDictionary<int, int> CooldownsMs
    {
        get => _cooldowns;
        init => _cooldowns = value.ToFrozenDictionary();
    }

    public float Facing
    {
        get => _facing;
        init => _facing = Heading.Normalize(value);
    }

    private static IReadOnlyList<Aura> Freeze(IReadOnlyList<Aura> source) =>
        Array.AsReadOnly(source.ToArray());
}
