namespace ArduionoGamepad.Core.Logic;

/// <summary>Сколько добыто, сколько осталось и почему закончился сеанс сбора.</summary>
public sealed record CollectionReport(SessionSummary Session, int Goal, int Collected, int? FreeSlots)
{
    /// <summary>Остаток цели. Излишек добычи не даёт отрицательного значения.</summary>
    public int Missing => Math.Max(0, Goal - Collected);
    /// <summary>Темп по времени без пауз. При нулевой длительности оценка отсутствует.</summary>
    public double? PerActiveHour => Session.Active == TimeSpan.Zero
        ? null : Collected / Session.Active.TotalHours;
    /// <summary>Выводит число мест либо явное указание об отсутствии измерения.</summary>
    public string SlotsText => FreeSlots?.ToString() ?? "Нет данных";
}

/// <summary>Учитывает подтверждённые события профессии. Шаг таймера и запрос действия не увеличивают добычу.</summary>
public sealed class CollectionSession
{
    private readonly SessionJournal _journal = new();
    private readonly int _goal;
    private readonly TimeSpan? _limit;
    private readonly int _reserve;
    private readonly bool _stopWhenFull;
    private int _collected;
    private int? _freeSlots;

    /// <summary>
    /// Проверяет цель, лимит и сумки до первой попытки. Старт с исчерпанным резервом может сразу дать отчёт.
    /// </summary>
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

    /// <summary>Состояние из журнала, общего для всех операций сбора.</summary>
    public SessionState State => _journal.State;
    /// <summary>Время от начала с учётом пауз.</summary>
    public TimeSpan Elapsed => _journal.Elapsed;
    /// <summary>Сумма подтверждённых количеств целевого ресурса.</summary>
    public int Collected => _collected;
    /// <summary>Заполняется один раз после остановки по команде, цели, времени или месту.</summary>
    public CollectionReport? Report { get; private set; }

    // Сначала фиксируем истечение срока, только потом проверяем запоздавшее событие.
    /// <summary>Учитывает время от начала. Возвращает истину, если событие ещё можно принять.</summary>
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

    /// <summary>Ставит сбор на паузу, если до этой отметки не наступил предел времени.</summary>
    public bool Pause(TimeSpan at, string reason = "Пауза")
    {
        if (State != SessionState.Running || !Advance(at))
            return false;
        _journal.Pause(at, reason);
        return true;
    }

    /// <summary>Возобновляет только приостановленный сеанс, не расходуя лимит на паузу.</summary>
    public bool Resume(TimeSpan at)
    {
        if (State != SessionState.Paused)
            return false;
        _journal.Resume(at);
        return true;
    }

    // Служебная запись не начисляет предметов и подчиняется ограничениям времени.
    internal bool Note(TimeSpan at, JournalKind kind, string message, int? attempt = null)
    {
        if (State != SessionState.Running || !Advance(at))
            return false;
        _journal.Add(kind, message, attempt);
        return true;
    }

    /// <summary>Проверяет тип результата до изменения счётчиков. Только успех допускает прирост целевой добычи.</summary>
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

    /// <summary>Сохраняет исходную причину завершения при повторной остановке.</summary>
    public CollectionReport Stop(TimeSpan at, string reason)
    {
        if (Report is null)
            Advance(at);
        return Report ?? Finish(reason);
    }

    // При одновременном выполнении двух условий достижение цели важнее заполнения сумок.
    private void CheckProgress()
    {
        if (_collected >= _goal)
            Finish("Цель достигнута");
        else if (_freeSlots <= _reserve && (_stopWhenFull || _reserve > 0))
            Finish(_reserve == 0 ? "Сумки заполнены" : "Достигнут резерв мест в сумках");
    }

    // Один итог используется и в интерфейсе, и при сохранении отчёта.
    private CollectionReport Finish(string reason) =>
        Report ??= new(_journal.Stop(Elapsed, reason), _goal, _collected, _freeSlots);
}
