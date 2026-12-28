using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки разрешений на распыление, защиты вещей и подтверждения результата.</summary>
public sealed class SalvageTests
{
    // Создаёт профиль с выбранным порядком обработки и содержимым сумки.
    private static PveProfile Profile(SalvageMode mode = SalvageMode.Fresh, BagExample example = BagExample.Swords) =>
        new("Мира", "Свет", "Моя") { Mode = PveMode.Disenchant, Salvage = new() { Mode = mode, Example = example } };

    /// <summary>По умолчанию обработка выключена, запрет сильнее явного разрешения.</summary>
    [Fact]
    public void OffIsTheDefaultAndNeverOverridesExplicitPermission()
    {
        Assert.Equal(SalvageMode.Off, new SalvagePlan().Mode);
        var off = Profile(SalvageMode.Off);
        var preview = new BagReview(off);
        Assert.Equal(0, preview.Count);
        Assert.Throws<InvalidDataException>(() => new PveSession(off, review: preview));
        var profile = Profile();
        var deny = profile with { Salvage = profile.Salvage with { Never = "ЛЕСНОЙ МЕЧ" } };
        Assert.Equal(0, new BagReview(deny).Count);
    }

    /// <summary>Разрешён только новый меч, материалы учитываются однократно.</summary>
    [Fact]
    public void OnlyNewSwordIsEligibleAndMaterialsAreConfirmedOnce()
    {
        var plan = Profile(example: BagExample.Duplicate);
        var review = new BagReview(plan);
        var selected = Assert.Single(review.Rows, r => review.Selected(r.Item.Id));
        Assert.Equal("М-02", selected.Item.Id);
        Assert.Equal(review.Rows[0].Item.Name, selected.Item.Name);
        Assert.Contains("до запуска", review.Rows[0].Exclusion);
        Assert.Equal("Избранное", review.Rows[2].Exclusion);
        var run = new PveSession(plan, review: review);
        run.Step();
        Assert.Equal("М-02", run.InProgressItem);
        Assert.Equal(0, run.Disenchanted);
        run.PlayToDecision();
        Assert.Equal(1, run.Disenchanted);
        Assert.True(run.Processed("М-02"));
        Assert.False(run.Processed("М-01"));
        Assert.Equal(2, run.Report!.Totals.Materials["Звёздная пыль"]);
        Assert.Equal("1/1", run.Progress);
        Assert.Single(run.Log, e => e.Kind == JournalKind.Success);
        Assert.Throws<InvalidDataException>(() => new PveSession(plan, review: review));
    }

    /// <summary>Подтверждение партии распространяется только на отмеченные экземпляры.</summary>
    [Fact]
    public void OneBatchConfirmationOnlyIncludesMarkedInstances()
    {
        var plan = Profile(SalvageMode.Batch);
        var review = new BagReview(plan);
        Assert.Equal(2, review.Count);
        review.Select("М-01", false);
        review.Select("К-03", true);
        Assert.Equal(1, review.Count);
        Assert.Throws<InvalidDataException>(() => new PveSession(plan with { Character = "Другая" }, review: review));
        var run = new PveSession(plan, review: review);
        review.Select("М-01", true);
        run.PlayToDecision();
        Assert.Equal(1, run.Disenchanted);
        Assert.False(run.Processed("М-01"));
        Assert.True(run.Processed("М-02"));
    }

    /// <summary>Неоднозначную операцию отменяют без повтора.</summary>
    [Theory]
    [InlineData(BagExample.Replaced)]
    [InlineData(BagExample.Protection)]
    [InlineData(BagExample.Character)]
    [InlineData(BagExample.Unconfirmed)]
    public void AmbiguousBatchIsCancelledAndNeverRetried(BagExample example)
    {
        var p = Profile(SalvageMode.Batch, example);
        var run = new PveSession(p, review: new BagReview(p));
        run.PlayToDecision();
        Assert.True(run.NeedsBagCheck);
        Assert.Equal(0, run.BagRemaining);
        run.Resume();
        run.PlayToDecision();
        Assert.Equal(0, run.Disenchanted);
        Assert.Empty(run.Materials);
        Assert.Contains("сверка", run.Current);
    }

    /// <summary>Пауза не подтверждает обработку, остановка снимает оставшиеся заявки.</summary>
    [Fact]
    public void PausingDoesNotConfirmAndStoppingDiscardsPendingAndRemaining()
    {
        var p = Profile(SalvageMode.Batch, BagExample.Combat);
        var run = new PveSession(p, review: new BagReview(p));
        run.Step();
        Assert.Null(run.InProgressItem);
        run.Step();
        Assert.NotNull(run.InProgressItem);
        run.Pause();
        run.Step();
        Assert.Empty(run.Materials);
        run.Resume();
        run.Step();
        Assert.Equal(1, run.Disenchanted);
        run.Step();
        run.Stop();
        run.Step();
        Assert.Equal(0, run.BagRemaining);
        Assert.Equal(1, run.Disenchanted);
        Assert.Equal(2, run.Materials["Звёздная пыль"]);
    }

    /// <summary>При полной сумке не начинается даже первая операция.</summary>
    [Fact]
    public void AFullBagPreventsTheFirstOperation()
    {
        var p = Profile(example: BagExample.Full);
        var run = new PveSession(p, review: new BagReview(p));
        run.PlayToDecision();
        Assert.Empty(run.Materials);
        Assert.Contains("заполнены", run.Current);
    }

    /// <summary>Сохраняются вещи с любым защитным признаком и неизвестным состоянием.</summary>
    [Fact]
    public void EveryProtectionAndUnknownStateSurvives()
    {
        var p = Profile();
        var id = Guid.NewGuid();
        var sword = BagItem.Sword("a", 3, p.Character, id);
        foreach (var flags in Enum.GetValues<Protection>().Where(f => f != Protection.None))
            Assert.NotNull(p.Salvage.Exclusion(sword with { Flags = flags }, p.Character, id));
        BagItem[] unsafeItems = [sword with { Owner = null }, sword with { Source = null },
            sword with { Flags = null }, sword with { ReceivedIn = null }, sword with { ReceivedIn = Guid.NewGuid() },
            sword with { CanDisenchant = null }, sword with { CanDisenchant = false }, sword with { Owner = "Чужой" },
            sword with { Quality = Quality.Rare }, sword with { Source = Origin.Reward }, sword with { Id = "" }];
        Assert.All(unsafeItems, item => Assert.NotNull(p.Salvage.Exclusion(item, p.Character, id)));
    }

    /// <summary>Тип, источник, уровень и качество проверяются совместно.</summary>
    [Fact]
    public void TypeSourceLevelAndQualityMustAllMatch()
    {
        var p = Profile();
        var id = Guid.NewGuid();
        var sword = BagItem.Sword("a", 3, p.Character, id);
        var filter = p.Salvage with { Gear = Gear.Weapon, MinLevel = 36, MaxLevel = 36, Source = Origin.Drop };
        Assert.Null(filter.Exclusion(sword, p.Character, id));
        Assert.NotNull(filter.Exclusion(sword with { Type = Gear.Ring }, p.Character, id));
        Assert.NotNull(filter.Exclusion(sword with { Source = Origin.Craft }, p.Character, id));
        Assert.NotNull(filter.Exclusion(sword with { Level = 35 }, p.Character, id));
        Assert.NotNull(filter.Exclusion(sword with { Level = 37 }, p.Character, id));
    }

    /// <summary>Несовпадение ответа или подмена в ячейке исключает зачёт.</summary>
    [Fact]
    public void ReceiptMismatchOrSlotReplacementDuringActionPreventsCredit()
    {
        var p = Profile();
        var id = Guid.NewGuid();
        var item = BagItem.Sword("a", 3, p.Character, id);
        var queue = new SalvageQueue(p.Salvage, p.Character, id);
        queue.Offer(item);
        queue.Begin(p.Character, true, false);
        Assert.Null(queue.Pending);
        queue.Begin(p.Character, false, false);
        queue.Update(item with { Id = "b" });
        Assert.False(queue.Confirm("a", "Пыль", 2));
        Assert.False(queue.Confirm("b", "Пыль", 2));
        Assert.NotNull(queue.Conflict);
        Assert.Equal(0, queue.Count);
    }

    /// <summary>Новая добыча обрабатывается между боями с ожиданием последнего ответа.</summary>
    [Fact]
    public void FreshFarmRunsBetweenFightsAndWaitsForLastReceipt()
    {
        var p = Profile() with { Mode = PveMode.Hunt, Hunt = new() { Amount = 1 } };
        var run = PveSession.Training(p, DuelFixture.Victory);
        run.PlayToDecision();
        Assert.Equal(1, run.Kills);
        Assert.Equal(1, run.Disenchanted);
        Assert.Equal(1, run.Skinned);
        Assert.Equal(2, run.Materials["Звёздная пыль"]);
        Assert.Contains("Цель достигнута", run.Current);
        var disabled = PveSession.Training(p with { Salvage = new() { Mode = SalvageMode.Batch } }, DuelFixture.Victory);
        disabled.PlayToDecision();
        Assert.Equal(0, disabled.Disenchanted);
    }
}
