using System.Runtime.InteropServices;

namespace ArduionoGamepad.Core.Model;

// Структуры описывают записи программы. По ним нельзя судить об устройстве клиента.
/// <summary>Учебная запись об эффекте. Единицы длительности и порядок полей общие для всего стенда.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 12)]
public readonly record struct Aura
{
    /// <summary>Идентификатор эффекта, число наложений и остаток времени в миллисекундах.</summary>
    public readonly int SpellId, Stacks, RemainingMs;

    /// <summary>Принимает положительный номер и неотрицательные значения стаков и времени.</summary>
    public Aura(int spellId, int stacks, int remainingMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(spellId);
        ArgumentOutOfRangeException.ThrowIfNegative(stacks);
        ArgumentOutOfRangeException.ThrowIfNegative(remainingMs);
        (SpellId, Stacks, RemainingMs) = (spellId, stacks, remainingMs);
    }
}

/// <summary>Значения объекта, которые тесты передают одним согласованным снимком.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 40)]
public readonly record struct UnitSnapshot
{
    /// <summary>Идентификатор внутри модели.</summary>
    public readonly WoWGuid Guid;
    /// <summary>Положение на момент получения снимка.</summary>
    public readonly Vec3 Position;
    /// <summary>Направление в радианах после нормализации.</summary>
    public readonly float Facing;
    /// <summary>Текущие и максимальные значения здоровья и ресурса в единицах модели.</summary>
    public readonly int Health, MaxHealth, Power, MaxPower;

    /// <summary>Сверяет значения с максимумами и приводит угол к принятому диапазону.</summary>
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
