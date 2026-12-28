using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Совмещение заданий, очереди и обработки добычи в учебном режиме прокачки.</summary>
public class LevelingTests
{
    // Создаёт план с выбранным примером и занятием на время ожидания.
    private static PveProfile Plan(LevelExample example, SideJob job = SideJob.Quests, bool automatic = true) =>
        new("Лис", "Свет", "Моя")
        {
            Mode = PveMode.Leveling,
            Leveling = new() { Job = job, Example = example, AutoAccept = automatic,
                Fresh = example is LevelExample.ChangedBag or LevelExample.DuringSalvage or LevelExample.Uncertain }
        };

    // Запускает тот же план для проверки последовательности событий.
    private static PveSession Run(LevelExample example, SideJob job = SideJob.Quests, bool automatic = true) =>
        PveSession.Training(Plan(example, job, automatic), DuelFixture.Victory);

    /// <summary>Общее время ожидания и заданий позволяет вернуться к четырём из пяти.</summary>
    [Fact]
    public void OneClockOverlapsQueueAndQuestAndResumesFourOfFive()
    {
        var run = Run(LevelExample.Return);
        run.PlayToDecision();
        Assert.Equal("40/40", run.Progress);
        Assert.Equal(1, run.CompletedTrips);
        Assert.Equal(1, run.DungeonResults.Registrations);
        Assert.Contains("3/5", run.LevelResults.SavedStep);
        Assert.Contains("4/5", run.LevelResults.ResumedStep);
        Assert.Contains("осталось 1", run.LevelResults.ResumedStep);
        Assert.Equal(1, run.LevelResults.InventoryChecks);
        Assert.Equal(2, run.QuestsCompleted);
        Assert.Equal(1400, run.Experience);
        var totals = run.Report!.Totals.Leveling!;
        Assert.True(totals.Work > TimeSpan.Zero);
        Assert.True(totals.QueueWait > TimeSpan.Zero);
        Assert.True(totals.Work + totals.QueueWait > run.Active);
        Assert.True(totals.Work + run.DungeonResults.Inside <= run.Active);
        Assert.Single(run.Log, e => e.Text == "Амулет · 5/5");
        Assert.Equal(2, run.Kills);
        Assert.Equal(2, run.Skinned);
        Assert.False(run.Register());
    }

    /// <summary>После неудачного входа и прерывания сохраняется прежний прогресс.</summary>
    [Theory]
    [InlineData(LevelExample.Cancelled)]
    [InlineData(LevelExample.Interrupted)]
    public void FailedEntryOrAbortedTripResumeWithoutExtraRegistration(LevelExample example)
    {
        var run = Run(example);
        run.PlayToDecision();
        Assert.Equal(1, run.DungeonResults.Registrations);
        Assert.Equal(0, run.CompletedTrips);
        Assert.Equal(1000, run.Experience);
        Assert.Equal(40, run.Book.Level);
        Assert.Equal(run.LevelResults.SavedStep, run.LevelResults.ResumedStep);
        Assert.Equal(1, run.LevelResults.InventoryChecks);
    }

    /// <summary>Отказ возвращает к шагу, ручная пауза приостанавливает решения.</summary>
    [Fact]
    public void ManualDeclineRestoresTheExistingStepAndPausePreventsDecisions()
    {
        var run = Run(LevelExample.Return, automatic: false);
        run.PlayToDecision();
        Assert.Equal(DungeonPhase.Invitation, run.Phase);
        Assert.Equal(3, run.Book.Items);
        var time = run.Active;
        run.Pause();
        run.AnswerInvite(true);
        run.PlayToDecision();
        Assert.Equal(time, run.Active);
        Assert.Equal(DungeonPhase.Invitation, run.Phase);
        run.Resume();
        run.AnswerInvite(false);
        Assert.Equal(3, run.Book.Items);
        run.PlayToDecision();
        Assert.Equal(0, run.CompletedTrips);
        Assert.Equal(1, run.DungeonResults.Rejected);
        Assert.Equal(1, run.DungeonResults.Registrations);
        Assert.Equal(2, run.QuestsCompleted);
    }

    /// <summary>Начатую обработку проверяют один раз, в подземелье новые вещи не трогают.</summary>
    [Theory]
    [InlineData(SideJob.Hunt)]
    [InlineData(SideJob.Quests)]
    public void SalvageInFlightIsCheckedOnceAndNoFurtherItemsDuringTheTrip(SideJob work)
    {
        var run = Run(LevelExample.DuringSalvage, work, false);
        run.PlayToDecision();
        Assert.True(run.WaitingForPlayer);
        Assert.Equal(1, run.Disenchanted);
        Assert.Equal(2, run.Materials["Звёздная пыль"]);
        Assert.Equal(0, run.BagRemaining);
        int kills = run.Kills;
        var before = run.LevelResults.Work;
        run.AnswerInvite(true);
        for (int i = 0; i < 20 && run.Phase != DungeonPhase.None; i++)
        {
            run.Step();
            Assert.Equal(kills, run.Kills);
            Assert.Equal(1, run.Disenchanted);
            Assert.Equal(before, run.LevelResults.Work);
        }
        Assert.Equal(1, run.CompletedTrips);
        run.PlayToDecision();
        Assert.Equal(40, run.Book.Level);
        Assert.Equal(1, run.DungeonResults.Registrations);
        Assert.Equal(1, run.Disenchanted);
        Assert.Equal(2, run.Materials["Звёздная пыль"]);
    }

    /// <summary>Неясный итог требует участия пользователя до следующей операции.</summary>
    [Fact]
    public void UnknownReceiptRequiresPlayerAndDoesNotAllowAnotherOperation()
    {
        var run = Run(LevelExample.Uncertain);
        run.PlayToDecision();
        Assert.True(run.BagDecision);
        Assert.True(run.WaitingForPlayer);
        Assert.True(run.NeedsBagCheck);
        Assert.Equal(0, run.Disenchanted);
        run.Pause();
        run.ContinueWithoutSalvage();
        Assert.True(run.WaitingForPlayer);
        run.Resume();
        run.ContinueWithoutSalvage();
        run.PlayToDecision();
        Assert.Equal(2, run.QuestsCompleted);
        Assert.Empty(run.Materials);
        Assert.True(run.Report!.Totals.RequiresReconciliation);
        Assert.Single(run.Log, e => e.Text.Contains("Ожидаю результат ·"));
    }

    /// <summary>Замена в ячейке после похода не считается прежней вещью.</summary>
    [Theory]
    [InlineData(SideJob.Quests)]
    [InlineData(SideJob.Hunt)]
    public void PostTripInventoryNeverConsumesTheSlotReplacement(SideJob job)
    {
        var run = Run(LevelExample.ChangedBag, job);
        run.PlayToDecision();
        Assert.Contains(run.Log, e => e.Text.Contains("прежняя вещь исключена"));
        Assert.Equal(0, run.Disenchanted);
        Assert.False(run.Processed("Старая вещь"));
        Assert.False(run.Processed("Чужая"));
        Assert.False(run.Processed("Защищённая"));
        Assert.Equal(40, run.Book.Level);
    }

    /// <summary>Достижение уровня 40 учитывается при выходе из подземелья.</summary>
    [Theory]
    [InlineData(SideJob.Quests)]
    [InlineData(SideJob.Hunt)]
    public void ReachingFortyDoesNotLeaveEarlyOrResumeAfterExit(SideJob job)
    {
        var run = Run(LevelExample.ReachLevel, job);
        for (int i = 0; i < 60 && run.Book.Level < 40; i++)
            run.Step();
        Assert.Equal(DungeonPhase.Exit, run.Phase);
        Assert.True(run.Running);
        run.Step();
        Assert.Equal(SessionState.Stopped, run.State);
        Assert.Equal(1, run.CompletedTrips);
        Assert.Null(run.LevelResults.ResumedStep);
        Assert.Equal(0, run.QuestsCompleted);
        Assert.Equal(1, run.LevelResults.InventoryChecks);
        Assert.Contains(run.Log, e => e.Text.Contains("Выход из подземелья"));
        var again = PveSession.Training(Plan(LevelExample.ReachLevel, job), DuelFixture.Victory, saved: run.Book);
        Assert.Equal(0, again.DungeonResults.Registrations);
        Assert.Equal(TimeSpan.Zero, again.Active);
    }

    /// <summary>Остановка до и после входа исключает дальнейшие события.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ManualStopInInviteOrInsideDiscardsAllFutureEvents(bool inside)
    {
        var run = Run(LevelExample.Return, automatic: false);
        run.PlayToDecision();
        if (inside)
        {
            run.AnswerInvite(true);
            run.Step();
        }
        var report = run.Stop();
        run.AnswerInvite(true);
        run.TripResult(1, true);
        run.ContinueWithoutSalvage();
        run.Resume();
        run.PlayToDecision();
        Assert.False(run.Register());
        Assert.Same(report, run.Report);
        Assert.Equal(1, run.DungeonResults.Registrations);
        Assert.Equal(0, run.CompletedTrips);
        Assert.Equal(0, run.Experience);
        Assert.Equal(3, run.Book.Items);
        Assert.Null(run.LevelResults.ResumedStep);
        Assert.Equal(0, run.BagRemaining);
    }

    /// <summary>Ручная сдача не повторяется, настройки соседних режимов сохраняются.</summary>
    [Fact]
    public void ManualHandInDoesNotRepeatAndSettingsRemainIndependent()
    {
        var plan = Plan(LevelExample.HandedIn) with
        {
            Quest = new() { Target = 45 }, Dungeon = new() { Role = DungeonRole.Healer, Limit = 3 },
            Salvage = new() { Mode = SalvageMode.Batch }
        };
        var run = PveSession.Training(plan, DuelFixture.Victory);
        run.PlayToDecision();
        Assert.Equal(1, run.QuestsCompleted);
        Assert.Equal(1000, run.Experience);
        Assert.Equal(45, plan.Quest.Target);
        Assert.Equal(DungeonRole.Healer, plan.Dungeon.Role);
        Assert.Equal(3, plan.Dungeon.Limit);
        Assert.Equal(SalvageMode.Batch, plan.Salvage.Mode);
        Assert.Equal(0, run.Disenchanted);
    }

    /// <summary>Без явного разрешения фильтра предмет не распыляется.</summary>
    [Fact]
    public void NoImplicitSalvageWhenTheFilterDoesNotAllowTheItem()
    {
        var p = Plan(LevelExample.DuringSalvage) with { Salvage = new() { Never = "Лесной меч" } };
        var refused = PveSession.Training(p, DuelFixture.Victory);
        refused.PlayToDecision();
        Assert.Equal(0, refused.Disenchanted);
        Assert.Equal(1, refused.CompletedTrips);
        var off = p with { Leveling = p.Leveling with { Fresh = false } };
        Assert.Throws<InvalidDataException>(() => new PveSession(off, _ => "Удар"));
    }
}
