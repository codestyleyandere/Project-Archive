using ArduionoGamepad.Rotations;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Сохранение независимых сравнений двух ротаций и разбор причин расхождений.</summary>
public sealed class ComparisonTests : IDisposable
{
    private readonly string _directory = Path.Combine(AppContext.BaseDirectory, $"comparison-{Guid.NewGuid():N}");
    // Путь к каталогу наборов в тестовой папке.
    private string FileName => Path.Combine(_directory, "comparisons.json");
    // Повторное открытие позволяет проверить сохранение между запусками.
    private ComparisonStore Store => new(_directory);
    private static readonly RotationPreview Engine = new();

    /// <summary>Профили хранят свои копии ротаций, сигналы и порядок шагов.</summary>
    [Fact]
    public void ProfilesKeepTheirOwnFrozenVersionsAllSignalsAndOrder()
    {
        var store = Store;
        var start = store.Load("Дара", "Свет");
        Assert.False(Directory.Exists(_directory));
        var effect = new EffectId(Unit.Ally, true, "Метка");
        var sample = new CombatSample
        {
            Health = 72, TargetHealth = 10, AllyHealth = 18, Primary = 65, Secondary = 4,
            Enemies = 3, Distance = 7.1m, Target = TargetKind.Boss, Attacked = true,
            Interruptible = false, InCombat = false
        }.WithAbility("Защита", false).WithEffect(effect, new(2, 4.5m));
        var frozen = Rotation.Example;
        store.Save("Дара", "Свет", start.Append(sample).Append(new()) with { Baseline = frozen });
        var other = store.Load("Дара", "Тьма");
        Assert.Empty(other.Samples);
        Assert.Null(other.Baseline);
        store.Save("Дара", "Тьма", other.Append(new CombatSample { Health = 5 }));
        Assert.Empty(Store.Load("Лис", "Свет").Samples);
        var after = Store.Load("ДАРА", "свет");
        Assert.Equal(2, after.Samples.Length);
        var copy = after.Samples[0];
        Assert.False(copy.Ready("ЗАЩИТА"));
        Assert.True(copy.Ready("Прерывание"));
        Assert.Equal(new SampleEffect(2, 4.5m), copy.Effect(effect with { Name = "метка" }));
        Assert.Null(copy.Effect(effect with { Unit = Unit.Target }));
        Assert.Equal(72, copy.Health);
        Assert.Equal(10, copy.TargetHealth);
        Assert.Equal(18, copy.AllyHealth);
        Assert.Equal(65, copy.Primary);
        Assert.Equal(4, copy.Secondary);
        Assert.Equal(3, copy.Enemies);
        Assert.Equal(7.1m, copy.Distance);
        Assert.True(copy.Attacked);
        Assert.False(copy.Interruptible);
        Assert.False(copy.InCombat);
        Assert.Equal(TargetKind.Boss, copy.Target);
        Assert.Equal(30, after.Samples[1].Health);
        Assert.Equal(100, after.Baseline!.Rules[2].Training!.Damage);
        Assert.Equal(5, Store.Load("Дара", "Тьма").Samples.Single().Health);
        Assert.Single(Directory.GetFiles(_directory));
    }

    /// <summary>Устаревшее или неверное изменение не заменяет набор.</summary>
    [Fact]
    public void StaleOrInvalidChangesCannotReplaceASet()
    {
        var a = Store;
        var b = Store;
        var original = a.Load("Имя", "Роль");
        b.Load("Имя", "Роль");
        a.Save("Имя", "Роль", original.Append(new()));
        byte[] expected = File.ReadAllBytes(FileName);
        Assert.Throws<IOException>(() => b.Save("Имя", "Роль", original));
        Assert.Throws<InvalidDataException>(() => a.Save("Имя", "Роль", new([new() { Health = 101 }])));
        Assert.Throws<InvalidDataException>(() => a.Save("Имя", "Роль",
            new([new CombatSample().WithAbility(" ", false)])));
        Assert.Equal(expected, File.ReadAllBytes(FileName));
        var full = new ComparisonSet([.. Enumerable.Repeat(new CombatSample(), ComparisonSet.Limit)]);
        Assert.Throws<InvalidDataException>(() => full.Append(new()));
        Assert.Single(Directory.GetFiles(_directory));
    }

    /// <summary>Потерянные и неверные данные не заполняются примерами.</summary>
    [Theory]
    [InlineData("\"health\":30,", "")]
    [InlineData("\"health\":30", "\"health\":110")]
    [InlineData("\"unavailable\":[]", "\"unavailable\":[\"Свет\",\"СВЕТ\"]")]
    [InlineData("\"version\":1", "\"version\":22")]
    [InlineData("\"effects\":[]", "\"effects\":[null]")]
    public void MissingAndMalformedValuesAreNeverReplacedWithDemoDefaults(string valid, string invalid)
    {
        var store = Store;
        var start = store.Load("Имя", "Роль");
        store.Save("Имя", "Роль", start.Append(new()));
        string original = File.ReadAllText(FileName);
        Assert.Contains(valid, original);
        string damaged = original.Replace(valid, invalid);
        File.WriteAllText(FileName, damaged);
        Assert.Throws<InvalidDataException>(() => Store.Load("Имя", "Роль"));
        Assert.Equal(damaged, File.ReadAllText(FileName));
        Assert.Equal("Одна цель", new RotationStore(_directory).Load("Имя").Profile.Active!.Name);
    }

    /// <summary>Перестановка влияет на шаги с двумя подходящими действиями.</summary>
    [Fact]
    public void ReorderingChangesOnlyTheStepsWhereBothAbilitiesAreAllowed()
    {
        var a = Rotation.Example;
        var b = a.Move(1, 0);
        var sample = new CombatSample();
        var result = RotationComparison.Run(Engine, a, b, [sample, sample.WithAbility("Защита", false),
            sample with { Attacked = true, Interruptible = false }, sample]);
        Assert.Equal("Защита", result[0].Left.Choice.Next);
        Assert.Equal("Прерывание", result[0].Right.Choice.Next);
        Assert.Contains("выше выбрано", result[0].Difference);
        Assert.Equal("Прерывание", result[1].Left.Choice.Next);
        Assert.Equal(result[1].Left.Choice.Next, result[1].Right.Choice.Next);
        Assert.Contains("позиция", result[1].Difference);
        Assert.Equal("Защита", result[2].Right.Choice.Next);
        Assert.Same(sample, result[3].Sample);
        Assert.Equal(result[0].Difference, result[3].Difference);
        Assert.True(sample.Ready("Защита"));
        Assert.Equal(85, sample.TargetHealth);
    }

    /// <summary>Одинаковое первое действие может изменить длительность и второй выбор.</summary>
    [Fact]
    public void SameFirstActionCanLeadToDifferentTimeAndASecondActionDifference()
    {
        var baseVersion = Rotation.Example;
        var changed = baseVersion.Set(2, baseVersion.Rules[2] with { Training = new(TrainingKind.Damage, 45) });
        var sample = new CombatSample { Interruptible = false };
        var result = RotationComparison.Run(Engine, baseVersion, changed, [sample]).Single();
        Assert.Equal(result.Left.Choice.Next, result.Right.Choice.Next);
        Assert.Contains("действии 2", result.Difference);
        Assert.Equal(3, result.Left.Duel.Duration.TotalSeconds);
        Assert.Equal(4.5, result.Right.Duel.Duration.TotalSeconds);
        Assert.False(RotationComparison.Run(Engine, changed, changed, [sample]).Single().Changed);
    }

    /// <summary>Различаются отключение, невыполнение условия и недоступность действия.</summary>
    [Fact]
    public void DisabledRuleMissingConditionAndUnavailableActionHaveDifferentExplanations()
    {
        var a = new Rotation("А", [new("Вспышка", "1", Aim.Enemy, Group.All())]);
        var b = a.Set(0, a.Rules[0] with { Enabled = false });
        var c = a.Set(0, a.Rules[0] with { When = Group.All(new Test(Metric.Primary, Compare.Greater, 80)) });
        var sample = new CombatSample();
        StepComparison CompareWith(Rotation other) => RotationComparison.Run(Engine, a, other, [sample]).Single();
        Assert.Contains("выключено", CompareWith(b).Difference);
        Assert.Contains("сейчас 70%", CompareWith(c).Difference);
        Assert.Contains("отсутствует", CompareWith(new("Г", [])).Difference);
        var waiting = RotationComparison.Run(Engine, a, b, [sample.WithAbility("Вспышка", false)]).Single();
        Assert.Null(waiting.Left.Choice.Selected);
        Assert.Equal(Verdict.Unavailable, waiting.Left.Choice.Decisions[0].Verdict);
        Assert.Null(waiting.Difference);
        Assert.Equal(TimeSpan.Zero, waiting.Right.Duel.Duration);
    }

    /// <summary>Удаляет временные версии сравнений.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
