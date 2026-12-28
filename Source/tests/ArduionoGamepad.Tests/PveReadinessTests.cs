using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Предупреждения до запуска учебного режима без изменения профиля.</summary>
public class PveReadinessTests
{
    // Задаёт общий исходный профиль выбранного режима.
    private static PveProfile Profile(PveMode mode) => new("Ясень", "Свет", "Пример") { Mode = mode };
    // Проверяет план с необязательным сохранённым прогрессом.
    private static PveReadiness Preview(PveProfile plan, QuestProgress? saved = null) =>
        PveReadiness.Inspect(plan, RuleAvailability.Ready, saved);

    /// <summary>Недостижимая цель объясняется, короткий пример остаётся доступным.</summary>
    [Fact]
    public void AnUnreachableGoalExplainsTheLimitAndStillAllowsTheShortExample()
    {
        var plan = Profile(PveMode.Quest) with { Quest = new() { Target = 80 } };
        var result = Preview(plan);
        Assert.Equal(ReadinessState.Missing, result.State);
        Assert.True(result.CanStart);
        var note = Assert.Single(result.Notices);
        Assert.Contains("80", note.Message);
        Assert.Contains("максимум 40", note.Message);
        Assert.Contains(plan.Quest.Story.Second, note.Message);
        Assert.Equal(80, plan.Quest.Target);
        var completed = new QuestProgress { FirstDone = true, SecondDone = true, Level = 40 };
        Assert.Contains("0 опыта", Preview(plan, completed).Scope);
        var manual = plan with { Quest = plan.Quest with { Example = QuestExample.HandedIn } };
        Assert.Contains("максимум 39", Assert.Single(Preview(manual).Notices).Message);
        Assert.Contains("максимум 40", Assert.Single(Preview(manual, new() { Xp = 400 }).Notices).Message);
    }

    /// <summary>Достаточно одного разрешённого вида, исключение всех вызывает конфликт.</summary>
    [Theory]
    [InlineData(PveMode.Hunt)]
    [InlineData(PveMode.Skin)]
    public void AllSpeciesExcludedIsAConflictButOneUsableSpeciesIsEnough(PveMode mode)
    {
        var plan = Profile(mode) with { Hunt = new() { Species = " Волк; волк ", Exclude = "Рысь, ВОЛК" } };
        var blocked = Preview(plan);
        Assert.False(blocked.CanStart);
        Assert.Equal(ReadinessState.Conflict, blocked.State);
        Assert.Equal(PveCorrection.Exclusions, Assert.Single(blocked.Notices).Correction);
        Assert.True(Preview(plan with { Hunt = plan.Hunt with { Species = "Волк, Кабан" } }).CanStart);
        Assert.Equal("Рысь, ВОЛК", plan.Hunt.Exclude);
    }

    /// <summary>Все конфликты видны вместе и относятся только к текущему режиму.</summary>
    [Fact]
    public void SeveralConflictsAppearTogetherAndDoNotLeakIntoOtherModes()
    {
        var plan = Profile(PveMode.Hunt) with
        {
            Hunt = new() { Goal = HuntGoal.Leather, Skin = false, Loot = false, FreeSlots = 2, Reserve = 2 }
        };
        Assert.Equal([PveCorrection.Loot, PveCorrection.Skin, PveCorrection.Reserve],
            Preview(plan).Notices.Select(n => n.Correction));
        var queue = plan with { Mode = PveMode.Queue, Rotation = null };
        Assert.True(PveReadiness.Inspect(queue, RuleAvailability.Missing).CanStart);
        Assert.False(PveReadiness.Inspect(Profile(PveMode.Hunt), RuleAvailability.Disabled).CanStart);
    }

    /// <summary>Лекарь может встать в очередь, совместный режим использует собственные ограничения.</summary>
    [Fact]
    public void AHealerCanQueueAndCombinedModeUsesItsOwnRoleAndLimit()
    {
        var plan = Profile(PveMode.Dungeon) with { Dungeon = new() { Role = DungeonRole.Healer, Limit = 9 } };
        Assert.Equal(PveCorrection.Queue, Assert.Single(Preview(plan).Notices).Correction);
        Assert.True(Preview(plan with { Mode = PveMode.Queue }).CanStart);
        var combined = plan with { Mode = PveMode.Leveling };
        var result = Preview(combined);
        Assert.True(result.CanStart);
        Assert.Contains("40", result.Scope);
        Assert.Contains("один поход", result.Scope);
        Assert.Equal(DungeonRole.Healer, combined.Dungeon.Role);
        Assert.Equal(9, combined.Dungeon.Limit);
        Assert.False(Preview(combined with { Leveling = new() { Example = LevelExample.Uncertain } }).CanStart);
    }

    /// <summary>Просмотр сумки ничего не подтверждает и не меняет предметы.</summary>
    [Fact]
    public void BagPreviewDoesNotConfirmOrModifyItems()
    {
        var plan = Profile(PveMode.Disenchant) with { Salvage = new() { Mode = SalvageMode.Batch } };
        var review = new BagReview(plan);
        int count = review.Count;
        Assert.True(PveReadiness.Inspect(plan, RuleAvailability.Missing, bag: review).CanStart);
        Assert.False(review.Confirmed);
        Assert.Equal(count, review.Count);
        foreach (var row in review.Rows)
            review.Select(row.Item.Id, false);
        Assert.False(PveReadiness.Inspect(plan, RuleAvailability.Missing, bag: review).CanStart);
        Assert.False(review.Confirmed);
    }
}
