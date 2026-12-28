using System.Collections.Immutable;

namespace ArduionoGamepad.Rotations;

/// <summary>Результат выбора и последовательность учебных действий для одной версии.</summary>
public sealed record ComparisonSide(Preview Choice, TrainingDuel Duel);
/// <summary>Две версии проверяются на одной исходной ситуации. Разница описывает первое существенное расхождение.</summary>
public sealed record StepComparison(CombatSample Sample, ComparisonSide Left, ComparisonSide Right, string? Difference)
{
    /// <summary>Показывает, есть ли смысл выделять строку сравнения.</summary>
    public bool Changed => Difference != null;
}

/// <summary>
/// Оба варианта получают один и тот же неизменяемый ручной шаг. Конец одного поединка
/// никогда не переносится в другой шаг. В отчёте объясняем первое наблюдаемое расхождение.
/// </summary>
public static class RotationComparison
{
    /// <summary>Проверяет каждую версию на каждой ситуации отдельно, без переноса состояния предыдущего поединка.</summary>
    public static ImmutableArray<StepComparison> Run(IRotationPreview engine, Rotation left, Rotation right,
        ImmutableArray<CombatSample> samples)
    {
        if (samples.IsDefaultOrEmpty || samples.Length > ComparisonSet.Limit)
            throw new InvalidDataException($"Для сравнения нужен набор из 1–{ComparisonSet.Limit} шагов.");
        var rows = ImmutableArray.CreateBuilder<StepComparison>(samples.Length);
        foreach (var sample in samples)
        {
            if (sample == null)
                throw new InvalidDataException("В наборе пропущено состояние.");
            ComparisonSide Side(Rotation rotation)
            {
                var choice = engine.Evaluate(rotation, sample);
                return new(choice, TrainingDuel.Play(engine, rotation, sample, choice));
            }
            var a = Side(left);
            var b = ReferenceEquals(left, right) ? a : Side(right);
            rows.Add(new(sample, a, b, Explain(a, b)));
        }
        return rows.MoveToImmutable();
    }

    // Сначала сравниваем доступность и выбор правила, затем назначение, приоритет и ход поединка.
    private static string? Explain(ComparisonSide a, ComparisonSide b)
    {
        var x = a.Choice.Selected;
        var y = b.Choice.Selected;
        if (x == null && y == null)
            return null;
        if (x == null)
            return WhySkipped(y!.Rule, a.Choice, "А");
        if (y == null)
            return WhySkipped(x.Rule, b.Choice, "Б");
        if (!SameAbility(x.Rule, y.Rule))
            return WhySkipped(x.Rule, b.Choice, "Б") + " " + WhySkipped(y.Rule, a.Choice, "А");
        if (x.Rule.Aim != y.Rule.Aim)
            return $"У «{x.Rule.Ability}» разные цели. А — {x.Rule.Aim.Label()}. Б — {y.Rule.Aim.Label()}.";
        if (x.Rule.Key != y.Rule.Key)
            return $"Отличается подпись клавиши. А — {x.Rule.Key}. Б — {y.Rule.Key}.";
        if (x.Priority != y.Priority)
            return $"Действие совпало, позиция в списке изменилась с №{x.Priority} на №{y.Priority}.";

        int length = Math.Max(a.Duel.Steps.Length, b.Duel.Steps.Length);
        for (int i = 0; i < length; i++)
        {
            var first = a.Duel.Steps.ElementAtOrDefault(i);
            var second = b.Duel.Steps.ElementAtOrDefault(i);
            if (first != second)
                return $"Расхождение на действии {i + 1}. А — {Describe(first)}. Б — {Describe(second)}.";
        }
        return null;
    }

    // Передаём результат действия короткой подписью, в том числе в конце более короткого поединка.
    private static string Describe(TrainingStep? step) => step == null ? "нет следующего действия" :
        $"«{step.Ability}» · {step.Reason.TrimEnd('.')} · цель {step.Health}%";

    // Сопоставляем названия независимо от регистра, проверяя цель и клавишу отдельно.
    private static bool SameAbility(Rule a, Rule b) =>
        string.Equals(a.Ability, b.Ability, StringComparison.OrdinalIgnoreCase);

    // Находим соответствующее правило в другой версии и объясняем его пропуск.
    private static string WhySkipped(Rule action, Preview other, string side)
    {
        var rows = other.Decisions.Where(d => SameAbility(d.Rule, action)).ToArray();
        var match = rows.FirstOrDefault(d => d.Rule.Aim == action.Aim) ?? rows.FirstOrDefault();
        string title = $"«{action.Ability}» в варианте {side}";
        if (match == null)
            return $"{title} отсутствует.";
        string detail = match.Verdict == Verdict.Failed ? " · " + match.Detail : "";
        return $"{title} · №{match.Priority} · {match.Reason}{detail}.";
    }
}
