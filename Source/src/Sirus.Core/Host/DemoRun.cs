using Sirus.Core.Logic;

namespace Sirus.Core.Host;

public sealed record DemoRunReport(SessionReport Totals, SessionSummary Session);

/// <summary>Aggregates completed runs of the technical host, independently of profession events.</summary>
public sealed class DemoRun(TimeProvider time)
{
    private readonly SessionJournal _journal = new();
    private long _pausedAt;
    private SessionReport _totals = new(0, 0, 0, 0, TimeSpan.Zero);
    private DemoRunReport? _report;
    public SessionState State => _journal.State;

    public void Pause(SessionReport segment)
    {
        _journal.Pause(_journal.Elapsed + segment.Elapsed);
        AddCounters(segment);
        _pausedAt = time.GetTimestamp();
    }

    public void Resume() => _journal.Resume(_journal.Elapsed + time.GetElapsedTime(_pausedAt));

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

    private void AddCounters(SessionReport segment) => _totals = new(
        _totals.Snapshots + segment.Snapshots, _totals.Plans + segment.Plans,
        _totals.Events + segment.Events, _totals.Timeouts + segment.Timeouts, _journal.Active);
}
