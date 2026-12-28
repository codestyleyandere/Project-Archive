using System.Text.Json.Serialization;

namespace ArduionoGamepad.Core.Logic.Pve;

// Роли, сценарии и фазы очереди. Для режима с группой отдельно проверяются доступные карта и роль.

/// <summary>Роль персонажа в примере очереди. Полный групповой пример поддерживает бойца.</summary>
public enum DungeonRole { Fighter, Tank, Healer }
/// <summary>Учебные события от обычного похода до истечения приглашения и неподдерживаемой карты.</summary>
public enum DungeonExample
{
    Series, Ordinary, Death, Expired, GroupRejected, RoleUnavailable, Restricted, Mechanic, OtherMap, Interrupted
}
/// <summary>Фазы очереди и похода. Пауза всего сеанса учитывается отдельно.</summary>
public enum DungeonPhase
{
    None, Waiting, Invitation, Loading, Manual, Regroup, Following, Fight, Dead, Return,
    Mechanic, Boss, Exit, Cooldown
}

/// <summary>Выбор роли, карт и условий завершения серии учебных походов.</summary>
public sealed record DungeonPlan
{
    /// <summary>Названия трёх вымышленных карт для интерфейса и отчёта.</summary>
    public const string Mine = "Янтарные штольни", Keep = "Тихая крепость", Grove = "Сады ветров";
    /// <summary>Выбранная роль участника группы.</summary>
    public DungeonRole Role { get; init; }
    /// <summary>При включении в подбор попадают все доступные карты.</summary>
    public bool Random { get; init; }
    /// <summary>Включить «Янтарные штольни» при явном выборе.</summary>
    public bool Mines { get; init; } = true;
    /// <summary>Включить «Тихую крепость» при явном выборе.</summary>
    public bool Fort { get; init; }
    /// <summary>Включить «Сады ветров» при явном выборе.</summary>
    public bool Gardens { get; init; }
    /// <summary>Разрешает принять учебное приглашение без вопроса в окне.</summary>
    public bool AutoAccept { get; init; }
    /// <summary>Предел подтверждённых прохождений, не попыток регистрации.</summary>
    public int Limit { get; init; } = 2;
    /// <summary>События для режима одной очереди.</summary>
    public DungeonExample QueueExample { get; init; } = DungeonExample.Series;
    /// <summary>События похода с группой. Схемы пользовательских маршрутов хранятся отдельно.</summary>
    public DungeonExample RouteExample { get; init; } = DungeonExample.Death;

    /// <summary>Вычисляет список доступных названий из переключателей.</summary>
    [JsonIgnore] public string[] Maps =>
        new[] { (Mines, Mine), (Fort, Keep), (Gardens, Grove) }.Where(x => Random || x.Item1).Select(x => x.Item2).ToArray();
    /// <summary>Русская подпись выбранной роли для формы и отчёта.</summary>
    [JsonIgnore] public string RoleName => Role switch
    {
        DungeonRole.Fighter => "Боец", DungeonRole.Tank => "Танк", _ => "Лекарь"
    };
    // Даже при старом файле проверяем допустимые роли, непустой список карт и величину серии.
    internal void Check()
    {
        if (!Enum.IsDefined(Role) || !Enum.IsDefined(QueueExample) || !Enum.IsDefined(RouteExample))
            throw new InvalidDataException("Выберите роль и пример подземелья.");
        if (Maps.Length == 0)
            throw new InvalidDataException("Выберите хотя бы одно подземелье или случайный вариант.");
        PveProfile.Range(Limit, 1, 20, "Лимит походов");
    }
}

/// <summary>Раздельные результаты регистраций, завершений, отказов и времени внутри подземелья.</summary>
public sealed record DungeonSummary(int Registrations, int Completed, int Expired, int Rejected, int Interrupted,
    TimeSpan Waiting, TimeSpan Inside, string? LastMap, bool FinishAfterCurrent);
