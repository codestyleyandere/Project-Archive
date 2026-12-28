using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Приглашения, лимиты, роли и прохождение учебного подземелья.</summary>
public class DungeonTests
{
    // Готовит начальное состояние для выбранного сценария.
    private static PveSession Start(DungeonExample example = DungeonExample.Series, bool group = false,
        bool automatic = true, int limit = 2, DungeonRole role = DungeonRole.Fighter) =>
        PveSession.Training(new PveProfile("Бор", "Бой", group ? "Боец" : null)
        {
            Mode = group ? PveMode.Dungeon : PveMode.Queue,
            Dungeon = new() { AutoAccept = automatic, QueueExample = example, RouteExample = example,
                Limit = limit, Role = role }
        }, e => group ? DuelFixture.Victory(e) : throw new InvalidOperationException("В очереди боя нет"));

    /// <summary>Истечение приглашения, повтор и отмена не расходуют лимит.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExpiredDuplicateAndAbortedDoNotConsumeTheLimit(bool group)
    {
        var run = Start(group: group);
        Assert.False(run.Register());
        for (int i = 0; i < 100 && run.DungeonResults.Interrupted == 0; ++i)
            run.Step();
        Assert.Equal("1/2", run.Progress);
        Assert.Equal(1, run.DungeonResults.Expired);
        Assert.Equal(3, run.DungeonResults.Registrations);
        run.TripResult(2, true);
        run.TripResult(3, true);
        Assert.Equal("1/2", run.Progress);
        run.PlayToDecision();
        Assert.Equal("2/2", run.Progress);
        Assert.Equal(4, run.DungeonResults.Registrations);
        Assert.Equal(1, run.DungeonResults.Interrupted);
        Assert.Equal(DungeonPhase.None, run.Phase);
        Assert.Contains("Лимит", run.Current);
        Assert.False(run.Register());
        run.TripResult(4, true);
        run.Resume();
        run.Step();
        Assert.Equal(2, run.Report!.Totals.Dungeons!.Completed);
        Assert.Equal(4, run.DungeonResults.Registrations);
    }

    /// <summary>Уведомление ждёт ответа и сохраняет ручную паузу.</summary>
    [Fact]
    public void NotificationPausesForTheUserAndCannotBypassManualPause()
    {
        var run = Start(DungeonExample.Ordinary, automatic: false);
        run.PlayToDecision();
        Assert.True(run.WaitingForPlayer);
        Assert.Equal(DungeonPhase.Invitation, run.Phase);
        run.Pause();
        run.AnswerInvite(true);
        Assert.Equal(DungeonPhase.Invitation, run.Phase);
        run.Resume();
        run.AnswerInvite(false, true);
        run.AnswerInvite(true);
        Assert.Equal(1, run.DungeonResults.Expired);
        run.PlayToDecision();
        run.AnswerInvite(false);
        Assert.Equal(1, run.DungeonResults.Rejected);
        run.PlayToDecision();
        run.AnswerInvite(true);
        run.AnswerInvite(true);
        run.FinishAfterCurrent();
        run.PlayToDecision();
        Assert.Equal(1, run.CompletedTrips);
        Assert.Equal(3, run.DungeonResults.Registrations);
        Assert.True(run.DungeonResults.FinishAfterCurrent);
        Assert.Equal(SessionState.Stopped, run.State);
    }

    /// <summary>После остановки ответ на приглашение уже не действует.</summary>
    [Fact]
    public void StopInInvitationDiscardsLaterConfirmation()
    {
        var run = Start(DungeonExample.Ordinary, automatic: false);
        run.PlayToDecision();
        var report = run.Stop();
        run.AnswerInvite(true);
        run.FinishAfterCurrent();
        run.PlayToDecision();
        Assert.False(run.Register());
        Assert.Equal(1, run.DungeonResults.Registrations);
        Assert.Equal(0, run.CompletedTrips);
        Assert.Same(report, run.Report);
    }

    /// <summary>Для очереди ротация необязательна, учебная карта рассчитана на бойца.</summary>
    [Theory]
    [InlineData(DungeonRole.Tank)]
    [InlineData(DungeonRole.Healer)]
    public void QueueIsIndependentOfRotationButMapIsFighterOnly(DungeonRole role)
    {
        var manual = Start(DungeonExample.Ordinary, role: role);
        manual.PlayToDecision();
        Assert.Equal(2, manual.CompletedTrips);
        Assert.DoesNotContain(manual.Log, x => x.Kind == JournalKind.Attempt);
        var map = Start(DungeonExample.Ordinary, true, role: role);
        Assert.Equal(0, map.DungeonResults.Registrations);
        Assert.Contains("только боец", map.Current);
    }

    /// <summary>После гибели группа ждёт, повторно проверяет цель и выходит.</summary>
    [Fact]
    public void GroupWaitsAfterDeathRechecksTargetAndExits()
    {
        var run = Start(DungeonExample.Death, true, limit: 1);
        run.PlayToDecision();
        Assert.Equal(1, run.Deaths);
        Assert.Equal(1, run.CompletedTrips);
        Assert.Equal(2, run.Log.Count(e => e.Text.Contains("Страж у ворот · Удар")));
        Assert.Contains(run.Log, e => e.Text.Contains("входу"));
        Assert.Contains(run.Log, e => e.Text.Contains("Хранитель янтаря · Прерывание"));
        Assert.Contains(run.Log, e => e.Text.Contains("Выход из подземелья"));
    }

    /// <summary>Неизвестные роль, карта или механика не дают ложного результата.</summary>
    [Fact]
    public void UnsupportedRoleMapAndMechanicDoNotFakeAResult()
    {
        var unavailable = Start(DungeonExample.RoleUnavailable);
        Assert.Equal(0, unavailable.DungeonResults.Registrations);
        var map = Start(DungeonExample.OtherMap, true);
        map.PlayToDecision();
        Assert.Contains("не поддерживается", map.Current);
        Assert.Equal(0, map.CompletedTrips);
        var unknown = Start(DungeonExample.Mechanic, true, limit: 1);
        unknown.PlayToDecision();
        Assert.True(unknown.WaitingForPlayer);
        Assert.Equal(0, unknown.CompletedTrips);
        unknown.Pause();
        unknown.ConfirmMechanic();
        Assert.Equal(DungeonPhase.Mechanic, unknown.Phase);
        unknown.Resume();
        unknown.ConfirmMechanic();
        unknown.PlayToDecision();
        Assert.Equal(1, unknown.CompletedTrips);
    }

    /// <summary>Отказ и ограничения учитываются при повторной постановке в очередь.</summary>
    [Fact]
    public void DeclinedAndRestrictedRespectQueueBoundaries()
    {
        var rejected = Start(DungeonExample.GroupRejected, limit: 1);
        rejected.PlayToDecision();
        Assert.Equal(1, rejected.DungeonResults.Rejected);
        Assert.Equal(2, rejected.DungeonResults.Registrations);
        var limited = Start(DungeonExample.Restricted);
        limited.PlayToDecision();
        Assert.Contains(limited.Log, e => e.Text.Contains("временно недоступна"));
        Assert.Equal(2, limited.CompletedTrips);
        Assert.Equal(2, limited.DungeonResults.Registrations);
    }

    /// <summary>Случайный выбор охватывает все допустимые учебные карты.</summary>
    [Fact]
    public void MapPoolIsValidatedAndRandomUsesAllTestMaps()
    {
        var plan = new DungeonPlan { Mines = false, Fort = true, Gardens = true };
        Assert.Equal(new[] { DungeonPlan.Keep, DungeonPlan.Grove }, plan.Maps);
        Assert.Equal(3, (plan with { Random = true }).Maps.Length);
        var invalid = plan with { Gardens = false, Fort = false };
        Assert.Throws<InvalidDataException>(invalid.Check);
        Assert.False(plan.AutoAccept);
        var random = new PveProfile("Арт", "Свет", null)
        {
            Mode = PveMode.Queue, Dungeon = new() { Random = true, Limit = 10,
                AutoAccept = true, QueueExample = DungeonExample.Ordinary }
        };
        string[] Draws()
        {
            var run = new PveSession(random);
            run.PlayToDecision();
            return run.Log.Where(e => e.Text.StartsWith("Приглашение · ")).Select(e => e.Text).ToArray();
        }
        var first = Draws();
        Assert.Equal(10, first.Length);
        Assert.True(first.Distinct().Count() > 1);
        Assert.Equal(first, Draws());
    }
}
