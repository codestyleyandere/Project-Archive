using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Logic.Pvp;

// Вымышленные упражнения. Пример не принимает сведения из клиента игры или устройства.
internal static class MatchExamples
{
    /// <summary>Номер учебного кадра с гибелью на поле боя. Для арены исключение задаётся в Frame.</summary>
    public const int FallenAt = 4;
    /// <summary>Длина последовательности зависит от типа матча.</summary>
    public static int Turns(PvpProfile profile) => profile.Mode == PvpMode.Arena ? 5 : 8;

    /// <summary>Собирает вымышленный кадр по номеру матча и шага, не перенося результаты предыдущих кадров.</summary>
    public static MatchFrame Frame(PvpProfile profile, int game, int turn)
    {
        bool arena = profile.Mode == PvpMode.Arena;
        bool flags = !arena && profile.MapAt(game) == BattleMap.Flags;
        bool dead = !arena && turn == FallenAt;
        bool controlled = turn == 3;
        bool swap = turn == 1;
        bool threatened = turn == 2;
        string? carrier = !flags ? null : turn switch
        {
            0 => "Мира", 1 => "Лев", 2 or 3 => "Яр", _ => null
        };
        // В первом эпизоде двое выбрали лекаря, но удара по нему ещё нет.
        // На следующем шаге один соперник переключается. Роль лекаря может взять сам игрок.
        int healer = profile.Role == PvpRole.Healer ? 0 : 1;
        int other = 1 - healer;
        bool pair = arena && profile.TeamSize == 2;
        var player = new TeamMember(profile.Character, profile.RoleName, dead ? 0 : threatened ? 28 : 87,
            State: dead ? "Пал" : controlled ? "Контроль · 3 с" : threatened ? "Под атакой" : "",
            Controlled: controlled) { TookDamage = threatened };
        var mira = new TeamMember("Мира", profile.Role == PvpRole.Healer ? "Боец" : "Лекарь",
            threatened ? 22 : 74, 12, carrier == "Мира" ? "Флаг" : threatened ? "Под атакой" : "")
            { SelectedOpponent = swap ? 1 : 0, TookDamage = threatened };
        var lev = new TeamMember("Лев", "Защитник", swap ? 39 : 94, 7, carrier == "Лев" ? "Флаг" : "")
            { SelectedOpponent = swap ? 1 : 0, TookDamage = swap };
        var yar = new TeamMember("Яр", "Боец", turn > 2 ? 41 : 83, turn == 6 ? 48 : 4,
            carrier == "Яр" ? "Флаг" : turn == 6 ? "Далеко" : "")
            { SelectedOpponent = turn <= 1 ? healer : dead ? 1 : 0, TookDamage = turn == 3 };
        var ash = new TeamMember("Ясень", "Лекарь", 63, 19, swap ? "Лечение · 2 с" :
            threatened ? "Контроль · 4 с" : "", Casting: swap, Controlled: threatened)
            { SelectedOpponent = swap || threatened ? null : pair ? healer : 2 };
        var north = new TeamMember("Север", "Боец", 81, 8, "Защита · 5 с")
            { SelectedOpponent = turn == 0 ? healer : swap ? other : 1 };
        ImmutableArray<TeamMember> allies = pair ? [player, mira] : [player, mira, lev];
        ImmutableArray<TeamMember> enemies = pair ? [yar, ash] : [yar, ash, north];

        var (task, why) = arena ? Arena(turn) : flags ? Flags(turn) : Bases(turn);
        string score = arena ? $"{profile.TeamSize} × {profile.TeamSize}"
            : flags ? (turn < 3 ? "0 : 0" : "1 : 1") : (turn < 3 ? "180 : 160" : "420 : 410");
        return new(task, why, score, carrier, allies, enemies, swap ? ash.Name : yar.Name, threatened);
    }

    // Формируем состояние игры с флагом с учётом смены носителя.
    private static (string, string) Flags(int turn) => turn switch
    {
        0 => ("Сопровождать · Мира", "Союзница несёт флаг через перевал."),
        1 => ("Сопровождать · Лев", "Мира передала флаг Льву. Прежняя цель сопровождения снята."),
        2 => ("Перехватить · Яр", "Теперь флаг у противника. Нужен перехват у моста."),
        3 => ("Дождаться снятия контроля", "Яр ещё несёт флаг. Действия временно недоступны."),
        FallenAt => ("Ждать воскрешения", "Персонаж погиб. Матч продолжается."),
        5 => ("Вернуться к группе", "Воскрешение подтверждено. Флаги вернулись на базы."),
        6 => ("Собраться у моста", "Отряд разделился. Старая цель вышла из зоны боя."),
        _ => ("Прикрыть свою базу", "Отряд вернулся. До конца матча один розыгрыш.")
    };

    // Показываем последовательность борьбы за точки в примере с базами.
    private static (string, string) Bases(int turn) => turn switch
    {
        0 => ("Защитить · Мельница", "На нашу мельницу напали. Рядом есть союзники."),
        1 => ("Захватить · Карьер", "Мельница защищена. Ближайшая точка свободна."),
        2 => ("Вернуть · Пристань", "Противник оспаривает нашу точку."),
        3 => ("Дождаться снятия контроля", "Удержание точки продолжается."),
        FallenAt => ("Ждать воскрешения", "Утрата одной позиции не завершает бой."),
        5 => ("Вернуться к группе", "Воскрешение подтверждено. Передовая уже сместилась."),
        6 => ("Защитить · Карьер", "На новую точку идёт противник."),
        _ => ("Удержать две базы", "Сохраняем преимущество по ресурсам.")
    };

    // Ограничиваем составы заданным размером команды в учебном раунде.
    private static (string, string) Arena(int turn) => turn switch
    {
        0 => ("Общая цель · Яр", "Команда отметила бойца противника."),
        1 => ("Смена цели · Ясень", "Лекарь начал прерываемое заклинание."),
        2 => ("Прикрыть · Мира", "Здоровье союзницы упало. Лекарь противника под контролем."),
        3 => ("Дождаться снятия контроля", "Персонаж временно не может применить способность."),
        _ => ("Вернуться к общей цели", "Контроль закончился. Команда вновь отметила Яра.")
    };
}
