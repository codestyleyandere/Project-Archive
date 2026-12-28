using ArduionoGamepad.Core.Logic;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Учёт времени, вместимости сумок и итогов сбора на примерах.</summary>
public sealed class CollectionSessionTests
{
    // Переводит минуты сценария во время сеанса.
    private static TimeSpan Minute(int minutes) => TimeSpan.FromMinutes(minutes);

    /// <summary>При достижении резерва итог фиксируется и больше не меняется.</summary>
    [Fact]
    public void ReserveStopsFirstAndNoLaterEventChangesTheReport()
    {
        var session = new CollectionSession(3, Minute(10), 2, 4, true);
        Assert.True(session.RecordResult(Minute(1), 1, 3, JournalKind.Success, "Получена рыба"));
        Assert.True(session.RecordResult(Minute(2), 0, 2, JournalKind.Success, "Другой предмет"));
        var report = Assert.IsType<CollectionReport>(session.Report);
        Assert.Equal(2, report.Missing);
        Assert.Equal("Достигнут резерв мест в сумках", report.Session.Reason);
        Assert.False(session.RecordResult(Minute(3), 2, 0, JournalKind.Success, "Поздний результат"));
        Assert.Same(report, session.Stop(Minute(11), "Поздняя остановка"));
        Assert.Equal(1, report.Collected);
        Assert.Single(report.Session.Entries, e => e.Kind == JournalKind.Stop);
    }

    /// <summary>Неизвестная вместимость отличается от нуля, скорость требует времени.</summary>
    [Fact]
    public void UnknownSpaceIsNotZeroAndZeroActiveTimeHasNoRate()
    {
        var session = new CollectionSession(3, null, 2, null, true);
        Assert.Equal(SessionState.Running, session.State);
        Assert.True(session.RecordResult(TimeSpan.Zero, 3, null, JournalKind.Success, "Успех"));
        var report = Assert.IsType<CollectionReport>(session.Report);
        Assert.Equal("Нет данных", report.SlotsText);
        Assert.Null(report.PerActiveHour);
        Assert.Equal(0, report.Missing);
        Assert.Equal("Цель достигнута", report.Session.Reason);
    }

    /// <summary>Запоздалое событие после паузы учитывает точную границу лимита.</summary>
    [Fact]
    public void LateEventsStopExactlyAtTheActiveLimitAfterPause()
    {
        var session = new CollectionSession(3, Minute(6), 0, 5, true);
        session.RecordResult(Minute(1), 2, 4, JournalKind.Success, "Успех");
        Assert.True(session.Pause(Minute(4)));
        Assert.False(session.Advance(Minute(8)));
        Assert.Null(session.Report);
        Assert.False(session.RecordResult(Minute(9), 1, 3, JournalKind.Success, "Во время паузы"));
        Assert.True(session.Resume(Minute(10)));
        Assert.False(session.RecordResult(Minute(15), 1, 3, JournalKind.Success, "Слишком поздно"));
        var report = Assert.IsType<CollectionReport>(session.Report);
        Assert.Equal("Истёк лимит времени", report.Session.Reason);
        Assert.Equal(Minute(6), report.Session.Active);
        Assert.Equal(Minute(6), report.Session.Paused);
        Assert.Equal(20d, report.PerActiveHour);
        Assert.Equal(1, report.Missing);
    }

    /// <summary>Результат при одновременном достижении двух ограничений однозначен.</summary>
    [Fact]
    public void ExactDeadlineAndFullBagsHaveDeterministicPrecedence()
    {
        var timed = new CollectionSession(1, Minute(1), 0, 1, true);
        Assert.False(timed.RecordResult(Minute(1), 1, 0, JournalKind.Success, "Поздно"));
        Assert.Equal("Истёк лимит времени", timed.Report?.Session.Reason);
        var quota = new CollectionSession(1, null, 0, 1, true);
        quota.RecordResult(Minute(1), 2, 0, JournalKind.Success, "Две единицы");
        Assert.Equal("Цель достигнута", quota.Report?.Session.Reason);
        Assert.Equal(2, quota.Collected);
        Assert.Equal(0, quota.Report?.Missing);
    }

    /// <summary>Полная сумка и заданный резерв проверяются по отдельности.</summary>
    [Fact]
    public void EmptySpaceAndExplicitReservationRespectTheirOwnRules()
    {
        Assert.Equal("Сумки заполнены", new CollectionSession(1, null, 0, 0, true).Report?.Session.Reason);
        Assert.Null(new CollectionSession(1, null, 0, 0, false).Report);
        Assert.NotNull(new CollectionSession(1, null, 1, 1, false).Report);
    }

    /// <summary>Некорректные исходные значения не участвуют в подсчёте.</summary>
    [Fact]
    public void InvalidDataCannotBeCounted()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CollectionSession(0, null, 0, null, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CollectionSession(1, Minute(0), 0, 2, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CollectionSession(1, null, -1, 2, false));
        var session = new CollectionSession(1, null, 0, 1, true);
        Assert.Throws<ArgumentException>(() => session.RecordResult(Minute(1), 1, 2, JournalKind.Attempt, "Команда"));
        Assert.Throws<ArgumentException>(() => session.RecordResult(Minute(1), 1, 2, JournalKind.Error, "Ошибка"));
        Assert.Equal(0, session.Collected);
        Assert.Equal(TimeSpan.Zero, session.Elapsed);
    }
}
