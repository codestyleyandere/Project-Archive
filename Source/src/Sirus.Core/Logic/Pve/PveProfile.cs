using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Sirus.Core.Logic.Pve;

public enum PveMode { Hunt, Skin, Disenchant }
public enum HuntGoal { Kills, Leather, Loot, Minutes }
public enum HuntExample { Route, TwoWolves, Empty, Contested, Death, FullBags, Boundary, Foreign }
public enum SkinExample { Five, Foreign, Skill, Tool, Interrupted, Retry }
public enum EmptyZone { Wait, Move, Stop }

public sealed record HuntPlan
{
    public string Zone { get; init; } = "Сосновый бор";
    public int Radius { get; init; } = 40;
    public bool FollowRoute { get; init; }
    public string Route { get; init; } = "Поляна, Овраг, Ручей";
    public string Species { get; init; } = "Волк";
    public string Exclude { get; init; } = "";
    public bool SkipElite { get; init; } = true;
    public int GroupLimit { get; init; } = 2;
    public bool Loot { get; init; } = true;
    public bool Skin { get; init; } = true;
    public bool AllowOther { get; init; }
    public int MaxAttempts { get; init; } = 2;
    public int FreeSlots { get; init; } = 18;
    public int Reserve { get; init; } = 2;
    public int DeathLimit { get; init; } = 1;
    public int Minutes { get; init; } = 30;
    public int IdleMinutes { get; init; } = 2;
    public EmptyZone Empty { get; init; }
    public HuntGoal Goal { get; init; }
    public int Amount { get; init; } = 3;
    public int SkinGoal { get; init; } = 5;
    public HuntExample HuntExample { get; init; }
    public SkinExample SkinExample { get; init; }

    public static string[] Names(string value) => value.Split([',', ';'],
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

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

// Settings and checkpoints only. A saved profile can never start a session on its own.
public sealed record PveProfile(string Character, string Spec, string? Rotation)
{
    public PveMode Mode { get; init; }
    public HuntPlan Hunt { get; init; } = new();
    public SalvagePlan Salvage { get; init; } = new();

    [JsonIgnore] public bool NeedsRotation => Mode == PveMode.Hunt;

    public void Check()
    {
        Text(Character, "Персонаж");
        Text(Spec, "Специализация");
        if (Rotation != null)
            Text(Rotation, "Ротация");
        if (!Enum.IsDefined(Mode) || Hunt == null || Salvage == null)
            throw new InvalidDataException("Проверьте профиль PvE.");
        Hunt.Check();
        Salvage.Check();
    }

    internal static void Range(int value, int min, int max, string field)
    {
        if (value < min || value > max)
            throw new InvalidDataException($"«{field}» — укажите число от {min} до {max}.");
    }

    internal static void Text(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64 || value.Any(char.IsControl))
            throw new InvalidDataException($"«{field}» — укажите от 1 до 64 символов.");
    }

    internal static void List(string value, string field, bool required = false)
    {
        if (value == null || value.Length > 512 || value.Any(char.IsControl))
            throw new InvalidDataException($"Проверьте поле «{field}».");
        var names = HuntPlan.Names(value);
        if ((required && names.Length == 0) || names.Length > 32 || names.Any(n => n.Length > 64))
            throw new InvalidDataException($"Проверьте список «{field}». До 32 названий по 64 символа.");
    }
}

public sealed record PveTotals(int Kills, int Defenses, int Loot, int Skinned, int Leather, int Skipped,
    int Deaths, int FreeSlots, TimeSpan Idle, ImmutableDictionary<string, int> BySpecies,
    int Disenchanted, ImmutableDictionary<string, int> Materials, bool RequiresReconciliation);

public sealed record PveReport(Guid Id, DateTimeOffset Started, PveProfile Profile, SessionSummary Session,
    string Goal, string Progress, PveTotals Totals)
{
    public bool IsDemo => true;
    public string Source => "Локальные тестовые события";
}
