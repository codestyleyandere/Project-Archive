using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки счётчиков, фильтров и ограничений учебной охоты.</summary>
public class PveHuntTests
{
    // Запускает охоту с настройками текущего примера.
    private static PveSession Run(HuntPlan? plan = null, bool skin = false) => PveSession.Training(
        new PveProfile("Альдор", "Свет", "Одна цель")
        {
            Mode = skin ? PveMode.Skin : PveMode.Hunt, Hunt = plan ?? new()
        }, DuelFixture.Victory);

    /// <summary>Два волка, кабан и повтор дают два зачёта из трёх.</summary>
    [Fact]
    public void TwoWolvesAndBoarThenDuplicateAreTwoOfThree()
    {
        var run = Run(new() { HuntExample = HuntExample.TwoWolves });
        run.PlayToDecision();
        Assert.Equal("2/3", run.Progress);
        Assert.Equal(1, run.Defenses);
        Assert.Equal(3, run.Loot);
        Assert.Equal(3, run.Skinned);
        Assert.Equal(2, run.Totals.BySpecies["Волк"]);
        Assert.Contains(run.Log, e => e.Text.Contains("Самооборона · Кабан · Защита"));
        Assert.Single(run.Log, e => e.Kind == JournalKind.Stop);
    }

    /// <summary>После третьей победы обработка добычи не открывает четвёртый бой.</summary>
    [Fact]
    public void NoFourthFightBeforeOrAfterLootFromThirdKill()
    {
        var run = Run();
        for (int i = 0; i < 30 && run.Kills < 3; ++i) run.Step();
        Assert.Equal(3, run.Kills);
        Assert.Null(run.Report);
        Assert.Equal(3, run.Loot);
        run.Step();
        Assert.Equal(4, run.Loot);
        Assert.Null(run.Report);
        run.Step();
        var report = Assert.IsType<PveReport>(run.Report);
        Assert.Equal(4, report.Totals.Skinned);
        Assert.Equal(8, report.Totals.Leather);
        Assert.Equal(4, run.Log.Count(e => e.Kind == JournalKind.Attempt));
        run.PlayToDecision();
        run.Resume();
        run.ConfirmKill(new Creature("late", "Волк", "Бор"));
        Assert.Equal(3, run.Kills);
        Assert.Same(report, run.Stop());
    }

    /// <summary>Пять подходящих туш дают пять шкур, пропуски получают объяснения.</summary>
    [Fact]
    public void FiveBodiesYieldFiveLeatherAndTwoExplicitReasons()
    {
        var run = Run(new() { SkinGoal = 6 }, true);
        run.PlayToDecision();
        Assert.Equal(0, run.Kills);
        Assert.Equal(3, run.Skinned);
        Assert.Equal(5, run.Leather);
        Assert.Equal(2, run.Skipped);
        Assert.Contains(run.Log, e => e.Text.Contains("туша занята"));
        Assert.Contains(run.Log, e => e.Text.Contains("туша исчезла"));
        Assert.Equal(3, run.Loot);
        Assert.DoesNotContain(run.Log, e => e.Kind == JournalKind.Attempt);
    }

    /// <summary>Перед сбором повторно проверяется пригодность туши.</summary>
    [Theory]
    [InlineData(SkinExample.Skill, false, 0)]
    [InlineData(SkinExample.Tool, false, 0)]
    [InlineData(SkinExample.Foreign, false, 2)]
    [InlineData(SkinExample.Foreign, true, 3)]
    [InlineData(SkinExample.Interrupted, false, 2)]
    [InlineData(SkinExample.Retry, false, 2)]
    public void RevalidatesBodyBeforeHarvest(SkinExample example, bool allowOther, int expected)
    {
        var run = Run(new() { SkinExample = example, AllowOther = allowOther }, true);
        run.PlayToDecision();
        Assert.Equal(expected, run.Skinned);
    }

    /// <summary>Пауза сохраняет время, остановка отменяет незавершённый сбор.</summary>
    [Fact]
    public void ManualPauseFreezesTimeAndStopDiscardsPendingCorpse()
    {
        var run = Run();
        run.Step();
        run.Step();
        run.Pause();
        var before = run.Active;
        run.Step();
        run.PlayToDecision();
        Assert.Equal(before, run.Active);
        Assert.Equal(0, run.Loot);
        run.Resume();
        run.Step();
        Assert.Equal(1, run.Loot);
        run.Pause();
        run.Stop();
        run.Resume();
        run.Step();
        Assert.Equal(0, run.Leather);
    }

    /// <summary>Ограниченные примеры завершаются без бесконечного ожидания.</summary>
    [Theory]
    [InlineData(HuntExample.Death, "смертей")]
    [InlineData(HuntExample.FullBags, "Сумки")]
    [InlineData(HuntExample.Empty, "простоя")]
    public void BoundedExamplesStopSafely(HuntExample example, string reason)
    {
        var run = Run(new() { HuntExample = example });
        run.PlayToDecision();
        Assert.Contains(reason, run.Report!.Session.Reason);
        Assert.Equal(0, run.Kills);
    }

    /// <summary>Резерв места и предел времени имеют приоритет над поздним результатом.</summary>
    [Fact]
    public void ReserveAndHardTimeLimitPrecedeLateResults()
    {
        var run = Run(new() { FreeSlots = 3, Reserve = 2 });
        run.PlayToDecision();
        Assert.Equal(1, run.Loot);
        Assert.Equal(0, run.Leather);
        Assert.Contains("резерв", run.Current);
        var timed = Run(new() { Goal = HuntGoal.Minutes, Minutes = 1 });
        timed.PlayToDecision();
        Assert.Equal(TimeSpan.FromMinutes(1), timed.Active);
        Assert.Equal(1, timed.Kills);
        Assert.Contains("времени", timed.Current);
    }

    /// <summary>Независимо проверяются приоритет, исключённая область и статус элиты.</summary>
    [Fact]
    public void PriorityExclusionZoneAndEliteAreIndependent()
    {
        var plan = new HuntPlan { Species = "Кабан, Рысь, Волк", Exclude = "Кабан", GroupLimit = 1 };
        var run = Run(plan);
        Creature[] options = [new("1", "Волк", plan.Zone), new("2", "Рысь", plan.Zone, 35),
            new("3", "Рысь", "Чужая зона"), new("4", "Кабан", plan.Zone),
            new("5", "Рысь", plan.Zone, 10, Elite: true), new("6", "Рысь", plan.Zone, Group: 2)];
        Assert.Equal("2", run.Choose(options)?.Id);
        Assert.Equal("5", Run(plan with { SkipElite = false }).Choose(options)?.Id);
        Assert.Equal("1", Run(plan with { Radius = 10 }).Choose(options)?.Id);
        Assert.Equal("4", Run(plan with { Exclude = "" }).Choose(options)?.Id);
    }

    /// <summary>Пустой путь завершается по времени, занятая цель откладывается.</summary>
    [Fact]
    public void EmptyRouteMovesThenTimesOutAndContestedTargetIsDeferred()
    {
        var run = Run(new() { Empty = EmptyZone.Move, FollowRoute = true, HuntExample = HuntExample.Empty });
        run.PlayToDecision();
        Assert.Equal(TimeSpan.FromMinutes(2), run.Idle);
        Assert.Contains(run.Log, e => e.Text.Contains("следующая точка — Овраг"));
        var busy = Run(new() { HuntExample = HuntExample.Contested });
        busy.PlayToDecision();
        Assert.Contains(busy.Log, e => e.Text.Contains("цель занята"));
        Assert.Contains(busy.Log, e => e.Text.Contains("временный пропуск"));
        Assert.Equal(3, busy.Kills);
    }

    /// <summary>При отсутствии ротации результат боя не выдумывается.</summary>
    [Fact]
    public void ProfileRejectsMissingRotationAndDoesNotFabricateAHit()
    {
        var profile = new PveProfile("Тест", "Свет", null);
        Assert.Throws<InvalidDataException>(() => new PveSession(profile));
        var run = new PveSession(profile with { Rotation = "Нет совпадений" }, _ => null);
        run.PlayToDecision();
        Assert.Equal(0, run.Kills);
        Assert.Contains("симуляторе", run.Current);
        Assert.Throws<InvalidDataException>(() => Run(new() { Goal = HuntGoal.Leather, Skin = false }));
    }

    /// <summary>Местные цели учитывают разрешения на добычу и снятие шкур.</summary>
    [Fact]
    public void LocalGoalsRespectSkinAndLootFlags()
    {
        var foreign = Run(new() { HuntExample = HuntExample.Foreign, AllowOther = true, Amount = 1 });
        foreign.PlayToDecision();
        Assert.Equal(2, foreign.Skinned);
        Assert.Equal(1, foreign.Loot);
        var skin = Run(new() { Goal = HuntGoal.Leather, Amount = 4 });
        skin.PlayToDecision();
        Assert.Equal(4, skin.Leather);
        var loot = Run(new() { Goal = HuntGoal.Loot, Skin = false, Amount = 2 });
        loot.PlayToDecision();
        Assert.Equal(2, loot.Loot);
        Assert.Equal(0, loot.Leather);
        var solo = Run(new() { Loot = false, Amount = 1 });
        solo.PlayToDecision();
        Assert.Equal(1, solo.Kills);
        Assert.Equal(0, solo.Loot);
    }

    /// <summary>Сохранение учитывает персонажа, специализацию и параллельные изменения.</summary>
    [Fact]
    public void StoreIsAtomicByCharacterAndSpecAndPreservesConflicts()
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"pve-{Guid.NewGuid():N}");
        try
        {
            var store = new PveStore(path);
            var a = store.Load("Лис", "Свет", "Моя") with { Mode = PveMode.Skin };
            store.Save(a);
            var b = store.Load("Лис", "Защита", "Блок");
            store.Save(b);
            var again = new PveStore(path);
            Assert.Equal(a, again.Load("Лис", "Свет", "другая"));
            Assert.Equal(b, again.Load("Лис", "Защита", "другая"));
            Assert.Equal(PveMode.Hunt, again.Load("Лиса", "Свет", "Моя").Mode);
            File.WriteAllText(store.FilePath, "{bad}");
            Assert.Throws<InvalidDataException>(() => again.Save(b));
            Assert.Throws<InvalidDataException>(() => new PveStore(path).Load("Лис", "Свет", "Моя"));
            Assert.Equal("{bad}", File.ReadAllText(store.FilePath));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }
}
