using System.Collections.Frozen;

namespace ArduionoGamepad.Core.Model;

// Неизменяемое состояние локального стенда. Коллекции копируются, чтобы другой поток не изменил их после передачи.

/// <summary>Данные одного такта стенда. Время и остатки восстановления заданы в миллисекундах.</summary>
public sealed record WorldSnapshot(
    WoWGuid PlayerGuid, Vec3 Position, float Facing,
    int Health, int MaxHealth, int Power, int MaxPower,
    WoWGuid TargetGuid, bool TargetInRange, float TargetDistance,
    bool GcdActive, int GcdRemainingMs, bool IsCasting,
    IReadOnlyList<Aura> Auras, IReadOnlyDictionary<int, int> CooldownsMs,
    long TimestampMs)
{
    // Копия нужна и в конструкторе, и при создании изменённой записи через with.
    private readonly IReadOnlyList<Aura> _auras = Freeze(Auras);
    private readonly IReadOnlyDictionary<int, int> _cooldowns = CooldownsMs.ToFrozenDictionary();
    private readonly float _facing = Heading.Normalize(Facing);

    /// <summary>Защищённый от внешних правок список эффектов этого снимка.</summary>
    public IReadOnlyList<Aura> Auras
    {
        get => _auras;
        init => _auras = Freeze(value);
    }

    /// <summary>Неизменяемый словарь оставшегося времени по идентификатору способности.</summary>
    public IReadOnlyDictionary<int, int> CooldownsMs
    {
        get => _cooldowns;
        init => _cooldowns = value.ToFrozenDictionary();
    }

    /// <summary>Угол в радианах. Нормализация действует и при создании изменённой копии.</summary>
    public float Facing
    {
        get => _facing;
        init => _facing = Heading.Normalize(value);
    }

    // Копия разрывает связь с исходным массивом, который вызывающий код может изменить.
    private static IReadOnlyList<Aura> Freeze(IReadOnlyList<Aura> source) =>
        Array.AsReadOnly(source.ToArray());
}
