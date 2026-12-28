using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Logic;

/// <summary>Категория записи для разделения переходов, попыток, результатов и служебных сообщений.</summary>
public enum JournalKind { Start, Pause, Resume, Stop, Attempt, Success, Empty, Skip, Error, Notice }

/// <summary>Время с начала, активное время и текст события. Номер попытки связывает запрос и результат.</summary>
public sealed record JournalEntry(TimeSpan At, TimeSpan Active, JournalKind Kind, string Text, int? AttemptId = null);

/// <summary>Итог с неизменяемой историей и одной причиной завершения.</summary>
public sealed record SessionSummary(TimeSpan Active, TimeSpan Paused, string Reason, ImmutableArray<JournalEntry> Entries)
{
    /// <summary>Полное время вместе с паузами.</summary>
    public TimeSpan Elapsed => Active + Paused;
}

/// <summary>Ведёт журнал одного сеанса. Время от начала передаёт вызывающая сторона.</summary>
public sealed class SessionJournal
{
    private readonly List<JournalEntry> _entries = [new(TimeSpan.Zero, TimeSpan.Zero, JournalKind.Start, "Запуск")];
    /// <summary>Состояние только этого сеанса. Первая запись журнала фиксирует запуск.</summary>
    public SessionState State { get; private set; } = Fsm.Next(SessionState.Stopped, SessionCommand.Start);
    /// <summary>Сумма интервалов работы без пауз.</summary>
    public TimeSpan Active { get; private set; }
    /// <summary>Суммарное ожидание в состоянии паузы.</summary>
    public TimeSpan Paused { get; private set; }
    /// <summary>Текущая точка общей шкалы времени сеанса.</summary>
    public TimeSpan Elapsed => Active + Paused;
    /// <summary>После завершения содержит итог. До остановки значение отсутствует.</summary>
    public SessionSummary? Summary { get; private set; }
    // Даём страницам просмотр без права редактировать историю.
    internal IReadOnlyList<JournalEntry> Entries => _entries.AsReadOnly();

    /// <summary>Принимает время от старта, а не длину шага. Назад по шкале двигаться нельзя.</summary>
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

    /// <summary>Закрывает активный интервал и записывает причину паузы.</summary>
    public void Pause(TimeSpan at, string message = "Пауза") =>
        Transition(at, SessionCommand.Pause, JournalKind.Pause, message);

    /// <summary>Относит прошедший с паузы интервал к ожиданию и возобновляет учёт работы.</summary>
    public void Resume(TimeSpan at) =>
        Transition(at, SessionCommand.Resume, JournalKind.Resume, "Продолжить");

    /// <summary>Закрывает журнал. Повторная остановка возвращает тот же итог без второй записи.</summary>
    public SessionSummary Stop(TimeSpan at, string reason)
    {
        if (Summary is not null)
            return Summary;
        Transition(at, SessionCommand.Stop, JournalKind.Stop, reason);
        return Summary = new SessionSummary(Active, Paused, reason, _entries.ToImmutableArray());
    }

    // Обычные события во время паузы не записываются. Переходы оформляет только Transition.
    internal void Add(JournalKind kind, string text, int? attemptId = null)
    {
        if (State != SessionState.Running || kind is JournalKind.Start or JournalKind.Pause or JournalKind.Resume or JournalKind.Stop)
            throw new InvalidOperationException("Запись не относится к активной части сеанса.");
        _entries.Add(new(Elapsed, Active, kind, text, attemptId));
    }

    // Сначала проверяем команду, затем относим интервал к старому состоянию и меняем состояние.
    private void Transition(TimeSpan at, SessionCommand command, JournalKind kind, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        var next = Fsm.Next(State, command);
        Advance(at);
        State = next;
        _entries.Add(new(at, Active, kind, message));
    }
}
