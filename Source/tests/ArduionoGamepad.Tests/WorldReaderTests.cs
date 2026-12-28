using ArduionoGamepad.Core.Memory;
using ArduionoGamepad.Core.Model;
using ArduionoGamepad.Core.Readers;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Общие образцы состояния для автономных проверок.</summary>
internal static class Samples
{
    /// <summary>Создаёт исходный снимок с известными тестовыми значениями.</summary>
    public static WorldSnapshot Snapshot(IReadOnlyList<Aura>? auras = null,
        IReadOnlyDictionary<int, int>? cooldowns = null) =>
        new(new WoWGuid(1), new Vec3(1, 2, 3), 0, 82, 100, 50, 100, new WoWGuid(2),
            true, 2, false, 0, false, auras ?? [], cooldowns ?? new Dictionary<int, int>(), 100);
}

/// <summary>Проверка разделения учебных данных и недоступного источника.</summary>
public sealed class WorldReaderTests
{
    /// <summary>При создании и копировании снимок получает собственные коллекции.</summary>
    [Fact]
    public void SnapshotOwnsItsCollectionsOnConstructionAndCopy()
    {
        var auras = new List<Aura> { new(11, 1, 150) };
        var cooldowns = new Dictionary<int, int> { [7] = 250 };
        var original = Samples.Snapshot(auras, cooldowns);
        var updated = original with { Auras = auras, CooldownsMs = cooldowns, Facing = MathF.Tau + 1 };
        auras.Clear();
        cooldowns[7] = 1000;
        foreach (var snapshot in new[] { original, updated })
        {
            Assert.Single(snapshot.Auras);
            Assert.Equal(250, snapshot.CooldownsMs[7]);
            Assert.Throws<NotSupportedException>(() => ((IList<Aura>)snapshot.Auras).Clear());
        }
        Assert.Equal(0, original.Facing);
        Assert.Equal(1f, updated.Facing, 5);
        Assert.Throws<ArgumentOutOfRangeException>(() => original with { Facing = float.NaN });
    }

    /// <summary>Ошибка каталога видна вызывающему коду без подстановки примера.</summary>
    [Fact]
    public void ResolverFailureIsNotSuppressedOrReplacedByDemoData()
    {
        using var memory = new ProcessMemory([1, 2, 3]);
        var resolver = OffsetsResolver.Parse([
            "| Имя | Сигнатура | Размер | Поля | Уверенность | Статус | Дата |",
            "|---|---|---|---|---|---|---|",
            "| Sample | TBD | 1 | — | — | TBD | — |"
        ]);
        IWorldReader reader = new WorldReader(resolver, memory);
        var ex = Assert.Throws<OffsetMissingException>(() => reader.TryRead(out _));
        Assert.Equal("Sample", ex.EntryName);
        memory.Dispose();
        Assert.False(reader.TryRead(out var unavailable));
        Assert.Null(unavailable);
    }

    /// <summary>Совпадение данных само по себе не даёт готового состояния.</summary>
    [Fact]
    public void FindingBytesCannotSubstituteForInterpretingAWorld()
    {
        using var memory = new ProcessMemory([7]);
        var resolver = OffsetsResolver.Parse([
            "| Имя | Сигнатура | Размер | Поля | Уверенность | Статус | Дата |",
            "|---|---|---|---|---|---|---|",
            "| Sample | 07 | 1 | — | — | VERIFIED | — |"
        ]);
        Assert.False(new WorldReader(resolver, memory).TryRead(out var snapshot));
        Assert.Null(snapshot);
    }

    /// <summary>Только явно выбранный имитатор возвращает образец с отметкой времени.</summary>
    [Fact]
    public void OnlyTheExplicitSimulatorReturnsAStampedSample()
    {
        var original = Samples.Snapshot();
        IWorldReader demo = new SimulatedWorldReader(original, new FixedTime());
        Assert.True(demo.TryRead(out var snapshot));
        Assert.Equal(123456, snapshot.TimestampMs);
        Assert.Equal(100, original.TimestampMs);
        Assert.NotSame(original, snapshot);
    }

    /// <summary>Поставщик постоянного времени для проверки метки.</summary>
    private sealed class FixedTime : TimeProvider
    {
        /// <summary>Возвращает одно и то же время во всех вызовах теста.</summary>
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(123456);
    }
}
