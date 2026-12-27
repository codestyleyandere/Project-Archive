using System.Globalization;

namespace Sirus.Rotations;

public sealed record FieldInfo(string Label, int Max, string Suffix = "", bool Flag = false, int Scale = 1)
{
    public bool Valid(decimal value) => value >= 0 && value <= Max && decimal.IsInteger(value * Scale);

    public string Format(decimal value) =>
        Flag ? value == 1 ? "да" : "нет" : value.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) + Suffix;
}

public static class Fields
{
    public static FieldInfo Info(this Metric field) => field switch
    {
        Metric.PlayerHealth => new("Моё здоровье", 100, "%"),
        Metric.TargetHealth => new("Здоровье цели", 100, "%"),
        Metric.AllyHealth => new("Здоровье союзника", 100, "%"),
        Metric.Primary => new("Основной ресурс", 100, "%"),
        Metric.Secondary => new("Дополнительный ресурс", 9999),
        Metric.Buff => new("Есть бафф", 1, Flag: true),
        Metric.BuffStacks => new("Стаки баффа", 9999),
        Metric.BuffSeconds => new("Остаток баффа", 86400, " с", Scale: 10),
        Metric.Debuff => new("Есть дебафф", 1, Flag: true),
        Metric.DebuffStacks => new("Стаки дебаффа", 9999),
        Metric.DebuffSeconds => new("Остаток дебаффа", 86400, " с", Scale: 10),
        Metric.Ready => new("Способность доступна", 1, Flag: true),
        Metric.Distance => new("Расстояние до цели", 10000, " м", Scale: 10),
        Metric.Enemies => new("Число противников", 9999),
        Metric.InCombat => new("В бою", 1, Flag: true),
        Metric.TargetType => new("Тип цели", (int)TargetKind.Ally),
        Metric.Interruptible => new("Можно прервать заклинание цели", 1, Flag: true),
        Metric.Attacked => new("На меня напали", 1, Flag: true),
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };

    public static bool IsEffect(this Metric field) => field is >= Metric.Buff and <= Metric.DebuffSeconds;
    public static bool IsDebuff(this Metric field) => field is >= Metric.Debuff and <= Metric.DebuffSeconds;
    public static bool NeedsName(this Metric field) => field.IsEffect() || field == Metric.Ready;
    public static bool IsChoice(this Metric field) => field.Info().Flag || field == Metric.TargetType;

    public static string Label(this Unit unit) => unit switch
    {
        Unit.Self => "Персонаж", Unit.Target => "Цель", Unit.Ally => "Союзник",
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };
    public static string Label(this Aim aim) => aim switch
    {
        Aim.Self => "На себя", Aim.Enemy => "Противник", Aim.Ally => "Союзник", Aim.Current => "Текущая цель",
        _ => throw new ArgumentOutOfRangeException(nameof(aim))
    };
    public static string Label(this TargetKind target) => target switch
    {
        TargetKind.None => "Нет цели", TargetKind.Creature => "Существо", TargetKind.EnemyPlayer => "Вражеский игрок",
        TargetKind.Boss => "Босс", TargetKind.Ally => "Союзник",
        _ => throw new ArgumentOutOfRangeException(nameof(target))
    };
    public static string Symbol(this Compare op) => op switch
    {
        Compare.Equal => "=", Compare.NotEqual => "≠", Compare.Less => "<", Compare.AtMost => "≤",
        Compare.AtLeast => "≥", Compare.Greater => ">",
        _ => throw new ArgumentOutOfRangeException(nameof(op))
    };

    public static string Format(this Metric metric, decimal value) =>
        metric == Metric.TargetType ? ((TargetKind)value).Label() : metric.Info().Format(value);

    public static string Describe(this Expression expr) => (expr.Negated ? "НЕ " : "") + (expr switch
    {
        Group { Children.Length: 0 } => "Без условий",
        Group group => Combine(group, group.Children.Select(Describe)),
        Test t => $"{t.Metric.Info().Label}" + (t.Metric.NeedsName() ? $" «{t.Name}»" : "") +
            (t.Metric.IsEffect() ? $" · {t.Unit.Label()}" : "") +
            $" {t.Operator.Symbol()} {t.Metric.Format(t.Value)}",
        _ => throw new ArgumentException("Неизвестное условие.")
    });

    public static string Combine(Group group, IEnumerable<string> pieces)
    {
        string text = string.Join(group.Join == Join.All ? " И " : " ИЛИ ", pieces);
        return group.Children.Length > 1 ? $"({text})" : text;
    }
}
