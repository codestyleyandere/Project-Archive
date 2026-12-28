using ArduionoGamepad.Core.Logic.Pve;
using ArduionoGamepad.Rotations;
using Xunit;

namespace ArduionoGamepad.Tests;

// В проверках маршрутов исход задаётся отдельно от текста рекомендации.
internal static class DuelFixture
{
    // Возвращает условную победу с длительностью по числу действий.
    internal static EncounterOutcome Victory(Encounter encounter)
    {
        string suggestion = encounter.Attacked ? "Защита → Удар" : encounter.Boss ? "Прерывание → Удар" : "Удар";
        int effects = encounter.Attacked || encounter.Boss ? 2 : 1;
        return new(suggestion, 85, 0, effects, TimeSpan.FromMilliseconds(1500 * effects), "Победа в тесте");
    }
}

/// <summary>Проверки учебного боя, повторной оценки условий и ограничений награды.</summary>
public class TrainingDuelTests
{
    private static readonly RotationPreview Preview = new();
    private static readonly PveProfile Hunt = new("Кот", "Тень", "Упражнение");
    // Создаёт тестовое действие с известной величиной урона.
    private static Rule Hit(int damage) => new("Взмах", "1", Aim.Enemy, Group.All())
        { Training = new(TrainingKind.Damage, damage) };

    /// <summary>Один щит не уменьшает здоровье цели и не приносит наград.</summary>
    [Fact]
    public void ShieldAloneDoesNotLowerHealthOrGrantAnyRewards()
    {
        var onlyShield = new Rotation("Защита", [Rotation.Example.Rules[0] with { When = Group.All() }]);
        var sample = new CombatSample { Attacked = true };
        var duel = TrainingDuel.Play(Preview, onlyShield, sample);
        Assert.False(duel.Defeated);
        Assert.Equal(1, duel.Applied);
        Assert.Equal(sample.TargetHealth, duel.Final.TargetHealth);
        Assert.False(duel.Final.Attacked);
        Assert.True(sample.Attacked);
        var run = PveSession.Training(Hunt, _ => new("Защита", sample.TargetHealth, duel.Final.TargetHealth,
            duel.Applied, duel.Duration, duel.Reason));
        run.PlayToDecision();
        Assert.Contains("победы нет", run.Current);
        Assert.Equal(0, run.Kills + run.Defenses + run.Loot + run.Skinned + run.Leather);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), run.Report!.Totals.CombatTime);
        Assert.Equal(1, run.Report.Totals.AppliedEffects);
    }

    /// <summary>Название подсказки само по себе не задаёт урон.</summary>
    [Fact]
    public void SuggestionEvenNamedLikeExampleDoesNotMeanDamage()
    {
        var oldRule = new Rule("Обычная атака", "3", Aim.Enemy, Group.All());
        var duel = TrainingDuel.Play(Preview, new("Одна цель", [oldRule]), new());
        Assert.False(duel.Defeated);
        Assert.False(Assert.Single(duel.Steps).Applied);
        Assert.Equal(TimeSpan.Zero, duel.Duration);
        var run = new PveSession(Hunt, _ => "Обычная атака");
        run.PlayToDecision();
        Assert.Equal(0, run.Kills + run.Loot + run.Leather);
        Assert.Equal(0, run.AppliedEffects);
    }

    /// <summary>Минимальный урон ограничен по числу шагов, погибшая цель не даёт победы.</summary>
    [Fact]
    public void OneDamagePerHitHasAFiniteBoundAndCannotDefeatAnAlreadyDeadTarget()
    {
        var rotation = new Rotation("Долгий бой", [Hit(1)]);
        var original = new CombatSample { TargetHealth = 100 };
        var duel = TrainingDuel.Play(Preview, rotation, original);
        Assert.True(duel.Defeated);
        Assert.Equal(100, duel.Applied);
        Assert.Equal(150, duel.Duration.TotalSeconds);
        Assert.Equal(100, original.TargetHealth);
        var repeat = TrainingDuel.Play(Preview, rotation, duel.Final);
        Assert.False(repeat.Defeated);
        Assert.Empty(repeat.Steps);
        Assert.False(TrainingDuel.Play(Preview, rotation, original with { Target = TargetKind.Ally }).Defeated);
    }

    /// <summary>Условия проверяются после каждого эффекта, совет не расходует время.</summary>
    [Fact]
    public void ConditionsAreCheckedAgainAfterEachEffectAndAdviceDoesNotConsumeTime()
    {
        var first = Hit(60) with { When = Group.All(new Test(Metric.TargetHealth, Compare.Greater, 50)) };
        var rotation = new Rotation("Два действия", [first, new("Результат неизвестен", "2", Aim.Enemy, Group.All())]);
        var duel = TrainingDuel.Play(Preview, rotation, new());
        Assert.False(duel.Defeated);
        Assert.Equal(25, duel.Final.TargetHealth);
        Assert.Equal(2, duel.Steps.Length);
        Assert.Equal(1, duel.Applied);
        Assert.Equal(1.5, duel.Duration.TotalSeconds);
        Assert.True(TrainingDuel.Play(Preview, rotation.Set(1, Hit(25)), new()).Defeated);
    }

    /// <summary>Эффекты имеют определённое назначение и допустимые цели.</summary>
    [Fact]
    public void EachKnownEffectHasAPurposeAndInvalidTargetsAreRejected()
    {
        var sample = new CombatSample { Attacked = true, Interruptible = true };
        var duel = TrainingDuel.Play(Preview, Rotation.Example, sample);
        Assert.Equal(["Защита", "Прерывание", "Обычная атака"], duel.Steps.Select(s => s.Ability));
        Assert.Equal([85, 85, 0], duel.Steps.Select(s => s.Health));
        Assert.Equal(4.5, duel.Duration.TotalSeconds);
        Assert.True(duel.Defeated);
        Assert.True(sample.Ready("Защита"));
        Assert.True(sample.Interruptible);
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(Hit(0)));
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(Hit(101)));
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(Hit(1) with { Aim = Aim.Ally }));
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(Hit(1) with { Training = new(TrainingKind.Guard) }));
        Assert.Throws<InvalidDataException>(() => RotationValidation.Check(Hit(1) with { Training = new(TrainingKind.Interrupt, 1) }));
    }

    /// <summary>Незавершённый бой не продвигает задание и прохождение подземелья.</summary>
    [Fact]
    public void IncompleteDuelGrantsNoQuestCreditAndNoDungeonProgress()
    {
        static EncounterOutcome Wait(Encounter _) => new("Заслон", 85, 85, 1, TimeSpan.FromSeconds(1.5), "Остался жив");
        var quest = PveSession.Training(QuestTests.Plan(), Wait);
        quest.PlayToDecision();
        Assert.Contains("победы нет", quest.Current);
        Assert.Equal(0, quest.Book.Wolves + quest.QuestsCompleted + quest.Experience);
        var dungeon = PveSession.Training(Hunt with
        {
            Mode = PveMode.Dungeon,
            Dungeon = new() { AutoAccept = true, RouteExample = DungeonExample.Series }
        }, Wait);
        dungeon.PlayToDecision();
        Assert.Contains("победы нет", dungeon.Current);
        Assert.Equal(0, dungeon.CompletedTrips);
    }

    /// <summary>Повтор того же боя не добавляет награду и время.</summary>
    [Fact]
    public void DuplicateEncounterDoesNotPayTwiceOrChargeExtraTime()
    {
        var run = PveSession.Training(Hunt with { Hunt = new() { HuntExample = HuntExample.TwoWolves } },
            DuelFixture.Victory);
        run.PlayToDecision();
        Assert.Equal(2, run.Kills);
        Assert.Equal(1, run.Defenses);
        Assert.Equal(3, run.Loot);
        Assert.Equal(3, run.Skinned);
        Assert.Equal(4, run.AppliedEffects);
        Assert.Equal(TimeSpan.FromSeconds(6), run.CombatTime);
    }
}
