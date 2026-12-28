using ArduionoGamepad.Core.Logic;

namespace ArduionoGamepad.Core.Host;

/// <summary>Объединяет счётчики вычислений и журнал работы с паузами.</summary>
public sealed record DemoRunReport(SessionReport Totals, SessionSummary Session);

/// <summary>Собирает итоги запусков технического стенда отдельно от журнала профессий.</summary>
public sealed class DemoRun(TimeProvider time)
{
    private readonly SessionJournal _journal = new();
    private long _pausedAt;
    private SessionReport _totals = new(0, 0, 0, 0, TimeSpan.Zero);
    private DemoRunReport? _report;
    /// <summary>Состояние команд консоли берётся из журнала.</summary>
    public SessionState State => _journal.State;

    /// <summary>Добавляет завершённый отрезок к итогам и запоминает начало паузы.</summary>
    public void Pause(SessionReport segment)
    {
        _journal.Pause(_journal.Elapsed + segment.Elapsed);
        AddCounters(segment);
        _pausedAt = time.GetTimestamp();
    }

    /// <summary>Вычисляет длительность паузы по монотонной шкале поставщика времени.</summary>
    public void Resume() => _journal.Resume(_journal.Elapsed + time.GetElapsedTime(_pausedAt));

    /// <summary>При остановке на паузе последний отрезок уже учтён. Повторная команда не удваивает итог.</summary>
    public DemoRunReport Stop(SessionReport? lastSegment, string reason)
    {
        if (_report is not null)
            return _report;
        if ((lastSegment is null) != (State == SessionState.Paused))
            throw new InvalidOperationException("Отрезок не соответствует состоянию сеанса.");

        var at = _journal.Elapsed + (lastSegment?.Elapsed ?? time.GetElapsedTime(_pausedAt));
        var summary = _journal.Stop(at, reason);
        if (lastSegment is not null)
            AddCounters(lastSegment);
        return _report = new DemoRunReport(_totals, summary);
    }

    // Складываем счётчики отдельных отрезков и учитываем только активную длительность.
    private void AddCounters(SessionReport segment) => _totals = new(
        _totals.Snapshots + segment.Snapshots, _totals.Plans + segment.Plans,
        _totals.Events + segment.Events, _totals.Timeouts + segment.Timeouts, _journal.Active);
}
