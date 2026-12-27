namespace Sirus.Core.Logic;

public sealed record CollectionReport(SessionSummary Session, int Goal, int Collected, int? FreeSlots)
{
    public int Missing => Math.Max(0, Goal - Collected);
    public double? PerActiveHour => Session.Active == TimeSpan.Zero
        ? null : Collected / Session.Active.TotalHours;
    public string SlotsText => FreeSlots?.ToString() ?? "Нет данных";
}

/// <summary>Consumes explicit profession observations only. No host tick or input command is a result.</summary>
public sealed class CollectionSession
{
    private readonly SessionJournal _journal = new();
    private readonly int _goal;
    private readonly TimeSpan? _limit;
    private readonly int _reserve;
    private readonly bool _stopWhenFull;
    private int _collected;
    private int? _freeSlots;

    public CollectionSession(int goal, TimeSpan? activeLimit, int reservedSlots,
        int? freeSlots, bool stopWhenFull)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(goal);
        ArgumentOutOfRangeException.ThrowIfNegative(reservedSlots);
        if (activeLimit <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(activeLimit));
        if (freeSlots is < 0)
            throw new ArgumentOutOfRangeException(nameof(freeSlots));

        _goal = goal;
        _limit = activeLimit;
        _reserve = reservedSlots;
        _freeSlots = freeSlots;
        _stopWhenFull = stopWhenFull;
        CheckProgress();
    }

    public SessionState State => _journal.State;
    public TimeSpan Elapsed => _journal.Elapsed;
    public int Collected => _collected;
    public CollectionReport? Report { get; private set; }

    // Apply a missed time boundary at the deadline itself, before counting a late event.
    public bool Advance(TimeSpan at)
    {
        if (Report is not null)
            return false;
        if (State == SessionState.Running && _limit is { } limit)
        {
            var remaining = limit - _journal.Active;
            if (at >= Elapsed && at - Elapsed >= remaining)
            {
                _journal.Advance(Elapsed + remaining);
                Finish("Истёк лимит времени");
                return false;
            }
        }
        _journal.Advance(at);
        return State == SessionState.Running;
    }

    public bool Pause(TimeSpan at, string reason = "Пауза")
    {
        if (State != SessionState.Running || !Advance(at))
            return false;
        _journal.Pause(at, reason);
        return true;
    }

    public bool Resume(TimeSpan at)
    {
        if (State != SessionState.Paused)
            return false;
        _journal.Resume(at);
        return true;
    }

    internal bool Note(TimeSpan at, JournalKind kind, string message, int? attempt = null)
    {
        if (State != SessionState.Running || !Advance(at))
            return false;
        _journal.Add(kind, message, attempt);
        return true;
    }

    public bool RecordResult(TimeSpan at, int targetQuantity, int? freeSlots, JournalKind kind,
        string message, int? attempt = null)
    {
        if (State != SessionState.Running)
            return false;
        ArgumentOutOfRangeException.ThrowIfNegative(targetQuantity);
        if (freeSlots is < 0)
            throw new ArgumentOutOfRangeException(nameof(freeSlots));
        if (kind is not (JournalKind.Success or JournalKind.Empty or JournalKind.Error or JournalKind.Skip)
            || (targetQuantity > 0 && kind != JournalKind.Success))
            throw new ArgumentException("Только подтверждённый результат может увеличить добычу.", nameof(kind));
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        int next = checked(_collected + targetQuantity);
        if (!Note(at, kind, message, attempt))
            return false;
        _collected = next;
        _freeSlots = freeSlots;
        CheckProgress();
        return true;
    }

    public CollectionReport Stop(TimeSpan at, string reason)
    {
        if (Report is null)
            Advance(at);
        return Report ?? Finish(reason);
    }

    private void CheckProgress()
    {
        if (_collected >= _goal)
            Finish("Цель достигнута");
        else if (_freeSlots <= _reserve && (_stopWhenFull || _reserve > 0))
            Finish(_reserve == 0 ? "Сумки заполнены" : "Достигнут резерв мест в сумках");
    }

    private CollectionReport Finish(string reason) =>
        Report ??= new(_journal.Stop(Elapsed, reason), _goal, _collected, _freeSlots);
}
