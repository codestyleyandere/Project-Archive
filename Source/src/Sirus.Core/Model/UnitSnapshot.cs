using System.Runtime.InteropServices;

namespace Sirus.Core.Model;

// These are application records, not a description of client memory.
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 12)]
public readonly record struct Aura
{
    public readonly int SpellId, Stacks, RemainingMs;

    public Aura(int spellId, int stacks, int remainingMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(spellId);
        ArgumentOutOfRangeException.ThrowIfNegative(stacks);
        ArgumentOutOfRangeException.ThrowIfNegative(remainingMs);
        (SpellId, Stacks, RemainingMs) = (spellId, stacks, remainingMs);
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 40)]
public readonly record struct UnitSnapshot
{
    public readonly WoWGuid Guid;
    public readonly Vec3 Position;
    public readonly float Facing;
    public readonly int Health, MaxHealth, Power, MaxPower;

    public UnitSnapshot(WoWGuid guid, Vec3 position, float facing, int health, int maxHealth,
        int power, int maxPower)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(health);
        ArgumentOutOfRangeException.ThrowIfNegative(power);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(health, maxHealth);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(power, maxPower);
        Guid = guid;
        Position = position;
        Facing = Heading.Normalize(facing);
        (Health, MaxHealth, Power, MaxPower) = (health, maxHealth, power, maxPower);
    }
}
