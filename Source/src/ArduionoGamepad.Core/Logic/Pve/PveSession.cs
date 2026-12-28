using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Logic.Pve;

// Один локальный сеанс. Библиотекой ротаций владеет окно WPF.
/// <summary>Вход одного учебного поединка. Факт нападения отличает самооборону от обычной цели.</summary>
public readonly record struct Encounter(string Opponent, bool Attacked, int Enemies = 1, bool Boss = false);

// Подпись сама по себе не подтверждает поражение. Отдельно нужны переход здоровья
// через ноль и хотя бы один описанный эффект в этой же учебной встрече.
/// <summary>Итог расчёта ротации. Текст рекомендации и применённые эффекты учитываются отдельно.</summary>
public sealed record EncounterOutcome(string? Suggestion, int InitialHealth, int Health, int Effects,
    TimeSpan Duration, string Reason)
{
    /// <summary>Победа требует исходно живой цели, хотя бы одного эффекта и нулевого остатка здоровья.</summary>
    public bool Defeated => InitialHealth is > 0 and <= 100 && Health == 0 && Effects > 0;
}

/// <summary>
/// Общий ход локальной тренировки. Предметы, охота, задания и подземелья описаны в отдельных частях класса.
/// </summary>
public sealed partial class PveSession
{
    private readonly SessionJournal _journal = new();
    private readonly Func<Encounter, EncounterOutcome>? _resolve;
    private readonly HashSet<(string Kind, string Id)> _received = [];
    private readonly DateTimeOffset _started = DateTimeOffset.Now;

    /// <summary>Объединяет события и вещи одной тренировки. Для ручной партии берётся номер предпросмотра.</summary>
    public Guid Id { get; } = Guid.NewGuid();
    /// <summary>Снимок проверенных параметров на момент старта с учётом режима прокачки.</summary>
    public PveProfile Profile { get; }
    /// <summary>Общее состояние выполнения. Внутренние фазы хранятся отдельно.</summary>
    public SessionState State => _journal.State;
    /// <summary>Прошедшее время сценария без пауз.</summary>
    public TimeSpan Active => _journal.Active;
    /// <summary>Хронология для окна и отчёта без возможности изменить её извне.</summary>
    public IReadOnlyList<JournalEntry> Log => _journal.Entries;
    /// <summary>Последнее пояснение, которое показывает строка состояния.</summary>
    public string Current { get; private set; } = "Пример готов к запуску";
    /// <summary>Последнее объяснение пропуска доступно и после появления нового события.</summary>
    public string? LastSkip { get; private set; }
    /// <summary>Единственный итог после завершения, до остановки отсутствует.</summary>
    public PveReport? Report { get; private set; }
    /// <summary>Разрешены события активной части журнала.</summary>
    public bool Running => State == SessionState.Running;
    /// <summary>Таймер ждёт явного ответа пользователя, сохраняя фазу и состояние сеанса.</summary>
    public bool WaitingForPlayer { get; private set; }
    /// <summary>Текущий остаток места в тестовых сумках.</summary>
    public int FreeSlots { get; private set; }
    /// <summary>Сумма длительности рассчитанных поединков.</summary>
    public TimeSpan CombatTime { get; private set; }
    /// <summary>Суммарное число применённых эффектов по всем встречам.</summary>
    public int AppliedEffects { get; private set; }

    /// <summary>Открывает сеанс с необязательной подсказкой. Одна рекомендация не подтверждает победу.</summary>
    public PveSession(PveProfile profile, Func<Encounter, string?>? preview = null, BagReview? review = null,
        QuestProgress? saved = null)
        : this(profile, review, saved, preview == null ? null : encounter =>
            new(preview(encounter), 100, 100, 0, TimeSpan.Zero, "Только рекомендация. Нет подтверждённого эффекта.")) { }

    /// <summary>Создаёт тренировку с явным расчётом исхода боя и необязательной контрольной точкой.</summary>
    public static PveSession Training(PveProfile profile, Func<Encounter, EncounterOutcome> resolve,
        BagReview? review = null, QuestProgress? saved = null) => new(profile, review, saved, resolve);

    // Здесь сходятся оба пути старта. Настройки и обработчик проверяются до создания первого события.
    private PveSession(PveProfile profile, BagReview? review, QuestProgress? saved,
        Func<Encounter, EncounterOutcome>? resolve)
    {
        profile.Check();
        if (profile.NeedsRotation && (profile.Rotation == null || resolve == null))
            throw new InvalidDataException("Выберите сохранённую ротацию этой специализации.");
        // Эти значения действуют до конца сеанса. Настройки самостоятельных режимов остаются прежними.
        Profile = profile.Combined ? profile.Leveling.ForRun(profile) : profile;
        _resolve = resolve;
        if (profile.Mode == PveMode.Disenchant && review != null)
            Id = review.Id;
        _salvage = new(Profile.Salvage, Profile.Character, Id);
        if (profile.IsRoute)
            PrepareRoute();
        FreeSlots = Plan.FreeSlots;
        Note("Демо · локальные события · " + profile.Character + " / " + profile.Spec);
        switch (profile.Mode)
        {
            case PveMode.Hunt:
            case PveMode.Skin:
            case PveMode.MobRoute:
            case PveMode.SkinRoute:
            case PveMode.ClothRoute:
            case PveMode.DungeonRoute:
                StartHunt();
                break;
            case PveMode.Disenchant:
                StartBags(review);
                break;
            case PveMode.Quest:
                StartQuests(saved);
                break;
            case PveMode.Leveling:
                StartLeveling(saved);
                break;
            case PveMode.Queue:
            case PveMode.Dungeon:
                Register();
                break;
        }
    }

    /// <summary>Описание условия завершения для текущего режима.</summary>
    public string Goal => DescribeGoal(Profile);
    /// <summary>Строит одинаковую подпись цели для предпросмотра и работающего сеанса.</summary>
    public static string DescribeGoal(PveProfile profile) => profile.Mode switch
    {
        PveMode.SkinRoute or PveMode.ClothRoute or PveMode.MobRoute => $"Круги · {profile.Routes.Active?.Repeats ?? 0}",
        PveMode.DungeonRoute => $"Прохождения · {profile.Routes.Active?.Repeats ?? 0}",
        PveMode.Skin => $"Кожа · {profile.Hunt.SkinGoal} ед.",
        PveMode.Disenchant => "Разобрать выбранное",
        PveMode.Leveling => "Достичь уровня 40",
        PveMode.Quest => $"Достичь уровня {profile.Quest.Target}",
        PveMode.Queue or PveMode.Dungeon => $"Прохождения · лимит {profile.Dungeon.Limit}",
        _ => profile.Hunt.Goal switch
        {
            HuntGoal.Leather => $"Кожа · {profile.Hunt.Amount} ед.",
            HuntGoal.Loot => $"Обычная добыча · {profile.Hunt.Amount} шт.",
            HuntGoal.Minutes => $"Активное время · {profile.Hunt.Minutes} мин",
            _ => $"Целевые убийства · {profile.Hunt.Amount}"
        }
    };

    /// <summary>Представление прогресса в единицах выбранной задачи.</summary>
    public string Progress => Profile.Mode switch
    {
        _ when Profile.IsRoute => $"{_finishedLaps}/{_route!.Repeats}",
        PveMode.Skin => $"{Leather}/{Plan.SkinGoal}",
        PveMode.Disenchant => $"{Disenchanted}/{_batchSize}",
        PveMode.Quest or PveMode.Leveling => $"{Book.Level}/{Profile.Quest.Target}",
        PveMode.Queue or PveMode.Dungeon => $"{CompletedTrips}/{Profile.Dungeon.Limit}",
        _ => Plan.Goal == HuntGoal.Minutes
            ? $"{(int)Active.TotalMinutes}/{Plan.Minutes} мин" : $"{HuntValue}/{Plan.Amount}"
    };

    /// <summary>Фиксирует счётчики и результаты задействованных частей на момент чтения.</summary>
    public PveTotals Totals => new(Kills, Defenses, Loot, Skinned, Leather, Skipped, Deaths, FreeSlots,
        Idle, _bySpecies.ToImmutableDictionary(), Disenchanted, _salvage.Materials, NeedsBagCheck,
        Profile.UsesQuests ? new(Book, Experience, QuestsCompleted, QuestInstruction) : null,
        Profile.UsesQueue ? DungeonResults : null, Profile.Combined ? LevelResults : null)
        { CombatTime = CombatTime, AppliedEffects = AppliedEffects, Route = RouteStatus, Cloth = Cloth };

    /// <summary>Пересчитывает количество за активный час. При отсутствии времени показывает прочерк.</summary>
    public string Rate(int quantity) => Active == TimeSpan.Zero ? "—" :
        Math.Round(quantity / Active.TotalHours, 1).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));

    // Один шаг занимает не более одного учебного интервала. На паузе и после остановки
    // пропускаем события, даже если таймер уже поставил их в очередь.
    /// <summary>Продвигает модель не более чем на один интервал. Во время ожидания ответа ничего не меняет.</summary>
    public void Step()
    {
        if (!Running || WaitingForPlayer)
            return;
        TimeSpan delta = TimeSpan.FromSeconds(10);
        if (Profile.IsRoute || Profile.Mode is PveMode.Hunt or PveMode.Skin)
        {
            var remaining = TimeSpan.FromMinutes(Plan.Minutes) - Active;
            if (remaining <= delta)
            {
                _journal.Advance(_journal.Elapsed + remaining);
                Stop(Profile.Mode == PveMode.Hunt && Plan.Goal == HuntGoal.Minutes
                    ? "Цель по времени достигнута" : "Истёк лимит времени");
                return;
            }
        }
        _journal.Advance(_journal.Elapsed + delta);
        switch (Profile.Mode)
        {
            case PveMode.Hunt:
            case PveMode.Skin:
            case PveMode.MobRoute:
            case PveMode.SkinRoute:
            case PveMode.ClothRoute:
            case PveMode.DungeonRoute:
                AdvanceHunt();
                break;
            case PveMode.Disenchant:
                AdvanceBags();
                break;
            case PveMode.Quest:
                AdvanceQuests();
                break;
            case PveMode.Leveling:
                AdvanceLeveling();
                break;
            case PveMode.Queue:
            case PveMode.Dungeon:
                AdvanceDungeon();
                break;
        }
    }

    /// <summary>Повторяет шаги до вопроса, остановки или защитного предела итераций.</summary>
    public void PlayToDecision()
    {
        for (int i = 0; i < 1500 && Running && !WaitingForPlayer; i++)
            Step();
    }

    /// <summary>Приостанавливает текущую фазу и сохраняет накопленный прогресс.</summary>
    public void Pause()
    {
        if (Running)
            _journal.Pause(_journal.Elapsed, "Пауза пользователя");
    }

    /// <summary>Продолжает приостановленный сценарий с той же фазы.</summary>
    public void Resume()
    {
        if (State == SessionState.Paused)
            _journal.Resume(_journal.Elapsed);
    }

    /// <summary>Закрывает ожидающие действия и сохраняет первый итог. Повторный вызов безопасен.</summary>
    public PveReport Stop(string reason = "Остановлено пользователем")
    {
        if (Report != null)
            return Report;
        WaitingForPlayer = false;
        Question = QuestPrompt.None;
        Phase = DungeonPhase.None;
        _carcass = null;
        _opponent = null;
        _salvage.Cancel();
        BagDecision = false;
        Current = reason;
        return Report = new(Id, _started, Profile, _journal.Stop(_journal.Elapsed, reason), Goal, Progress, Totals);
    }

    // Одно событие разрешено засчитать только один раз в рамках его вида и номера.
    private bool First(string kind, string id) => Running && _received.Add((kind, id));

    // Синхронизируем подпись текущего шага, последнюю причину пропуска и журнал.
    private void Note(string text, JournalKind kind = JournalKind.Notice)
    {
        if (!Running)
            return;
        _journal.Add(kind, text);
        Current = text;
        if (kind == JournalKind.Skip)
            LastSkip = text;
    }

    // Проверяем подтверждённый результат встречи, чтобы подсказка не начисляла победу и добычу.
    private bool Review(Encounter encounter)
    {
        var result = _resolve?.Invoke(encounter);
        if (result == null || string.IsNullOrWhiteSpace(result.Suggestion))
        {
            Stop($"«{encounter.Opponent}» · нет подходящего правила. Проверьте условия в симуляторе. Его можно включить в настройках.");
            return false;
        }
        AppliedEffects += result.Effects;
        CombatTime += result.Duration;
        Note($"{(encounter.Attacked ? "Самооборона" : "Бой")} · {encounter.Opponent} · {result.Suggestion} · " +
            $"цель {result.InitialHealth} → {result.Health}% · эффектов {result.Effects}", JournalKind.Attempt);
        if (!result.Defeated)
        {
            Stop($"«{encounter.Opponent}» · победы нет, у цели {result.Health}%. {result.Reason}");
            return false;
        }
        return true;
    }
}
