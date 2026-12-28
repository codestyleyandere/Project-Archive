using System.Text.Json.Serialization;

namespace ArduionoGamepad.Core.Logic.Pve;

/// <summary>Выбор одной из встроенных историй.</summary>
public enum Trail { Ranger, Beacon }
/// <summary>Варианты начального прогресса и событий внутри цепочки.</summary>
public enum QuestExample { Journey, AfterTrip, HandedIn, Required, NoDrop, Unknown, AtLevel, Duplicate }
/// <summary>Предпочтение награды. Вариант Ask требует ответа пользователя.</summary>
public enum Reward { Ask, Weapon, Armor }
/// <summary>Вид вопроса, на котором таймер должен ждать ручного решения.</summary>
public enum QuestPrompt { None, ChooseReward, NeedItem, Mechanic }
/// <summary>Шаги учебной истории в порядке, который уточняется по подтверждённым целям.</summary>
public enum QuestStep { TakeFirst, TakeSecond, Hunt, Gather, Object, Talk, Reward, TurnIn, Complete }

/// <summary>Подписи заданий, персонажей и объектов одной вымышленной цепочки.</summary>
public sealed record QuestStory(string Name, string First, string Second, string Giver, string Contact,
    string Token, string Object)
{
    /// <summary>Выбирает согласованный набор названий для обеих частей истории.</summary>
    public static QuestStory For(Trail chain) => chain switch
    {
        Trail.Ranger => new("Тропа следопыта", "Следы у ручья", "Старый дозор",
            "Следопыт Ивар", "Смотрительница Лада", "Амулет", "Сигнальный камень"),
        Trail.Beacon => new("Огни перевала", "По следу стаи", "Последний маяк",
            "Разведчица Мира", "Дозорный Ян", "Фрагмент линзы", "Погасший маяк"),
        _ => throw new InvalidDataException("Неизвестная цепочка заданий.")
    };
}

/// <summary>Настройки прохождения двух связанных заданий.</summary>
public sealed record QuestPlan
{
    // Предпросмотр и начисление опыта используют значения одной и той же учебной цепочки.
    internal const int FirstXp = 400, SecondXp = 600, PerLevel = 1000;
    /// <summary>Название зоны входит в ключ сохранённого прогресса.</summary>
    public string Zone { get; init; } = "Долина ручьёв";
    /// <summary>Встроенный набор заданий.</summary>
    public Trail Chain { get; init; }
    /// <summary>Начальное состояние и специальные события выбранного примера.</summary>
    public QuestExample Example { get; init; }
    /// <summary>Правило выбора награды при сдаче.</summary>
    public Reward Preference { get; init; } = Reward.Weapon;
    /// <summary>Желаемый уровень. Короткая цепочка может закончиться раньше.</summary>
    public int Target { get; init; } = 40;
    /// <summary>Лимит попыток сбора без нужного предмета.</summary>
    public int Attempts { get; init; } = 3;
    /// <summary>Разрешает после боя проверить сбор кожи.</summary>
    public bool Skin { get; init; }

    /// <summary>Названия, соответствующие выбранной цепочке.</summary>
    [JsonIgnore] public QuestStory Story => QuestStory.For(Chain);

    // Не разрешаем неизвестные цепочки, награды и недопустимые границы уровня.
    internal void Check()
    {
        PveProfile.Text(Zone, "Зона цепочки");
        PveProfile.Range(Target, 1, 90, "Целевой уровень");
        PveProfile.Range(Attempts, 1, 20, "Попытки сбора");
        if (!Enum.IsDefined(Chain) || !Enum.IsDefined(Example) || !Enum.IsDefined(Preference))
            throw new InvalidDataException("Проверьте цепочку и награду.");
    }
}

// Сохраняем только подтверждённый прогресс. После обновления журнала заново
// выбираем следующий шаг, даже если число выполненных целей уменьшилось.
/// <summary>Подтверждённое состояние двух заданий. Следующий шаг вычисляется заново после каждой сверки.</summary>
public sealed record QuestProgress
{
    /// <summary>Уровень после последнего подтверждения опыта.</summary>
    public int Level { get; init; } = 39;
    /// <summary>Остаток опыта внутри текущего уровня.</summary>
    public int Xp { get; init; }
    /// <summary>Первое задание присутствует в принятой цепочке.</summary>
    public bool FirstAccepted { get; init; }
    /// <summary>Второе задание принято для совместного зачёта.</summary>
    public bool SecondAccepted { get; init; }
    /// <summary>Зачтённые цели первого задания.</summary>
    public int Wolves { get; init; }
    /// <summary>Отдельный зачёт той же встречи по второму заданию.</summary>
    public bool OtherWolfCredit { get; init; }
    /// <summary>Подтверждённое число собранных предметов задания.</summary>
    public int Items { get; init; }
    /// <summary>Отметка взаимодействия с указанным объектом.</summary>
    public bool Activated { get; init; }
    /// <summary>Отметка завершённого разговора.</summary>
    public bool Talked { get; init; }
    /// <summary>Уже выбранная награда для ближайшей сдачи.</summary>
    public Reward Selected { get; init; }
    /// <summary>Первое задание сдано, начислять награду снова нельзя.</summary>
    public bool FirstDone { get; init; }
    /// <summary>Второе задание сдано.</summary>
    public bool SecondDone { get; init; }
    /// <summary>Сколько единиц предмета ещё требуется для первой части.</summary>
    [JsonIgnore] public int Needed => FirstDone ? 0 : 5 - Items;
    /// <summary>Число подтверждённых сдач за всё прохождение цепочки.</summary>
    [JsonIgnore] public int Completed => (FirstDone ? 1 : 0) + (SecondDone ? 1 : 0);

    /// <summary>Выводит ближайшее незавершённое действие из отметок, включая выбор награды.</summary>
    [JsonIgnore] public QuestStep Next
    {
        get
        {
            if (FirstDone && SecondDone) return QuestStep.Complete;
            if (!FirstDone && !FirstAccepted) return QuestStep.TakeFirst;
            if (!SecondDone && !SecondAccepted) return QuestStep.TakeSecond;
            if ((!FirstDone && Wolves < 2) || (!SecondDone && !OtherWolfCredit)) return QuestStep.Hunt;
            if (!FirstDone && Items < 5) return QuestStep.Gather;
            if (!SecondDone && !Activated) return QuestStep.Object;
            if (!SecondDone && !Talked) return QuestStep.Talk;
            return Selected == Reward.Ask ? QuestStep.Reward : QuestStep.TurnIn;
        }
    }

    /// <summary>Составляет русскую подсказку для текущей цели указанной истории.</summary>
    public string Instruction(QuestStory story) => Next switch
    {
        QuestStep.TakeFirst => $"Взять «{story.First}» · {story.Giver}",
        QuestStep.TakeSecond => $"Взять «{story.Second}» · {story.Giver}",
        QuestStep.Hunt => !FirstDone && Wolves < 2 ? $"Волки · {Wolves}/2" : $"Волк для «{story.Second}» · 0/1",
        QuestStep.Gather => $"{story.Token} · {Items}/5 · осталось {Needed}",
        QuestStep.Object => $"Активировать · {story.Object}",
        QuestStep.Talk => $"Разговор · {story.Contact}",
        QuestStep.Reward => $"Выбрать награду · «{(FirstDone ? story.Second : story.First)}»",
        QuestStep.TurnIn => $"Сдать «{(FirstDone ? story.Second : story.First)}» · {story.Giver}",
        _ => "Цепочка пройдена"
    };

    // Проверяем пределы уровня, опыта и счётчиков до принятия контрольной точки.
    internal void Check()
    {
        PveProfile.Range(Level, 1, 90, "Уровень");
        PveProfile.Range(Xp, 0, 999, "Опыт");
        PveProfile.Range(Items, 0, 5, "Предметы задания");
        PveProfile.Range(Wolves, 0, 2, "Цели задания");
        if (!Enum.IsDefined(Selected))
            throw new InvalidDataException("Неизвестная награда.");
    }

    /// <summary>Выбирает воспроизводимое начальное состояние при отсутствии сохранённого прогресса.</summary>
    public static QuestProgress Initial(QuestExample example)
    {
        var taken = new QuestProgress { FirstAccepted = true, SecondAccepted = true, Wolves = 2, OtherWolfCredit = true };
        return example switch
        {
            QuestExample.AfterTrip => taken with { Items = 3 },
            QuestExample.HandedIn => taken with { Items = 5 },
            QuestExample.NoDrop => taken with { Items = 4 },
            QuestExample.Required => taken with { Items = 4, Activated = true, Talked = true },
            QuestExample.Unknown => taken with { Items = 5 },
            QuestExample.AtLevel => new() { Level = 40 },
            _ => new()
        };
    }
}

/// <summary>Разделяет общий прогресс истории и результаты текущего запуска.</summary>
public sealed record QuestSummary(QuestProgress Progress, int EarnedXp, int CompletedThisRun, string NextStep);
