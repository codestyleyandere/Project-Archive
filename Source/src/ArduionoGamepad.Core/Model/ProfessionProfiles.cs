using System.Text.Json.Serialization;

namespace ArduionoGamepad.Core.Model;

// Названия, пары профилей и флажки для трёх профессий. Подписи используются одновременно в окне и в консоли.

/// <summary>Три исходные профессии с общими настройками окна и консоли. Другие занятия используют PveMode.</summary>
public enum Profession { Mining, Herbalism, Fishing }

/// <summary>Выбранное место и четыре флажка. Смысл первых трёх зависит от профессии и задан в ProfessionInfo.</summary>
public sealed record ProfileChoice(
    [property: JsonRequired] int Number = 1,
    [property: JsonRequired] bool First = true,
    [property: JsonRequired] bool Second = false,
    [property: JsonRequired] bool Third = true,
    [property: JsonRequired] bool StopWhenFull = true)
{
    /// <summary>Возвращает копию с одним переключённым флажком. Нумерация начинается с единицы.</summary>
    public ProfileChoice Toggle(int option) => option switch
    {
        1 => this with { First = !First },
        2 => this with { Second = !Second },
        3 => this with { Third = !Third },
        4 => this with { StopWhenFull = !StopWhenFull },
        _ => throw new ArgumentOutOfRangeException(nameof(option))
    };
}

/// <summary>Активные настройки базовых профессий одного персонажа независимо от библиотеки именных копий.</summary>
public sealed record CharacterProfiles(string Name, ProfileChoice Mining,
    ProfileChoice Herbalism, ProfileChoice Fishing)
{
    /// <summary>Готовит начальные параметры трёх профессий для добавляемого персонажа.</summary>
    public static CharacterProfiles Create(string name) => new(name, new(), new(), new());

    /// <summary>Читает параметры одной профессии, не меняя выбор пользователя.</summary>
    public ProfileChoice Get(Profession profession) => profession switch
    {
        Profession.Mining => Mining,
        Profession.Herbalism => Herbalism,
        Profession.Fishing => Fishing,
        _ => throw new ArgumentOutOfRangeException(nameof(profession))
    };

    /// <summary>Подменяет только выбранную профессию в копии набора.</summary>
    public CharacterProfiles With(Profession profession, ProfileChoice choice) => profession switch
    {
        Profession.Mining => this with { Mining = choice },
        Profession.Herbalism => this with { Herbalism = choice },
        Profession.Fishing => this with { Fishing = choice },
        _ => throw new ArgumentOutOfRangeException(nameof(profession))
    };
}

/// <summary>Справочник мест, подписей и параметров. Для смены текста достаточно изменить метод For.</summary>
public sealed record ProfessionInfo(string Title, string Profile1, string Profile2,
    string Option1, string Option2, string Option3)
{
    /// <summary>Общий четвёртый флажок. Его значение хранится в StopWhenFull каждой профессии.</summary>
    public const string Bags = "Останавливаться при заполнении сумок";

    /// <summary>Переводит сохранённый номер 1 или 2 в подпись для окна, журнала и отчёта.</summary>
    public string ProfileName(int number) => number switch
    {
        1 => Profile1,
        2 => Profile2,
        _ => throw new ArgumentOutOfRangeException(nameof(number))
    };

    /// <summary>Задаёт порядок флажков и мест. При изменении порядка учитывайте ранее сохранённые номера.</summary>
    public static ProfessionInfo For(Profession profession) => profession switch
    {
        Profession.Mining => new("Горное дело", "Ледяная Корона · Саронит", "Грозовая Гряда · Титан",
            "Искать богатые жилы", "Добывать титан", "Пропускать занятые жилы"),
        Profession.Herbalism => new("Травничество", "Низина Шолазар · Язык аспида", "Грозовая Гряда · Ледошип",
            "Собирать редкие травы", "Собирать кристаллизованную жизнь", "Пропускать занятые растения"),
        Profession.Fishing => new("Рыбалка", "Даларан · Фонтан", "Борейская тундра · Побережье",
            "Обновлять наживку", "Ловить только в косяках", "Оповещать при потере удочки"),
        _ => throw new ArgumentOutOfRangeException(nameof(profession))
    };
}
