using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ArduionoGamepad.Core.Logic.Pvp;

// Сохраняем только выбор пользователя. Приглашение, цель и активный таймер при открытии не восстанавливаются.
/// <summary>Один ручной разбор, серия полей боя или арена.</summary>
public enum PvpMode { Coach, Series, Arena }
/// <summary>Правило выбора карты. Один и тот же сценарий может включать две очереди.</summary>
public enum BattleMap { Flags, Bases, Alternate, Both }
/// <summary>Роль для объяснения предложенной цели учебного эпизода.</summary>
public enum PvpRole { Fighter, Guard, Healer }
/// <summary>Проверяемые варианты от штатного матча до отсутствия подтверждённой награды.</summary>
public enum MatchExample { Regular, Expiry, Lockout, LostState, UnknownMap, Interrupted, NoReward }
/// <summary>Фазы учебного матча от регистрации до завершения.</summary>
public enum PvpPhase { Lockout, Queue, Invitation, Preparation, Round, Fallen, Result, Exit, Ended }
/// <summary>Ручной выбор приоритета для пояснений в текущем эпизоде.</summary>
public enum Approach { Objective, Group, Defense }

/// <summary>Сохраняемые параметры одной специализации для PvP.</summary>
public sealed record PvpProfile(string Character, string Spec, string? Rotation)
{
    /// <summary>Выбранный режим тренировок.</summary>
    public PvpMode Mode { get; init; }
    /// <summary>Позиция участника в команде.</summary>
    public PvpRole Role { get; init; }
    /// <summary>Правило выбора учебной карты.</summary>
    public BattleMap Map { get; init; }
    /// <summary>Сценарий очереди и событий матча.</summary>
    public MatchExample Example { get; init; }
    /// <summary>Число участников одной команды арены.</summary>
    public int TeamSize { get; init; } = 2;
    /// <summary>Наибольшее число завершённых матчей в серии.</summary>
    public int Limit { get; init; } = 2;
    /// <summary>Порог подтверждённой чести. Ноль отключает этот предел.</summary>
    public int HonorGoal { get; init; }
    /// <summary>Разрешает учебной серии ответить на приглашение без вопроса.</summary>
    public bool AutoAccept { get; init; }

    /// <summary>В режиме помощника всегда используется один матч.</summary>
    [JsonIgnore] public int Matches => Mode == PvpMode.Coach ? 1 : Limit;
    /// <summary>Порог чести применяется только в серии полей боя.</summary>
    [JsonIgnore] public int HonorLimit => Mode == PvpMode.Series ? HonorGoal : 0;
    /// <summary>Выбирает поддерживаемый пример после смены режима, сохраняя исходную настройку.</summary>
    [JsonIgnore] public MatchExample Scenario => Mode == PvpMode.Coach || Mode == PvpMode.Arena && Example == MatchExample.NoReward
        ? MatchExample.Regular : Example;
    /// <summary>Русское название роли для журнала и отчёта.</summary>
    [JsonIgnore] public string RoleName => Role switch
    {
        PvpRole.Fighter => "Боец", PvpRole.Guard => "Защитник", _ => "Лекарь"
    };
    /// <summary>Две одновременные учебные заявки возможны только в режиме серии.</summary>
    [JsonIgnore] public bool DualQueue => Mode == PvpMode.Series && Map == BattleMap.Both;
    /// <summary>Определяет карту для порядкового номера матча, начиная с единицы.</summary>
    public BattleMap MapAt(int number) => Map switch
    {
        BattleMap.Alternate => number % 2 == 1 ? BattleMap.Flags : BattleMap.Bases,
        BattleMap.Both => BattleMap.Flags, // Для одного учебного матча по умолчанию выбираем флаги.
        _ => Map
    };
    /// <summary>Отображает тип поля боя или размер команды арены.</summary>
    public string MapTitle(int number) => Mode == PvpMode.Arena
        ? $"Кольцо рассвета · {TeamSize}×{TeamSize}"
        : MapAt(number) == BattleMap.Flags ? "Ветровой перевал · флаги" : "Три заставы · базы";

    /// <summary>Проверяет имена, перечисления, размер команды и пределы серии перед запуском или записью.</summary>
    public void Check()
    {
        static bool Bad(string? value) => string.IsNullOrWhiteSpace(value) ||
            value.Length > 100 || value.Any(char.IsControl) || value.Trim() != value;
        if (Bad(Character) || Bad(Spec) || Rotation != null && Bad(Rotation))
            throw new InvalidDataException("Проверьте персонажа, специализацию и название ротации PvP.");
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Map) || !Enum.IsDefined(Role) || !Enum.IsDefined(Example))
            throw new InvalidDataException("Неизвестный режим, роль, карта или пример PvP.");
        if (TeamSize is not (2 or 3) || Limit is < 1 or > 10 || HonorGoal is < 0 or > 5000)
            throw new InvalidDataException("В PvP доступны команды 2×2 или 3×3, от 1 до 10 матчей и цель до 5000 чести.");
    }
}

/// <summary>Участник данного кадра. Выбор цели и получение урона хранятся независимо.</summary>
public sealed record TeamMember(string Name, string Role, int Health, int Distance = 0,
    string State = "", bool Casting = false, bool Controlled = false)
{
    // Индекс в противоположной команде относится только к одному учебному кадру.
    // Выбор цели и подтверждённый в примере урон независимы.
    /// <summary>Номер выбранного соперника в противоположной команде этого кадра, если он известен.</summary>
    public int? SelectedOpponent { get; init; }
    /// <summary>Подтверждённый урон в эпизоде. Сам выбор цели не устанавливает этот флаг.</summary>
    public bool TookDamage { get; init; }
}

/// <summary>Задача, счёт и составы сторон в один момент учебного матча.</summary>
public sealed record MatchFrame(string Task, string Why, string Score, string? Carrier,
    ImmutableArray<TeamMember> Allies, ImmutableArray<TeamMember> Enemies, string? Mark, bool UnderAttack);

/// <summary>Условия для подсказки ротации по выбранному персонажу.</summary>
public sealed record PvpExampleState(TeamMember Player, TeamMember Target, TeamMember Partner,
    bool Friendly, int EnemyCount, bool Attacked);

/// <summary>Отдельная ожидающая заявка с картой и оставшимся временем в секундах.</summary>
public sealed record MatchTicket(int Id, BattleMap Map, string Name, int RemainingSeconds);

/// <summary>Подтверждённый итог одного матча. При отсутствии сведений о награде её значение не подставляется.</summary>
public sealed record MatchOutcome(int Number, string Map, string Score, bool Won, int? Honor,
    int Deaths, TimeSpan Duration);

/// <summary>Сводка серии, разделяющая время ожидания, бой и итоговые награды.</summary>
public sealed record PvpReport(Guid Id, DateTimeOffset Started, PvpProfile Profile, SessionSummary Summary,
    ImmutableArray<MatchOutcome> Matches, TimeSpan QueueTime, TimeSpan BattleTime, int Deaths,
    int ExpiredInvites, int Wins, int Honor, int Interrupted, int Registrations, int Withdrawn)
{
    /// <summary>Пометка о локальном происхождении отчёта.</summary>
    public bool IsDemo => true;
}
