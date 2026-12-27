using System.Collections.Immutable;

namespace Sirus.Rotations;

public enum Issue { Contradiction, Unreachable, NeedsFallback, Incomplete }
public sealed record Warning(int Priority, Issue Issue, string Reason);

/// <summary>Proves impossibility over the same finite domains as the manual form. A budget limit never proves a warning.</summary>
public static class RotationDiagnostics
{
    public static ImmutableArray<Warning> Analyze(Rotation rotation)
    {
        RotationValidation.Check(rotation);
        var result = ImmutableArray.CreateBuilder<Warning>();
        var prior = new List<Expression>();
        var ready = new List<Expression>();
        var search = new ConditionSearch();
        for (int i = 0; i < rotation.Rules.Length; i++)
        {
            Rule rule = rotation.Rules[i];
            var current = Eligible(rule);
            var possible = search.Possible(current, [], []);
            if (possible == false)
            {
                result.Add(new(i + 1, Issue.Contradiction,
                    "Противоречие. Условия несовместимы друг с другом, целью или обязательной доступностью способности."));
                continue;
            }
            if (!rule.Enabled)
                continue;
            var reachable = prior.Count == 0 ? possible : search.Possible(current, [], prior);
            if (possible is null || reachable is null)
            {
                result.Add(new(i + 1, Issue.Incomplete, "Слишком много сочетаний. Статическая проверка неполная."));
            }
            else if (!reachable.Value)
            {
                result.Add(new(i + 1, Issue.Unreachable, "Недостижимо. При выполнении этих условий всегда подходит более высокое правило."));
                continue;
            }
            else if (prior.Count > 0 && search.Possible(current, ready, prior) == false &&
                search.Possible(current, ready, []) == true)
            {
                result.Add(new(i + 1, Issue.NeedsFallback,
                    "Резервное правило. Его перекрывают строки выше, пока все их способности доступны."));
            }
            prior.Add(current);
            ready.Add(new Test(Metric.Ready, Compare.Equal, 1, rule.Ability));
            if (search.Exhausted)
            {
                if (result.Count == 0 || result[^1].Issue != Issue.Incomplete)
                    result.Add(new(i + 1, Issue.Incomplete, "Проверка сложной ротации ограничена. Часть приоритетов не проверена."));
                break;
            }
        }
        return result.ToImmutable();
    }

    private static Expression Eligible(Rule rule)
    {
        var checks = new List<Expression> {
            new Test(Metric.PlayerHealth, Compare.Greater, 0),
            new Test(Metric.Ready, Compare.Equal, 1, rule.Ability)
        };
        foreach (var kind in Enum.GetValues<TargetKind>())
            if (!RotationPreview.TargetFits(rule.Aim, kind))
                checks.Add(new Test(Metric.TargetType, Compare.NotEqual, (int)kind));
        checks.Add(KnownTrue(rule.When));
        return Group.All([.. checks]);
    }

    // Push NOT to the leaves before adding target guards. Both a missing comparison and
    // its negation are unknown, so neither can be used to win a priority slot.
    private static Expression KnownTrue(Expression node, bool inverted = false)
    {
        inverted ^= node.Negated;
        if (node is Test test)
        {
            var leaf = test with { Negated = inverted };
            return CombatSample.TestNeedsTarget(test)
                ? Group.All(new Test(Metric.TargetType, Compare.NotEqual, (int)TargetKind.None), leaf)
                : leaf;
        }
        var group = (Group)node;
        var join = (group.Join == Join.All) ^ inverted ? Join.All : Join.Any;
        return new Group(join, [.. group.Children.Select(child => KnownTrue(child, inverted))]);
    }
}
