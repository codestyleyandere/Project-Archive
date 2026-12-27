using System.Collections.Immutable;

namespace Sirus.Rotations;

public enum Verdict { Chosen, Disabled, Unavailable, WrongTarget, Failed, Missing, LowerPriority, Dead }

public sealed record Decision(int Priority, Rule Rule, Verdict Verdict, string Reason, string Detail);
public sealed record Preview(Decision? Selected, ImmutableArray<Decision> Decisions)
{
    public string Next => Selected?.Rule.Ability ?? "Ждать";
    public string Summary => Selected is { } picked
        ? $"№{picked.Priority} · {picked.Rule.Aim.Label()} · {picked.Rule.Key}"
        : Decisions.IsEmpty ? "В ротации нет правил." : "Ни одно включённое правило не подходит.";
}

// This boundary is intentionally a pure question about a supplied state.
// The result includes no commands, timing, or references to a running client.
public interface IRotationPreview
{
    Preview Evaluate(Rotation rotation, CombatSample sample);
}

public sealed class RotationPreview : IRotationPreview
{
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

    internal static bool TargetFits(Aim aim, TargetKind target) => aim switch
    {
        Aim.Self or Aim.Ally => true,
        Aim.Current => target != TargetKind.None,
        Aim.Enemy => target is TargetKind.Creature or TargetKind.EnemyPlayer or TargetKind.Boss,
        _ => false
    };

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
        // An absent target is unknown, even under NOT. False AND unknown and true OR unknown are decisive.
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

    private static string Truth(bool? matches) => matches switch
    {
        true => "верно", false => "неверно", null => "нет данных"
    };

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
