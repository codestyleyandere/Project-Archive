using System.Collections.Immutable;

namespace Sirus.Core.Logic;

public enum JournalKind { Start, Pause, Resume, Stop, Attempt, Success, Empty, Skip, Error, Notice }

public sealed record JournalEntry(TimeSpan At, TimeSpan Active, JournalKind Kind, string Text, int? AttemptId = null);

public sealed record SessionSummary(TimeSpan Active, TimeSpan Paused, string Reason, ImmutableArray<JournalEntry> Entries)
{
    public TimeSpan Elapsed => Active + Paused;
}

/// <summary>One session, using elapsed time from its start. The caller owns the time source.</summary>
public sealed class SessionJournal
{
    private readonly List<JournalEntry> _entries = [new(TimeSpan.Zero, TimeSpan.Zero, JournalKind.Start, "Запуск")];
    public SessionState State { get; private set; } = Fsm.Next(SessionState.Stopped, SessionCommand.Start);
    public TimeSpan Active { get; private set; }
    public TimeSpan Paused { get; private set; }
    public TimeSpan Elapsed => Active + Paused;
    public SessionSummary? Summary { get; private set; }
    internal IReadOnlyList<JournalEntry> Entries => _entries.AsReadOnly();

    public void Advance(TimeSpan at)
    {
        if (State == SessionState.Stopped)
            throw new InvalidOperationException("Сеанс завершён.");
        if (at < Elapsed)
            throw new ArgumentOutOfRangeException(nameof(at), "Время события меньше предыдущего.");
        var delta = at - Elapsed;
        if (State == SessionState.Paused)
            Paused += delta;
        else
            Active += delta;
    }

    public void Pause(TimeSpan at, string message = "Пауза") =>
        Transition(at, SessionCommand.Pause, JournalKind.Pause, message);

    public void Resume(TimeSpan at) =>
        Transition(at, SessionCommand.Resume, JournalKind.Resume, "Продолжить");

    public SessionSummary Stop(TimeSpan at, string reason)
    {
        if (Summary is not null)
            return Summary;
        Transition(at, SessionCommand.Stop, JournalKind.Stop, reason);
        return Summary = new SessionSummary(Active, Paused, reason, _entries.ToImmutableArray());
    }

    internal void Add(JournalKind kind, string text, int? attemptId = null)
    {
        if (State != SessionState.Running || kind is JournalKind.Start or JournalKind.Pause or JournalKind.Resume or JournalKind.Stop)
            throw new InvalidOperationException("Запись не относится к активной части сеанса.");
        _entries.Add(new(Elapsed, Active, kind, text, attemptId));
    }

    private void Transition(TimeSpan at, SessionCommand command, JournalKind kind, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        var next = Fsm.Next(State, command);
        Advance(at);
        State = next;
        _entries.Add(new(at, Active, kind, message));
    }
}
