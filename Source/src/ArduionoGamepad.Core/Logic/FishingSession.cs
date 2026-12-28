using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Logic;

/// <summary>Возможные исходы одного учебного заброса. Только целевая рыба приближает к цели.</summary>
public enum CatchKind { TargetFish, OtherItem, Empty, Error }

/// <summary>Параметры одной пробы, включая запас наживки и ограничения общего сеанса сбора.</summary>
public sealed record FishingPlan(CharacterProfiles Character, int Goal = 3,
    TimeSpan? ActiveLimit = null, int Reserve = 0, int? FreeSlots = 18, int Bait = 5, int SpareBait = 0);

/// <summary>Раздельный учёт забросов, предметов и ошибок для воспроизводимого примера.</summary>
public sealed record FishingReport(Guid Id, DateTimeOffset CreatedAt, string Character,
    string Profile, ProfileChoice Settings, int Casts, int SuccessfulCasts, int OtherItems,
    int EmptyCasts, int Skipped, int Errors, int BaitLeft, CollectionReport Result)
{
    /// <summary>Признак учебного источника сохраняется вместе с результатами.</summary>
    public bool IsDemo => true;
}

/// <summary>Обрабатывает локальный пример рыбалки. Сценарий не отправляет команды ввода.</summary>
public sealed class FishingSession
{
    private readonly FishingPlan _plan;
    private readonly CollectionSession _session;
    private readonly HashSet<int> _seen = [];
    private readonly TimeProvider _clock;
    private int? _pending;
    private int _spareBait;
    private int _successful, _otherItems, _empty, _skipped, _errors;
    private FishingReport? _report;
    private bool _hasRod = true;

    /// <summary>Проверяет запас и задаёт общие лимиты. Источник времени можно заменить в тестах.</summary>
    public FishingSession(FishingPlan plan, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(plan.Character);
        ArgumentOutOfRangeException.ThrowIfNegative(plan.Bait);
        ArgumentOutOfRangeException.ThrowIfNegative(plan.SpareBait);
        _plan = plan;
        _clock = clock ?? TimeProvider.System;
        _session = new CollectionSession(plan.Goal, plan.ActiveLimit, plan.Reserve,
            plan.FreeSlots, plan.Character.Fishing.StopWhenFull);
        BaitLeft = plan.Bait;
        _spareBait = plan.SpareBait;
    }

    /// <summary>Число начатых попыток, для которых потрачена наживка.</summary>
    public int Casts { get; private set; }
    /// <summary>Остаток основного запаса без ещё не использованного резерва.</summary>
    public int BaitLeft { get; private set; }
    /// <summary>Число единиц целевой рыбы, не количество успешных забросов.</summary>
    public int Collected => _session.Collected;
    /// <summary>Состояние общего сеанса с учётом потери удочки.</summary>
    public SessionState State => _session.State;
    /// <summary>Отметка последнего принятого события от начала примера.</summary>
    public TimeSpan Elapsed => _session.Elapsed;

    /// <summary>Фиксирует идентификатор и время только при первом запросе завершённого отчёта.</summary>
    public FishingReport? Report
    {
        get
        {
            if (_session.Report is not { } result)
                return null;
            var settings = _plan.Character.Fishing;
            return _report ??= new FishingReport(Guid.NewGuid(), _clock.GetUtcNow(), _plan.Character.Name,
                ProfessionInfo.For(Profession.Fishing).ProfileName(settings.Number), settings, Casts,
                _successful, _otherItems, _empty, _skipped, _errors, BaitLeft, result);
        }
    }

    // Если цель пропущена или условия не выполнены, не расходуем наживку и не считаем заброс.
    /// <summary>Принимает новый номер попытки. Дубликаты и вторая незавершённая попытка отклоняются.</summary>
    public bool BeginCast(int id, TimeSpan at, bool inPool = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        if (_pending.HasValue || _seen.Contains(id) || State != SessionState.Running || !_session.Advance(at))
            return false;
        _seen.Add(id);
        if (_plan.Character.Fishing.Second && !inPool)
        {
            _session.Note(at, JournalKind.Skip, "Вне косяка", id);
            _skipped++;
            return false;
        }
        if (BaitLeft == 0 && _plan.Character.Fishing.First && _spareBait > 0)
        {
            BaitLeft = _spareBait;
            _spareBait = 0;
            _session.Note(at, JournalKind.Notice, $"Наживка обновлена · {BaitLeft} шт.");
        }
        if (BaitLeft == 0)
        {
            _session.Note(at, JournalKind.Error, "Нет наживки", id);
            _errors++;
            _session.Stop(at, "Нет наживки");
            return false;
        }
        _pending = id;
        Casts++;
        BaitLeft--;
        _session.Note(at, JournalKind.Attempt, $"Заброс {Casts}", id);
        return true;
    }

    /// <summary>Учитывает ответ только на ожидаемый заброс. Посторонние предметы записываются отдельно.</summary>
    public bool FinishCast(int id, TimeSpan at, CatchKind kind, int quantity, int? freeSlots,
        string? error = null)
    {
        if (_pending != id || State != SessionState.Running)
            return false;
        var (entry, text) = kind switch
        {
            CatchKind.TargetFish when quantity > 0 => (JournalKind.Success, $"Нужная рыба · {quantity} шт."),
            CatchKind.OtherItem when quantity > 0 => (JournalKind.Success, $"Посторонний предмет · {quantity} шт."),
            CatchKind.Empty when quantity == 0 => (JournalKind.Empty, "Без улова"),
            CatchKind.Error when quantity == 0 && !string.IsNullOrWhiteSpace(error) => (JournalKind.Error, error),
            _ => throw new ArgumentException("Результат и количество не согласованы.")
        };
        int nextOther = kind == CatchKind.OtherItem ? checked(_otherItems + quantity) : _otherItems;
        if (!_session.RecordResult(at, kind == CatchKind.TargetFish ? quantity : 0, freeSlots, entry, text, id))
            return false;
        _pending = null;
        _otherItems = nextOther;
        if (kind is CatchKind.TargetFish or CatchKind.OtherItem)
            _successful++;
        else if (kind == CatchKind.Empty)
            _empty++;
        else
            _errors++;
        return true;
    }

    /// <summary>Сохраняет ожидаемую попытку на время обычной паузы.</summary>
    public bool Pause(TimeSpan at) => _session.Pause(at);
    /// <summary>Разрешает продолжение только после возвращения удочки.</summary>
    public bool Resume(TimeSpan at) => _hasRod && _session.Resume(at);
    /// <summary>Передаёт отметку общего времени для проверки лимита даже без улова.</summary>
    public bool Advance(TimeSpan at) => _session.Advance(at);

    /// <summary>Прерывает ожидаемый заброс с записью ошибки и переводит сеанс на паузу.</summary>
    public bool LoseRod(TimeSpan at)
    {
        if (!_hasRod || State != SessionState.Running || !_session.Advance(at))
            return false;
        _hasRod = false;
        if (_pending is { } id)
        {
            _session.Note(at, JournalKind.Error, "Заброс прерван", id);
            _errors++;
            _pending = null;
        }
        return _session.Pause(at, _plan.Character.Fishing.Third ? "Удочка потеряна · На паузе" : "На паузе");
    }

    /// <summary>Отмечает возврат удочки. Команда продолжения требуется отдельно.</summary>
    public bool RestoreRod(TimeSpan at)
    {
        if (_hasRod || State != SessionState.Paused)
            return false;
        _session.Advance(at);
        _hasRod = true;
        return true;
    }

    /// <summary>Завершает сбор и возвращает единственный отчёт с причиной остановки.</summary>
    public FishingReport Stop(TimeSpan at, string reason = "Остановлено пользователем")
    {
        _session.Stop(at, reason);
        return Report!;
    }
}
