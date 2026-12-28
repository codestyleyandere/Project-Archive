using ArduionoGamepad.Core.Memory;
using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Readers;

/// <summary>Контракт поставщика состояния. Отсутствие данных не является пустым игровым миром.</summary>
public interface IWorldReader
{
    /// <summary>Успех означает, что вызывающий код может использовать переданный снимок.</summary>
    bool TryRead(out WorldSnapshot snapshot);
}

/// <summary>Заглушка первого этапа проверяет каталог без догадок о неизвестной структуре данных.</summary>
public sealed class WorldReader(OffsetsResolver resolver, ProcessMemory module) : IWorldReader
{
    /// <summary>Незавершённый источник не выдаёт учебное состояние за сведения клиента.</summary>
    public bool TryRead(out WorldSnapshot snapshot)
    {
        snapshot = null!;
        if (!module.IsAlive)
            return false;
        foreach (string name in resolver.Names)
            resolver.Resolve(name, module);

        // Совпадения одного шаблона недостаточно для достоверного снимка.
        return false;
    }
}

/// <summary>Заданный локальный пример работает независимо от каталога смещений.</summary>
public sealed class SimulatedWorldReader(WorldSnapshot sample, TimeProvider clock) : IWorldReader
{
    /// <summary>Возвращает заданный учебный пример с отметкой часов теста.</summary>
    public bool TryRead(out WorldSnapshot snapshot)
    {
        snapshot = sample with { TimestampMs = clock.GetUtcNow().ToUnixTimeMilliseconds() };
        return true;
    }
}
