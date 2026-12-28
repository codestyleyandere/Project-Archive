using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ArduionoGamepad.Core.Logic.Pve;

/// <summary>Новые сценарии дописываем в конец, сохраняя соответствие прежних значений в профилях.</summary>
public enum PveMode { Hunt, Skin, Disenchant, Quest, Queue, Dungeon, Leveling, MobRoute, DungeonRoute, SkinRoute, ClothRoute }
/// <summary>Критерий окончания охоты. Для времени используется Minutes, для количества — Amount.</summary>
public enum HuntGoal { Kills, Leather, Loot, Minutes }
/// <summary>Начальный вариант учебной охоты с разными причинами остановки и пропуска.</summary>
public enum HuntExample { Route, TwoWolves, Empty, Contested, Death, FullBags, Boundary, Foreign }
/// <summary>Наборы туш для ручного сбора, включая недоступные и повторные цели.</summary>
public enum SkinExample { Five, Foreign, Skill, Tool, Interrupted, Retry }
/// <summary>Поведение, когда на текущем шаге нет допустимой цели.</summary>
public enum EmptyZone { Wait, Move, Stop }

/// <summary>Общие условия открытой зоны. Отдельные режимы временно переопределяют часть параметров.</summary>
public sealed record HuntPlan
{
    /// <summary>Название учебной области, за границами которой цель пропускается.</summary>
    public string Zone { get; init; } = "Сосновый бор";
    /// <summary>Максимальное расстояние до подходящего существа в метрах примера.</summary>
    public int Radius { get; init; } = 40;
    /// <summary>Разрешает смену места по старому списку названий.</summary>
    public bool FollowRoute { get; init; }
    /// <summary>Текстовый путь обычной охоты. Именованные схемы с точками хранятся отдельно в RouteBook.</summary>
    public string Route { get; init; } = "Поляна, Овраг, Ручей";
    /// <summary>Виды в порядке приоритета. Значения разделяются запятой или точкой с запятой.</summary>
    public string Species { get; init; } = "Волк";
    /// <summary>Исключения имеют приоритет над разрешённым списком.</summary>
    public string Exclude { get; init; } = "";
    /// <summary>Исключает элитные цели из обычного выбора.</summary>
    public bool SkipElite { get; init; } = true;
    /// <summary>Наибольшая допустимая группа существ в примере.</summary>
    public int GroupLimit { get; init; } = 2;
    /// <summary>Разрешает обычный сбор до последующей обработки туши.</summary>
    public bool Loot { get; init; } = true;
    /// <summary>После сбора допускает проверку возможности снять шкуру.</summary>
    public bool Skin { get; init; } = true;
    /// <summary>Разрешает рассматривать чужие доступные туши с учётом остальных проверок.</summary>
    public bool AllowOther { get; init; }
    /// <summary>Предел повторных попыток по одной цели.</summary>
    public int MaxAttempts { get; init; } = 2;
    /// <summary>Число свободных ячеек на старте.</summary>
    public int FreeSlots { get; init; } = 18;
    /// <summary>Сколько ячеек нужно сохранить свободными при сборе добычи.</summary>
    public int Reserve { get; init; } = 2;
    /// <summary>Порог смертей, после которого завершается пример.</summary>
    public int DeathLimit { get; init; } = 1;
    /// <summary>Лимит активных учебных минут.</summary>
    public int Minutes { get; init; } = 30;
    /// <summary>Предельное время непрерывного ожидания цели в минутах.</summary>
    public int IdleMinutes { get; init; } = 2;
    /// <summary>Выбор между ожиданием, перемещением по списку и остановкой.</summary>
    public EmptyZone Empty { get; init; }
    /// <summary>Показатель, по которому оценивается результат охоты.</summary>
    public HuntGoal Goal { get; init; }
    /// <summary>Плановое количество для числовой цели обычной охоты.</summary>
    public int Amount { get; init; } = 3;
    /// <summary>Независимая цель ручного сбора в единицах кожи.</summary>
    public int SkinGoal { get; init; } = 5;
    /// <summary>Сценарий, который воспроизводит обычная охота.</summary>
    public HuntExample HuntExample { get; init; }
    /// <summary>Сценарий доступности туш для ручного сбора.</summary>
    public SkinExample SkinExample { get; init; }

    /// <summary>Превращает строку формы в список без пустых значений и повторов, сохраняя первый порядок.</summary>
    public static string[] Names(string value) => value.Split([',', ';'],
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    // Проверяем и скрытые в текущей форме поля, поскольку они попадут в общий файл.
    internal void Check()
    {
        PveProfile.Text(Zone, "Зона");
        PveProfile.List(Species, "Виды существ", true);
        PveProfile.List(Exclude, "Исключения");
        PveProfile.List(Route, "Маршрут", FollowRoute);
        if (!Enum.IsDefined(Goal) || !Enum.IsDefined(Empty) || !Enum.IsDefined(HuntExample) ||
            !Enum.IsDefined(SkinExample))
            throw new InvalidDataException("Неизвестный вариант фарма.");
        PveProfile.Range(Radius, 1, 500, "Радиус");
        PveProfile.Range(GroupLimit, 1, 30, "Размер группы");
        PveProfile.Range(MaxAttempts, 1, 10, "Попытки");
        PveProfile.Range(FreeSlots, 0, 200, "Свободные места");
        PveProfile.Range(Reserve, 0, 200, "Резерв мест");
        PveProfile.Range(DeathLimit, 1, 20, "Предел смертей");
        PveProfile.Range(Minutes, 1, 180, "Минуты работы");
        PveProfile.Range(IdleMinutes, 1, 60, "Минуты простоя");
        PveProfile.Range(Amount, 1, 9999, "Цель фарма");
        PveProfile.Range(SkinGoal, 1, 9999, "Цель по коже");
    }
}

// Сохраняются настройки и контрольные точки. Загрузка профиля сама по себе не запускает сеанс.
/// <summary>Настройки одной пары персонаж и специализация. Запуск создаёт отдельный PveSession.</summary>
public sealed record PveProfile(string Character, string Spec, string? Rotation)
{
    /// <summary>Форма, чьи параметры используются при создании сеанса.</summary>
    public PveMode Mode { get; init; }
    /// <summary>Общие ограничения охоты, сумок и ручного снятия шкур.</summary>
    public HuntPlan Hunt { get; init; } = new();
    /// <summary>Разрешения и запреты для обработки вещей.</summary>
    public SalvagePlan Salvage { get; init; } = new();

    /// <summary>Выбранная история и условия учебных заданий.</summary>
    public QuestPlan Quest { get; init; } = new();
    /// <summary>Состав очереди, роль и параметры группового примера.</summary>
    public DungeonPlan Dungeon { get; init; } = new();
    /// <summary>Правила совмещения очереди и задания или охоты.</summary>
    public LevelPlan Leveling { get; init; } = new();
    /// <summary>Отсутствующее поле старого файла даёт начальный пример. Явно пустой список остаётся пустым.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RouteBook? MobRoutes { get; init; }

    /// <summary>Имена, выбор и порядок точек для подземелий хранятся отдельно.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RouteBook? DungeonRoutes { get; init; }

    /// <summary>У шкур отдельно запоминаем выбор между ручным сбором и маршрутом.</summary>
    public bool SkinByRoute { get; init; }

    /// <summary>Пути добычи кожи. В них обязательны сбор и снятие шкур.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RouteBook? SkinRoutes { get; init; }

    /// <summary>У портняжного дела свой список, независимый от шкур и боевых режимов.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RouteBook? ClothRoutes { get; init; }

    /// <summary>Один редактор обслуживает все четыре вида маршрутов.</summary>
    [JsonIgnore] public bool IsRoute => Mode is PveMode.MobRoute or PveMode.DungeonRoute || IsMaterialRoute;

    /// <summary>Для профилей профессий требуется материал и отдельный счётчик результата.</summary>
    [JsonIgnore] public bool IsMaterialRoute => Mode is PveMode.SkinRoute or PveMode.ClothRoute;

    /// <summary>Чтение не меняет профиль. Первый маршрут можно сохранить при явном выборе режима.</summary>
    [JsonIgnore] public RouteBook Routes => Mode switch
    {
        PveMode.MobRoute => MobRoutes ?? RouteBook.FromHunt(Hunt),
        PveMode.DungeonRoute => DungeonRoutes ?? RouteBook.DungeonExample(),
        PveMode.SkinRoute => SkinRoutes ?? RouteBook.MaterialExample(skin: true),
        PveMode.ClothRoute => ClothRoutes ?? RouteBook.MaterialExample(skin: false),
        _ => throw new InvalidOperationException("Сначала выберите режим маршрута.")
    };

    /// <summary>Обновляет только список текущего вида, сохраняя настройки другого.</summary>
    public PveProfile WithRoutes(RouteBook routes) => Mode switch
    {
        PveMode.MobRoute => this with { MobRoutes = routes },
        PveMode.DungeonRoute => this with { DungeonRoutes = routes },
        PveMode.SkinRoute => this with { SkinRoutes = routes },
        PveMode.ClothRoute => this with { ClothRoutes = routes },
        _ => throw new InvalidOperationException("Сначала выберите режим маршрута.")
    };

    /// <summary>Включён режим прокачки с занятием во время ожидания.</summary>
    [JsonIgnore] public bool Combined => Mode == PveMode.Leveling;
    /// <summary>Нужно ли читать шаги цепочки, в том числе при совмещении.</summary>
    [JsonIgnore] public bool UsesQuests => Mode == PveMode.Quest || Combined && Leveling.Job == SideJob.Quests;
    /// <summary>Нужны ли переходы регистрации и приглашения в группу.</summary>
    [JsonIgnore] public bool UsesQueue => Mode is PveMode.Queue or PveMode.Dungeon or PveMode.Leveling;
    /// <summary>Требуется ли выбрать ротацию для расчёта учебных встреч.</summary>
    [JsonIgnore] public bool NeedsRotation => IsRoute || Mode is PveMode.Hunt or PveMode.Quest or PveMode.Dungeon or PveMode.Leveling;

    /// <summary>
    /// Проверяет принадлежность маршрутов, настройки и названия. Готовность к запуску отдельно оценивает
    /// PveReadiness.
    /// </summary>
    public void Check()
    {
        Text(Character, "Персонаж");
        Text(Spec, "Специализация");
        if (Rotation != null)
            Text(Rotation, "Ротация");
        if (!Enum.IsDefined(Mode) || Hunt == null || Salvage == null || Quest == null || Dungeon == null ||
            Leveling == null || !Enum.IsDefined(Leveling.Job) || !Enum.IsDefined(Leveling.Example))
            throw new InvalidDataException("Проверьте профиль PvE.");
        Hunt.Check();
        Salvage.Check();
        Quest.Check();
        Dungeon.Check();
        MobRoutes?.Check(false);
        DungeonRoutes?.Check(true);
        SkinRoutes?.CheckMaterial(skin: true);
        ClothRoutes?.CheckMaterial(skin: false);
    }

    // Общая проверка целых чисел по включительным границам из формы.
    internal static void Range(int value, int min, int max, string field)
    {
        if (value < min || value > max)
            throw new InvalidDataException($"«{field}» — укажите число от {min} до {max}.");
    }

    // Проверка короткой подписи, которая попадёт в журнал или список.
    internal static void Text(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64 || value.Any(char.IsControl))
            throw new InvalidDataException($"«{field}» — укажите от 1 до 64 символов.");
    }

    // Проверяем общую длину и каждый элемент списка из формы.
    internal static void List(string value, string field, bool required = false)
    {
        if (value == null || value.Length > 512 || value.Any(char.IsControl))
            throw new InvalidDataException($"Проверьте поле «{field}».");
        var names = HuntPlan.Names(value);
        if ((required && names.Length == 0) || names.Length > 32 || names.Any(n => n.Length > 64))
            throw new InvalidDataException($"Проверьте список «{field}». До 32 названий по 64 символа.");
    }
}

/// <summary>Сводка одного сеанса. Подробности цепочки и похода заполняются только в соответствующих режимах.</summary>
public sealed record PveTotals(int Kills, int Defenses, int Loot, int Skinned, int Leather, int Skipped,
    int Deaths, int FreeSlots, TimeSpan Idle, ImmutableDictionary<string, int> BySpecies,
    int Disenchanted, ImmutableDictionary<string, int> Materials, bool RequiresReconciliation,
    QuestSummary? Quests, DungeonSummary? Dungeons, LevelSummary? Leveling)
{
    // Оценка времени описанных эффектов независима от десятисекундных шагов общего сценария.
    /// <summary>Длительность рассчитанных поединков отдельно от шкалы сценария.</summary>
    public TimeSpan CombatTime { get; init; }
    /// <summary>Сколько эффектов действительно изменило учебные состояния.</summary>
    public int AppliedEffects { get; init; }
    /// <summary>Подтверждённые повторы и последняя посещённая точка, только для маршрутов.</summary>
    public RouteProgress? Route { get; init; }
    /// <summary>Учебная ткань в единицах материала. Число поверженных противников хранится отдельно.</summary>
    public int Cloth { get; init; }
}

/// <summary>Законченный пример с исходными настройками, журналом и итоговыми счётчиками.</summary>
public sealed record PveReport(Guid Id, DateTimeOffset Started, PveProfile Profile, SessionSummary Session,
    string Goal, string Progress, PveTotals Totals)
{
    /// <summary>Позволяет отличить отчёт тренировки при дальнейшем чтении.</summary>
    public bool IsDemo => true;
    /// <summary>Читаемая подпись источника данных для пользователя.</summary>
    public string Source => "Локальные тестовые события";
}
