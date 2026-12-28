using System.Collections.Immutable;

namespace ArduionoGamepad.Rotations;

/// <summary>Причина выбора или пропуска одной строки. Отсутствие данных отличается от ложного условия.</summary>
public enum Verdict { Chosen, Disabled, Unavailable, WrongTarget, Failed, Missing, LowerPriority, Dead }

/// <summary>Номер видимой строки, исходное правило и два уровня объяснения.</summary>
public sealed record Decision(int Priority, Rule Rule, Verdict Verdict, string Reason, string Detail);
/// <summary>Решение для одного ручного состояния вместе с результатами всех проверок.</summary>
public sealed record Preview(Decision? Selected, ImmutableArray<Decision> Decisions)
{
    /// <summary>Имя выбранной способности либо ожидание, если ни одно правило не подходит.</summary>
    public string Next => Selected?.Rule.Ability ?? "Ждать";
    /// <summary>Короткий вывод для карточки результата.</summary>
    public string Summary => Selected is { } picked
        ? $"№{picked.Priority} · {picked.Rule.Aim.Label()} · {picked.Rule.Key}"
        : Decisions.IsEmpty ? "В ротации нет правил." : "Ни одно включённое правило не подходит.";
}

// Определяем выбор для одного переданного состояния.
// Результат содержит только рекомендацию и её объяснение.
/// <summary>Общий контракт выбора правила для редактора, сравнения и локальных тренировок.</summary>
public interface IRotationPreview
{
    /// <summary>Проверяет ротацию на переданном примере. Возвращает объяснения, не меняя исходных данных.</summary>
    Preview Evaluate(Rotation rotation, CombatSample sample);
}

/// <summary>Выбирает первую подходящую строку сверху, сохраняя причины для всех остальных.</summary>
public sealed class RotationPreview : IRotationPreview
{
    /// <summary>Выбирает первое подходящее правило. Остальные проверяет для объяснения каждого пропуска.</summary>
    public Preview Evaluate(Rotation rotation, CombatSample sample)
    {
        RotationValidation.Check(rotation);
        sample.Validate();
        Decision? picked = null;
        var rows = ImmutableArray.CreateBuilder<Decision>(rotation.Rules.Length);
        foreach (var rule in rotation.Rules)
        {
            var check = Inspect(rule.When, sample);
            var (verdict, reason) = Choose(rule, sample, check.Matches, picked);
            var row = new Decision(rows.Count + 1, rule, verdict, reason, check.Text);
            rows.Add(row);
            if (verdict == Verdict.Chosen)
                picked = row;
        }
        return new Preview(picked, rows.MoveToImmutable());
    }

    // Порядок проверок определяет главную причину, которую увидит пользователь.
    private static (Verdict, string) Choose(Rule rule, CombatSample sample, bool? matches, Decision? picked)
    {
        if (!rule.Enabled)
            return (Verdict.Disabled, "Правило выключено");
        if (sample.Health == 0)
            return (Verdict.Dead, "Здоровье персонажа равно нулю");
        if (!sample.Ready(rule.Ability))
            return (Verdict.Unavailable, "Способность недоступна");
        if (!TargetFits(rule.Aim, sample.Target))
            return (Verdict.WrongTarget, sample.Target == TargetKind.None
                ? "Не выбрана цель" : "Для этой способности нужен противник");
        if (matches == null)
            return (Verdict.Missing, "Нет цели для проверки условия");
        if (matches == false)
            return (Verdict.Failed, "Условия не выполнены");
        if (picked != null)
            return (Verdict.LowerPriority, $"Подходит, но выше выбрано №{picked.Priority} «{picked.Rule.Ability}»");
        return (Verdict.Chosen, "Первое подходящее правило");
    }

    // Проверяем совместимость назначения способности с текущей целью независимо от дерева условий.
    internal static bool TargetFits(Aim aim, TargetKind target) => aim switch
    {
        Aim.Self or Aim.Ally => true,
        Aim.Current => target != TargetKind.None,
        Aim.Enemy => target is TargetKind.Creature or TargetKind.EnemyPlayer or TargetKind.Boss,
        _ => false
    };

    // Вычисляем дерево с тремя исходами. НЕ не превращает неизвестное значение в истинное.
    private static (bool? Matches, string Text) Inspect(Expression node, CombatSample sample)
    {
        if (node is Test test)
        {
            decimal? actual = sample.Read(test);
            if (actual is null)
                return (null, $"{test.Describe()} (нет цели)");
            bool passes = CompareValue(actual.Value, test.Operator, test.Value) ^ test.Negated;
            string current = test.Metric.Format(actual.Value);
            return (passes, $"{test.Describe()} (сейчас {current}, {(passes ? "верно" : "неверно")})");
        }
        var group = (Group)node;
        if (group.Children.IsEmpty)
            return (true, "Без дополнительных условий");
        var children = group.Children.Select(n => Inspect(n, sample)).ToArray();
        // У отсутствующей цели значение неизвестно даже под НЕ. Ложь в И или истина в ИЛИ уже определяют ответ.
        bool and = group.Join == Join.All;
        bool? result = children.Any(x => x.Matches == !and) ? !and :
            children.Any(x => x.Matches is null) ? null : and;
        if (children.Length == 1 && !group.Negated)
            return children[0];
        bool? final = group.Negated ? !result : result;
        string label = (group.Negated ? "НЕ " : "") + (group.Join == Join.All ? "И" : "ИЛИ");
        string lines = string.Join("\n", children.Select(x => "  • " + x.Text.Replace("\n", "\n    ")));
        return (final, $"{label} · {Truth(final)}\n{lines}");
    }

    // Переводим результат и отсутствие данных в подписи разбора.
    private static string Truth(bool? matches) => matches switch
    {
        true => "верно", false => "неверно", null => "нет данных"
    };

    // Сопоставляем числовые значения одного показателя без скрытого округления.
    internal static bool CompareValue(decimal actual, Compare op, decimal value) => op switch
    {
        Compare.Equal => actual == value,
        Compare.NotEqual => actual != value,
        Compare.Less => actual < value,
        Compare.AtMost => actual <= value,
        Compare.AtLeast => actual >= value,
        Compare.Greater => actual > value,
        _ => throw new ArgumentException("Неизвестное сравнение.")
    };
}
