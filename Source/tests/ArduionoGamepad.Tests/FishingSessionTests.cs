using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Model;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Учёт забросов, улова, снастей и лимитов на заданной последовательности событий.</summary>
public sealed class FishingSessionTests
{
    // Начальные настройки тестового рыболова.
    private static FishingPlan Plan => new(CharacterProfiles.Create("Альдор"));
    // Задаёт время события в секундах от старта.
    private static TimeSpan At(int seconds) => TimeSpan.FromSeconds(seconds);

    /// <summary>Эталонный пример даёт пять забросов, три нужные рыбы и один отчёт.</summary>
    [Fact]
    public void ReferenceTrialProducesFiveCastsThreeTargetFishAndOneReport()
    {
        var report = FishingTrial.Run(Plan);
        var summary = report.Result.Session;
        Assert.True(report.IsDemo);
        Assert.Equal("Альдор", report.Character);
        Assert.Equal("Даларан · Фонтан", report.Profile);
        Assert.Equal(5, report.Casts);
        Assert.Equal(4, report.SuccessfulCasts);
        Assert.Equal(3, report.Result.Collected);
        Assert.Equal(3, report.Result.Goal);
        Assert.Equal(0, report.Result.Missing);
        Assert.Equal(1, report.OtherItems);
        Assert.Equal(1, report.EmptyCasts);
        Assert.Equal(0, report.BaitLeft);
        Assert.Equal(14, report.Result.FreeSlots);
        Assert.Equal(30d, report.Result.PerActiveHour);
        Assert.Equal(At(360), summary.Active);
        Assert.Equal(At(120), summary.Paused);
        Assert.Equal(At(480), summary.Elapsed);
        Assert.Equal("Цель достигнута", summary.Reason);
        Assert.Single(summary.Entries, e => e.Kind == JournalKind.Stop);
        Assert.Equal(5, summary.Entries.Count(e => e.Kind == JournalKind.Attempt));
        Assert.Equal(4, summary.Entries.Count(e => e.Kind == JournalKind.Success));
        Assert.Single(summary.Entries, e => e.Kind == JournalKind.Empty);
        Assert.Equal(At(240), Assert.Single(summary.Entries, e => e.Kind == JournalKind.Pause).At);
        Assert.Equal(At(240), Assert.Single(summary.Entries, e => e.Kind == JournalKind.Resume).Active);
    }

    /// <summary>Повторные результаты и события без заброса не удваивают улов.</summary>
    [Fact]
    public void DuplicatesAndUnmatchedResultsCannotCountTwice()
    {
        var session = new FishingSession(Plan);
        Assert.False(session.FinishCast(1, At(1), CatchKind.TargetFish, 3, 1));
        Assert.True(session.BeginCast(1, At(2)));
        Assert.False(session.BeginCast(1, At(2)));
        Assert.False(session.BeginCast(2, At(3)));
        Assert.True(session.FinishCast(1, At(4), CatchKind.TargetFish, 2, 16));
        Assert.False(session.FinishCast(1, At(4), CatchKind.TargetFish, 2, 16));
        Assert.False(session.BeginCast(1, At(2)));
        Assert.True(session.BeginCast(2, At(5)));
        Assert.False(session.FinishCast(1, At(4), CatchKind.TargetFish, 2, 16));
        Assert.True(session.Pause(At(6)));
        Assert.False(session.FinishCast(2, At(7), CatchKind.TargetFish, 1, 15));
        Assert.True(session.Resume(At(10)));
        Assert.True(session.FinishCast(2, At(12), CatchKind.TargetFish, 1, 15));
        var report = Assert.IsType<FishingReport>(session.Report);
        Assert.Same(report, session.Stop(At(100)));
        Assert.Equal(2, report.Casts);
        Assert.Equal(2, report.SuccessfulCasts);
        Assert.Equal(3, report.Result.Collected);
        Assert.Equal(3, report.BaitLeft);
        Assert.Equal(At(8), report.Result.Session.Active);
        Assert.Equal(At(4), report.Result.Session.Paused);
    }

    /// <summary>Пропуск, неудача и посторонний предмет учитываются раздельно.</summary>
    [Fact]
    public void SkipFailureAndForeignItemRemainDistinct()
    {
        var plan = Plan with { Character = Plan.Character with { Fishing = new ProfileChoice(2, Second: true) } };
        var s = new FishingSession(plan);
        Assert.False(s.BeginCast(1, At(1), inPool: false));
        Assert.False(s.BeginCast(1, At(2), inPool: true));
        Assert.True(s.BeginCast(2, At(3)));
        Assert.Throws<ArgumentException>(() => s.FinishCast(2, At(4), CatchKind.Error, 0, 3));
        Assert.True(s.FinishCast(2, At(5), CatchKind.Error, 0, 3, "Леска оборвалась"));
        Assert.True(s.BeginCast(3, At(6)));
        Assert.True(s.FinishCast(3, At(7), CatchKind.OtherItem, 3, 2));
        var report = s.Stop(At(8));
        Assert.Equal(1, report.Skipped);
        Assert.Equal(1, report.Errors);
        Assert.Equal(3, report.OtherItems);
        Assert.Equal(1, report.SuccessfulCasts);
        Assert.Equal(2, report.Casts);
        Assert.Equal(0, report.Result.Collected);
        Assert.Equal("Борейская тундра · Побережье", report.Profile);
        Assert.Contains(report.Result.Session.Entries, e => e.Kind == JournalKind.Error && e.Text == "Леска оборвалась");
    }

    /// <summary>Первый достигнутый лимит завершает опыт до пятого улова.</summary>
    [Fact]
    public void FirstLimitWinsBeforeTheFifthCatch()
    {
        var bags = FishingTrial.Run(Plan with { FreeSlots = 4, Reserve = 2 });
        Assert.Equal("Достигнут резерв мест в сумках", bags.Result.Session.Reason);
        Assert.Equal(2, bags.Casts);
        Assert.Equal(2, bags.Result.Missing);
        Assert.Equal(At(120), bags.Result.Session.Active);
        Assert.Single(bags.Result.Session.Entries, e => e.Kind == JournalKind.Stop);

        var timed = FishingTrial.Run(Plan with { ActiveLimit = At(300) });
        Assert.Equal("Истёк лимит времени", timed.Result.Session.Reason);
        Assert.Equal(At(300), timed.Result.Session.Active);
        Assert.Equal(At(120), timed.Result.Session.Paused);
        Assert.Equal(2, timed.Result.Collected);
        Assert.Equal(1, timed.Result.Missing);

        var unknown = FishingTrial.Run(Plan with { FreeSlots = null, Goal = 9 });
        Assert.Equal("Нет данных", unknown.Result.SlotsText);
        Assert.Equal("Тестовые события закончились", unknown.Result.Session.Reason);
        Assert.Equal(6, unknown.Result.Missing);
    }

    /// <summary>Потеря удочки вызывает одну паузу до замены снасти.</summary>
    [Fact]
    public void LostRodPausesOnceAndRequiresReplacementBeforeResuming()
    {
        var session = new FishingSession(Plan);
        Assert.True(session.BeginCast(1, At(0)));
        Assert.True(session.LoseRod(At(20)));
        Assert.False(session.LoseRod(At(21)));
        Assert.Equal(SessionState.Paused, session.State);
        Assert.False(session.Resume(At(30)));
        Assert.True(session.RestoreRod(At(35)));
        Assert.True(session.Resume(At(40)));
        Assert.False(session.FinishCast(1, At(41), CatchKind.TargetFish, 2, 10));
        var report = session.Stop(At(60));
        Assert.Equal(At(20), report.Result.Session.Paused);
        Assert.Single(report.Result.Session.Entries, e => e.Text.Contains("Удочка потеряна"));
        Assert.Equal(1, report.Errors);
        Assert.Equal(0, report.Result.Collected);
        var silent = FishingTrial.Run(Plan with
            { Character = Plan.Character with { Fishing = new ProfileChoice(Third: false) } }, lostRod: true);
        Assert.DoesNotContain(silent.Result.Session.Entries, e => e.Text.Contains("Удочка потеряна"));
        Assert.Equal(At(120), silent.Result.Session.Paused);
    }

    /// <summary>Запас наживки ограничен и пополняется только при разрешении.</summary>
    [Fact]
    public void BaitIsFiniteAndOnlyReplacedWhenEnabled()
    {
        var supplied = Plan with { Bait = 2, SpareBait = 3 };
        var success = FishingTrial.Run(supplied);
        Assert.Equal(5, success.Casts);
        Assert.Equal(0, success.BaitLeft);
        Assert.Single(success.Result.Session.Entries, e => e.Kind == JournalKind.Notice);
        var manual = FishingTrial.Run(supplied with
            { Character = Plan.Character with { Fishing = new ProfileChoice(First: false) } });
        Assert.Equal(2, manual.Casts);
        Assert.Equal(1, manual.Errors);
        Assert.Equal("Нет наживки", manual.Result.Session.Reason);
        Assert.Equal(1, manual.Result.Collected);
    }
}
