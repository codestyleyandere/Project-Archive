using System.Collections.Immutable;

namespace Sirus.Rotations;

// A branch carries only the remaining comparisons and the ranges narrowed so far.
// Alternatives share immutable state, without expanding the whole expression to DNF.
internal sealed class ConditionSearch
{
    private sealed record Step(Expression Node, bool Invert, Step? Next);
    private readonly record struct Variable(Metric Field, Unit Unit, string Name);
    private readonly record struct Range(int Low, int High, ImmutableHashSet<int> Excluded)
    {
        public bool IsEmpty => Low > High;

        public Range Narrow(Compare op, int bound)
        {
            int lo = Low, hi = High;
            var excluded = Excluded;
            switch (op)
            {
                case Compare.Equal:
                    lo = Math.Max(lo, bound);
                    hi = Math.Min(hi, bound);
                    break;
                case Compare.NotEqual: excluded = excluded.Add(bound); break;
                case Compare.AtMost: hi = Math.Min(hi, bound); break;
                case Compare.Less: hi = Math.Min(hi, bound - 1); break;
                case Compare.AtLeast: lo = Math.Max(lo, bound); break;
                case Compare.Greater: lo = Math.Max(lo, bound + 1); break;
            }
            while (lo <= hi && excluded.Contains(lo)) lo++;
            while (lo <= hi && excluded.Contains(hi)) hi--;
            return new Range(lo, hi, excluded);
        }
    }

    private int _budget = 180_000;
    public bool Exhausted => _budget <= 0;

    public bool? Possible(Expression candidate, List<Expression> alsoRequired, List<Expression> blocked)
    {
        int remaining = Math.Min(8_000, _budget);
        Step? tail = null;
        foreach (var prior in blocked)
            tail = new(prior, true, tail);
        foreach (var necessary in alsoRequired)
            tail = new(necessary, false, tail);
        var stack = new Stack<(Step? Step, ImmutableDictionary<Variable, Range> Bounds)>();
        stack.Push((new(candidate, false, tail), ImmutableDictionary<Variable, Range>.Empty));
        while (stack.TryPop(out var item))
        {
            var (step, bounds) = item;
            if (step == null)
                return true;
            if (remaining-- <= 0)
                return null;
            _budget--;
            bool inverted = step.Invert ^ step.Node.Negated;
            if (step.Node is Test test)
            {
                if (TryApply(ref bounds, test, inverted))
                    stack.Push((step.Next, bounds));
                continue;
            }

            var group = (Group)step.Node;
            bool all = (group.Join == Join.All) ^ inverted;
            var chain = step.Next;
            for (int i = group.Children.Length - 1; i >= 0; i--)
            {
                var pending = new Step(group.Children[i], inverted, chain);
                if (all)
                    chain = pending;
                else
                    stack.Push((pending, bounds));
            }
            if (all)
                stack.Push((chain, bounds));
        }
        return false;
    }

    private static bool TryApply(ref ImmutableDictionary<Variable, Range> bounds, Test test, bool inverted)
    {
        var key = new Variable(test.Metric, test.Unit, test.Name.ToUpperInvariant());
        int scale = test.Metric.Info().Scale;
        var range = Domain(bounds, key).Narrow(inverted ? Opposite(test.Operator) : test.Operator,
            (int)(test.Value * scale));
        if (range.IsEmpty)
            return false;
        bounds = bounds.SetItem(key, range);

        if (!test.Metric.IsEffect())
            return true;
        // For the same named effect, presence, positive stacks and positive seconds imply each other.
        var flag = key with { Field = test.Metric.IsDebuff() ? Metric.Debuff : Metric.Buff };
        var presence = Domain(bounds, flag);
        if (range.Low > 0)
            presence = presence.Narrow(Compare.Equal, 1);
        if (range.High == 0)
            presence = presence.Narrow(Compare.Equal, 0);
        if (presence.IsEmpty)
            return false;
        bounds = bounds.SetItem(flag, presence);
        return true;
    }

    private static Range Domain(ImmutableDictionary<Variable, Range> bounds, Variable key)
    {
        if (!bounds.TryGetValue(key, out var range))
        {
            var field = key.Field.Info();
            range = new Range(0, field.Max * field.Scale, ImmutableHashSet<int>.Empty);
        }
        if (key.Field.IsEffect() && key.Field is not Metric.Buff and not Metric.Debuff)
        {
            var flag = key with { Field = key.Field.IsDebuff() ? Metric.Debuff : Metric.Buff };
            if (bounds.TryGetValue(flag, out var presence))
            {
                if (presence.High == 0)
                    return range.Narrow(Compare.Equal, 0);
                if (presence.Low == 1)
                    return range.Narrow(Compare.Greater, 0);
            }
        }
        return range;
    }

    private static Compare Opposite(Compare op) => op switch
    {
        Compare.Equal => Compare.NotEqual, Compare.NotEqual => Compare.Equal,
        Compare.Less => Compare.AtLeast, Compare.AtMost => Compare.Greater,
        Compare.AtLeast => Compare.Less, Compare.Greater => Compare.AtMost,
        _ => throw new ArgumentOutOfRangeException(nameof(op))
    };
}
