using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pvp;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Сценарии выбора цели, ожидания, приглашений и завершения учебного матча.</summary>
public class PvpSessionTests
{
    // Начальный профиль персонажа для одного примера.
    private static PvpProfile Plan => new("Альдор", "Свет", "Защита");
    // Готовая серия с чередованием карт и принятием учебных приглашений.
    private static PvpProfile Series => Plan with { Mode = PvpMode.Series, AutoAccept = true, Map = BattleMap.Alternate };

    /// <summary>Передача флага меняет цель помощи, гибель очищает решение.</summary>
    [Fact]
    public void CarrierHandoffChangesGoalAndHealingTargetAndDeathClearsTheDecision()
    {
        var calls = new List<PvpExampleState>();
        var session = new PvpSession(Plan with { Role = PvpRole.Healer }, state =>
        {
            calls.Add(state);
            return "Поддержка";
        });
        Assert.Equal(0, session.Registrations);
        session.ToDecision();
        Assert.True(session.Waiting);
        Assert.Equal("Мира", session.Frame!.Carrier);
        Assert.Equal("Мира", session.Target);
        Assert.True(calls.Last().Friendly);
        session.Step();
        Assert.Equal("Лев", session.Frame!.Carrier);
        Assert.Equal("Лев", session.Target);
        Assert.Contains("передала", session.Frame.Why);
        session.Step();
        Assert.Equal("Яр", session.Frame!.Carrier);
        Assert.Contains("Перехватить", session.Current);
        Assert.Equal("Мира", session.Target);
        Assert.Equal(22, calls.Last().Partner.Health);
        Assert.Equal(28, calls.Last().Player.Health);
        session.Step();
        Assert.Null(session.Suggestion);
        Assert.Equal(3, calls.Count);
        session.Step();
        Assert.Equal(PvpPhase.Fallen, session.Phase);
        Assert.Equal(0, session.Completed);
        Assert.Null(session.Suggestion);
        Assert.Equal(3, calls.Count);
        session.Step();
        Assert.Equal("Вернуться к группе", session.Current);
        Assert.Equal(4, calls.Count);
        while (session.Running) session.ToDecision();
        Assert.Equal(1, session.Deaths);
        Assert.Equal(1, session.Completed);
        Assert.Equal(120, session.Honor);
        Assert.Equal(1, session.Report!.Matches.Single().Deaths);
        Assert.Equal(TimeSpan.Zero, session.QueueTime);
    }

    /// <summary>Ручной выбор сохраняется, контроль и дальность временно отменяют подсказку.</summary>
    [Fact]
    public void LocalFocusRemainsManualAndControlOrDistanceSuspendsSuggestions()
    {
        var run = new PvpSession(Plan, state => state.Target.Casting ? "Прерывание" : "Один");
        run.Step();
        run.ChooseRoute(Approach.Defense);
        Assert.Contains("Охранять", run.Current);
        Assert.Contains("Ближайший противник", run.Detail);
        run.ChooseFocus("Ясень");
        run.Step();
        Assert.Equal("Прерывание", run.Suggestion);
        Assert.Equal("Ясень", run.Target);
        run.Step();
        Assert.Null(run.Suggestion);
        Assert.Contains("контролем", run.Detail);
        run.ChooseFocus(null);
        Assert.Equal("Яр", run.Target);
        Assert.Throws<InvalidDataException>(() => run.ChooseFocus("Неизвестный"));
        run.Step();
        run.Step();
        Assert.Null(run.Focus);
        Assert.Null(run.Target);
        run.Step();
        run.Step();
        Assert.Equal("Север", run.Target);
        Assert.Equal("Один", run.Suggestion);
        run.ChooseRoute(Approach.Group);
        Assert.Contains("группы", run.Current);
        Assert.Equal("Яр", run.Target);
        Assert.Null(run.Suggestion);
        Assert.Contains("вне дальности", run.Detail);
        run.ChooseFocus("Север");
        Assert.Equal("Один", run.Suggestion);
    }

    /// <summary>У захвата и защиты базы разные цели.</summary>
    [Fact]
    public void BasesHaveSeparateDefenseAndCaptureObjectives()
    {
        var run = new PvpSession(Plan with { Map = BattleMap.Bases, Role = PvpRole.Guard });
        run.Step();
        Assert.Contains("Защитить", run.Current);
        run.Step();
        Assert.Contains("Захватить", run.Current);
        Assert.Equal("Яр", run.Target);
        Assert.Equal("Ясень", run.Frame!.Mark);
        Assert.Null(run.Frame.Carrier);
        run.Step();
        Assert.Contains("Вернуть", run.Current);
    }

    /// <summary>Серия из двух матчей учитывает истечение приглашения и каждый итог один раз.</summary>
    [Fact]
    public void TwoGameSeriesExpiresAnInvitationResurrectsAndCountsEachResultOnce()
    {
        var run = new PvpSession(Series with { Example = MatchExample.Expiry });
        run.ToDecision();
        Assert.Equal(SessionState.Stopped, run.State);
        Assert.Equal(3, run.Registrations);
        Assert.Equal(1, run.ExpiredInvites);
        Assert.Equal(2, run.Completed);
        Assert.Equal(1, run.Wins);
        Assert.Equal(180, run.Honor);
        Assert.Equal(2, run.Deaths);
        Assert.Equal("Ветровой перевал · флаги", run.Results[0].Map);
        Assert.Equal("Три заставы · базы", run.Results[1].Map);
        Assert.Equal(TimeSpan.FromSeconds(30), run.QueueTime);
        Assert.Equal(TimeSpan.FromSeconds(160), run.BattleTime);
        Assert.Equal(2, run.Log.Count(e => e.Text.Contains("Повтор итога пропущен")));
        Assert.Equal(run.BattleTime, run.Results[0].Duration + run.Results[1].Duration);
        Assert.True(run.Report!.IsDemo);
        Assert.Equal(2, run.Report.Matches.Length);
        Assert.Contains("Лимит", run.Report.Summary.Reason);
        Assert.True(run.Active > run.QueueTime + run.BattleTime);
    }

    /// <summary>Вручную заданное ожидание не заканчивается без ответа.</summary>
    [Fact]
    public void ManualInvitationAndPauseNeverAdvanceUntilAnswered()
    {
        var run = new PvpSession(Series with { AutoAccept = false });
        run.ToDecision();
        Assert.Equal(PvpPhase.Invitation, run.Phase);
        var saved = run.Active;
        run.Step();
        run.Pause();
        run.ToDecision();
        run.Answer(true);
        Assert.Equal(saved, run.Active);
        Assert.Equal(PvpPhase.Invitation, run.Phase);
        run.Resume();
        run.Answer(true);
        Assert.Equal(PvpPhase.Preparation, run.Phase);
        run.ToDecision();
        Assert.Equal(1, run.Completed);
        Assert.Equal(PvpPhase.Invitation, run.Phase);
        run.Answer(false);
        Assert.Single(run.Report!.Matches);
        Assert.Equal(120, run.Honor);
    }

    /// <summary>Устаревшие данные требуют нового образца и явного продолжения.</summary>
    [Theory]
    [InlineData(MatchExample.UnknownMap)]
    [InlineData(MatchExample.LostState)]
    public void UnknownOrStaleDataRequiresANewExampleAndExplicitResume(MatchExample example)
    {
        var run = new PvpSession(Series with { Example = example }, _ => "Обычная атака");
        run.ToDecision();
        Assert.Equal(SessionState.Paused, run.State);
        Assert.True(run.NeedsRefresh);
        Assert.Null(run.Frame);
        Assert.Null(run.Suggestion);
        var at = run.Active;
        run.Resume();
        run.Step();
        Assert.Equal(SessionState.Paused, run.State);
        run.RefreshExample();
        run.ToDecision();
        Assert.Equal(at, run.Active);
        Assert.Equal(SessionState.Paused, run.State);
        run.Resume();
        run.ToDecision();
        Assert.Equal(2, run.Completed);
        Assert.Equal(2, run.Registrations);
    }

    /// <summary>Размер арены задан, воскрешение и честь с полей боя туда не переносятся.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ArenasHaveTheSelectedTeamSizeAndNoBattlegroundResurrectionOrHonor(int size)
    {
        var run = new PvpSession(Series with { Mode = PvpMode.Arena, TeamSize = size, HonorGoal = 10 });
        run.Step();
        run.Step();
        Assert.Equal(size, run.Frame!.Enemies.Length);
        Assert.Equal(size, run.Frame.Allies.Length);
        Assert.Contains($"{size}×{size}", run.Field);
        run.Step();
        Assert.Equal("Ясень", run.Target);
        Assert.Contains(run.Frame!.Enemies, x => x.Name == run.Target && x.Casting);
        run.ToDecision();
        Assert.Equal(2, run.Completed);
        Assert.Equal(0, run.Deaths);
        Assert.Equal(0, run.Honor);
        Assert.DoesNotContain(run.Log, e => e.Text.Contains("воскрешения"));
    }

    /// <summary>Прерывание не пропускает карту и не даёт зачёта.</summary>
    [Fact]
    public void InterruptionDoesNotSkipTheSelectedMapOrGiveCredit()
    {
        var run = new PvpSession(Series with { Example = MatchExample.Interrupted });
        run.ToDecision();
        Assert.Equal(1, run.Interrupted);
        Assert.Equal(3, run.Registrations);
        Assert.Equal(180, run.Honor);
        Assert.Equal(2, run.Completed);
        Assert.Contains("флаги", run.Results[0].Map);
        Assert.Contains("базы", run.Results[1].Map);
        Assert.True(run.Results.Sum(item => item.Duration.TotalSeconds) < run.BattleTime.TotalSeconds);
    }

    /// <summary>Неизвестная награда не засчитывается в цель по чести.</summary>
    [Fact]
    public void UnknownRewardDoesNotSatisfyTheHonorGoal()
    {
        var run = new PvpSession(Series with { Example = MatchExample.NoReward, Limit = 5, HonorGoal = 50 });
        run.ToDecision();
        Assert.Equal(2, run.Completed);
        Assert.Null(run.Results[0].Honor);
        Assert.Equal(60, run.Honor);
        Assert.Contains("чести", run.Current);
    }

    /// <summary>Ограничение и просьба закончить текущий матч исключают следующий.</summary>
    [Fact]
    public void LockoutAndFinishCurrentDoNotStartASecondMatch()
    {
        var run = new PvpSession(Series with { Example = MatchExample.Lockout });
        Assert.Equal(PvpPhase.Lockout, run.Phase);
        Assert.Equal(0, run.Registrations);
        run.Step();
        Assert.Equal(TimeSpan.FromSeconds(30), run.Active);
        Assert.Equal(TimeSpan.Zero, run.QueueTime);
        run.Step();
        run.FinishCurrent();
        run.ToDecision();
        Assert.Equal(1, run.Registrations);
        Assert.Equal(1, run.Completed);
        Assert.Contains("после матча", run.Current);
    }

    /// <summary>Две очереди используют одно время, первой выбирается готовая карта.</summary>
    [Fact]
    public void DualQueuesUseOneClockAndTheFirstReadyMapWins()
    {
        var run = new PvpSession(Series with { Map = BattleMap.Both, Limit = 3, AutoAccept = false });
        Assert.Equal(2, run.Pending.Length);
        run.Step();
        Assert.Equal(PvpPhase.Invitation, run.Phase);
        Assert.Contains("базы", run.Field);
        Assert.Equal(10, Assert.Single(run.Pending).RemainingSeconds);
        run.Answer(true);
        Assert.Empty(run.Pending);
        Assert.Equal(1, run.Withdrawn);
        run.Step();
        Assert.Contains("Мельница", run.Current);
        run.ToDecision();
        Assert.Contains("флаги", run.Field);
        run.Answer(true);
        run.ToDecision();
        Assert.Equal(0, Assert.Single(run.Pending).RemainingSeconds);
        Assert.Contains("флаги", run.Field);
        run.Answer(true);
        run.Answer(true);
        run.ToDecision();
        Assert.Equal(3, run.Completed);
        Assert.Equal(TimeSpan.FromSeconds(30), run.QueueTime);
        Assert.Equal(6, run.Registrations);
        Assert.Equal(3, run.Withdrawn);
        Assert.Equal(300, run.Honor);
        Assert.Equal(3, run.Report!.Withdrawn);
        Assert.Equal(6, run.Report.Registrations);
        Assert.Equal([2, 3, 5], run.Results.Select(x => x.Number));
    }

    /// <summary>Просроченное приглашение сохраняет второй таймер, остановка закрывает оба.</summary>
    [Fact]
    public void ExpiredDualInvitePreservesTheOtherClockAndStopWithdrawsAllPending()
    {
        var plan = Series with { Map = BattleMap.Both, Example = MatchExample.Expiry, Limit = 1 };
        var run = new PvpSession(plan);
        run.Step();
        Assert.Equal(1, run.ExpiredInvites);
        Assert.Equal(10, Assert.Single(run.Pending).RemainingSeconds);
        run.Pause();
        run.Step();
        Assert.Equal(10, Assert.Single(run.Pending).RemainingSeconds);
        run.Resume();
        run.ToDecision();
        Assert.Equal(TimeSpan.FromSeconds(20), run.QueueTime);
        Assert.Equal(2, run.Registrations);
        Assert.Equal(0, run.Withdrawn);
        Assert.Contains("флаги", Assert.Single(run.Results).Map);
        var stopped = new PvpSession(plan);
        stopped.Stop();
        Assert.Equal(2, stopped.Withdrawn);
        Assert.Empty(stopped.Pending);
        Assert.Empty(stopped.Results);
        Assert.Equal(0, stopped.Honor);
    }

    /// <summary>Ручное завершение окончательно, повтор ничего не меняет.</summary>
    [Fact]
    public void ManualStopAtAnyPhaseIsFinalAndIdempotent()
    {
        for (int steps = 0; steps < 26; steps++)
        {
            var run = new PvpSession(Series);
            for (int i = 0; i < steps; i++) run.Step();
            run.Pause();
            run.Stop();
            var snapshot = run.Report!;
            run.Answer(true);
            run.RefreshExample();
            run.Resume();
            run.ChooseFocus("Яр");
            run.FinishCurrent();
            run.Step();
            run.ToDecision();
            run.Stop();
            Assert.Same(snapshot, run.Report);
            Assert.Equal(snapshot.Matches.Length, run.Completed);
            Assert.Equal(snapshot.Honor, run.Honor);
            Assert.Equal(snapshot.Summary.Active, run.Active);
            Assert.Null(run.Suggestion);
            Assert.Null(run.Frame);
        }
    }
}
