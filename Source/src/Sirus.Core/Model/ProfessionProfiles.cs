using System.Text.Json.Serialization;

namespace Sirus.Core.Model;

public enum Profession { Mining, Herbalism, Fishing }

public sealed record ProfileChoice(
    [property: JsonRequired] int Number = 1,
    [property: JsonRequired] bool First = true,
    [property: JsonRequired] bool Second = false,
    [property: JsonRequired] bool Third = true,
    [property: JsonRequired] bool StopWhenFull = true)
{
    public ProfileChoice Toggle(int option) => option switch
    {
        1 => this with { First = !First },
        2 => this with { Second = !Second },
        3 => this with { Third = !Third },
        4 => this with { StopWhenFull = !StopWhenFull },
        _ => throw new ArgumentOutOfRangeException(nameof(option))
    };
}

public sealed record CharacterProfiles(string Name, ProfileChoice Mining,
    ProfileChoice Herbalism, ProfileChoice Fishing)
{
    public static CharacterProfiles Create(string name) => new(name, new(), new(), new());

    public ProfileChoice Get(Profession profession) => profession switch
    {
        Profession.Mining => Mining,
        Profession.Herbalism => Herbalism,
        Profession.Fishing => Fishing,
        _ => throw new ArgumentOutOfRangeException(nameof(profession))
    };

    public CharacterProfiles With(Profession profession, ProfileChoice choice) => profession switch
    {
        Profession.Mining => this with { Mining = choice },
        Profession.Herbalism => this with { Herbalism = choice },
        Profession.Fishing => this with { Fishing = choice },
        _ => throw new ArgumentOutOfRangeException(nameof(profession))
    };
}

public sealed record ProfessionInfo(string Title, string Profile1, string Profile2,
    string Option1, string Option2, string Option3)
{
    public const string Bags = "Останавливаться при заполнении сумок";

    public string ProfileName(int number) => number switch
    {
        1 => Profile1,
        2 => Profile2,
        _ => throw new ArgumentOutOfRangeException(nameof(number))
    };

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
