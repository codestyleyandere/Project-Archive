using System.Text.Json.Serialization;

namespace ArduionoGamepad.Core.Logic.Pve;

// Параметры совмещения подземелья с квестами или охотой. Время ожидания может пересекаться с работой.

/// <summary>Чем занят персонаж в учебном примере во время ожидания группы.</summary>
public enum SideJob { Quests, Hunt }
/// <summary>Событие, проверяющее прерывание задания и возврат к нему.</summary>
public enum LevelExample { Return, Cancelled, DuringSalvage, Uncertain, ChangedBag, ReachLevel, Interrupted, HandedIn }

/// <summary>Настройки совместной прокачки. Производные параметры создаются только на время запуска.</summary>
public sealed record LevelPlan
{
    /// <summary>Выбор между охотой и цепочкой заданий.</summary>
    public SideJob Job { get; init; }
    /// <summary>Вариант ухода в группу и проверки состояния после возвращения.</summary>
    public LevelExample Example { get; init; }
    /// <summary>Автоматический ответ на приглашение в пределах сценария.</summary>
    public bool AutoAccept { get; init; }
    /// <summary>Разрешает снятие шкур после получения добычи.</summary>
    public bool Skin { get; init; } = true;
    /// <summary>Допускает распыление новой добычи по сохранённым фильтрам.</summary>
    public bool Fresh { get; init; }

    /// <summary>Признак сценария, который требует включённой обработки вещей.</summary>
    [JsonIgnore] public bool BagExample => Example is LevelExample.DuringSalvage or LevelExample.Uncertain or LevelExample.ChangedBag;

    // Создаём временный профиль с целью 40 и одним походом. Исходные параметры сохраняются.
    internal PveProfile ForRun(PveProfile profile)
    {
        if (BagExample && !Fresh)
            throw new InvalidDataException("Для этого примера разрешите распыление новой добычи в параметрах прокачки.");
        var scenario = Example switch
        {
            LevelExample.Cancelled => DungeonExample.GroupRejected,
            LevelExample.Interrupted => DungeonExample.Interrupted,
            _ => DungeonExample.Ordinary
        };
        return profile with
        {
            Quest = profile.Quest with { Example = QuestExample.Journey, Target = 40, Skin = Skin },
            Hunt = profile.Hunt with { HuntExample = HuntExample.Route, Skin = Skin, Loot = true, Goal = HuntGoal.Minutes },
            Salvage = profile.Salvage with { Mode = Fresh ? SalvageMode.Fresh : SalvageMode.Off },
            Dungeon = new() { Limit = 1, AutoAccept = AutoAccept, RouteExample = scenario }
        };
    }
}

/// <summary>Отчёт о прогрессе и восстановлении занятия. Ожидание очереди может совпадать со временем работы.</summary>
public sealed record LevelSummary(SideJob Job, int Level, int Xp, int Earned, TimeSpan Work, TimeSpan QueueWait,
    string? SavedStep, string? ResumedStep, int InventoryChecks);
