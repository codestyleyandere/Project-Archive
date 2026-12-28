using ArduionoGamepad.Rotations;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки объяснений противоречий и недостижимых правил.</summary>
public sealed class RotationDiagnosticsTests
{
    // Строит правило для заданной группы с выбранным именем и целью.
    private static Rule Make(Group conditions, string name = "Пример", Aim aim = Aim.Self) =>
        new(name, "1", aim, conditions);
    // Требует ровно одно предупреждение и возвращает его для проверки.
    private static Warning Only(params Rule[] rules) =>
        Assert.Single(RotationDiagnostics.Analyze(new("Тест", [.. rules])));
    // Выражает ограничение на здоровье персонажа.
    private static Test Hp(Compare op, int value) => new(Metric.PlayerHealth, op, value);

    /// <summary>Учитываются строгие границы, отрицания групп и неявные требования.</summary>
    [Fact]
    public void ContradictionsIncludeBoundsStrictnessNegatedGroupsAndImplicitRequirements()
    {
        var low = Hp(Compare.AtMost, 35);
        var high = Hp(Compare.AtLeast, 35);
        Assert.Empty(RotationDiagnostics.Analyze(Rotation.Example));
        Assert.Empty(RotationDiagnostics.Analyze(new("Тест", [Make(Group.All(low, high))])));
        foreach (var conditions in new[] {
            Group.All(low, high, Hp(Compare.NotEqual, 35)),
            Group.All(low, new Group(Join.Any, [low, high], true)),
            Group.All(Hp(Compare.Equal, 0)),
            Group.All(new Test(Metric.Ready, Compare.Equal, 0, "пример")),
            Group.All(new Test(Metric.Distance, Compare.Greater, 2.2m), new Test(Metric.Distance, Compare.Less, 2.3m)),
            Group.All(new Test(Metric.TargetType, Compare.Equal, 0), new Test(Metric.Distance, Compare.AtMost, 5, Negated: true)),
            Group.All(new Test(Metric.Attacked, Compare.Equal, 1), new Test(Metric.Attacked, Compare.NotEqual, 1))
        })
            Assert.Equal(Issue.Contradiction, Only(Make(conditions)).Issue);
        var friendly = new Test(Metric.TargetType, Compare.Equal, (int)TargetKind.Ally);
        Assert.Equal(Issue.Contradiction, Only(Make(Group.All(friendly), aim: Aim.Enemy)).Issue);
    }

    /// <summary>Сопоставление эффектов требует общего владельца и типа.</summary>
    [Fact]
    public void EffectsAreCorrelatedOnlyOnTheSameUnitAndType()
    {
        var absent = new Test(Metric.Buff, Compare.Equal, 0, "Щит", Unit.Ally);
        var stacks = new Test(Metric.BuffStacks, Compare.Greater, 0, "ЩИТ", Unit.Ally);
        var duration = new Test(Metric.BuffSeconds, Compare.AtMost, 0, "Щит", Unit.Ally);
        Assert.Equal(Issue.Contradiction, Only(Make(Group.All(stacks, absent))).Issue);
        Assert.Equal(Issue.Contradiction, Only(Make(Group.All(duration, stacks))).Issue);
        Assert.Equal(Issue.Contradiction, Only(Make(Group.All(stacks, duration))).Issue);
        Assert.Empty(RotationDiagnostics.Analyze(new("Тест", [Make(Group.All(stacks, absent with { Unit = Unit.Self },
            duration with { Metric = Metric.DebuffSeconds }))])));
    }

    /// <summary>Недостижимость может зависеть от нескольких правил и их готовности.</summary>
    [Fact]
    public void ShadowingRespectsCooldownsAndCanInvolveSeveralHigherRules()
    {
        var first = Make(Group.All(Hp(Compare.Less, 35)));
        var second = Make(Group.All(Hp(Compare.AtLeast, 35)));
        var last = Make(Group.All());
        var overlap = Only(first, second, last);
        Assert.Equal(3, overlap.Priority);
        Assert.Equal(Issue.Unreachable, overlap.Issue);
        Assert.Equal(Issue.Unreachable, Only(last, first).Issue);
        Assert.Equal(Issue.NeedsFallback, Only(last with { Ability = "Другая" }, first).Issue);
        Assert.Empty(RotationDiagnostics.Analyze(new("Тест", [last with { Enabled = false }, first])));
        Assert.Empty(RotationDiagnostics.Analyze(new("Тест", [first, second])));
        var fallback = Make(Group.All(new Test(Metric.Ready, Compare.Equal, 0, "Пример")), "Резерв");
        Assert.Empty(RotationDiagnostics.Analyze(new("Тест", [last, fallback])));
    }

    /// <summary>Для малых выражений вывод сверяется с полным перебором состояний.</summary>
    [Fact]
    public void ProofsAgreeWithAllStatesForRandomSmallExpressions()
    {
        var random = new Random(18414);
        var preview = new RotationPreview();
        Group Generate(int depth)
        {
            Expression Child()
            {
                if (depth > 0 && random.Next(3) == 0)
                    return Generate(depth - 1);
                return random.Next(2) == 0
                    ? new Test(Metric.InCombat, Compare.Equal, random.Next(2), Negated: random.Next(2) == 0)
                    : new Test(Metric.PlayerHealth, (Compare)random.Next(6), random.Next(0, 101), Negated: random.Next(2) == 0);
            }
            return new Group((Join)random.Next(2), [Child(), Child()], random.Next(2) == 0);
        }
        for (int example = 0; example < 24; example++)
        {
            var rotation = new Rotation("Проверка", [Make(Generate(2)), Make(Generate(2)), Make(Generate(2))]);
            var warnings = RotationDiagnostics.Analyze(rotation);
            var canMatch = new HashSet<int>();
            var canWin = new HashSet<int>();
            for (int health = 1; health <= 100; health++)
                foreach (bool combat in new[] { true, false })
                {
                    var result = preview.Evaluate(rotation, new CombatSample { Health = health, InCombat = combat });
                    foreach (var row in result.Decisions)
                    {
                        if (row.Verdict is Verdict.Chosen or Verdict.LowerPriority)
                            canMatch.Add(row.Priority);
                        if (row.Verdict == Verdict.Chosen)
                            canWin.Add(row.Priority);
                    }
                }
            for (int priority = 1; priority <= 3; priority++)
            {
                Issue? expected = !canMatch.Contains(priority) ? Issue.Contradiction :
                    !canWin.Contains(priority) ? Issue.Unreachable : null;
                Assert.Equal(expected, warnings.SingleOrDefault(w => w.Priority == priority)?.Issue);
            }
        }
    }

    /// <summary>Исчерпание лимита вычислений не доказывает противоречие.</summary>
    [Fact]
    public void BudgetNeverTurnsUnknownIntoProof()
    {
        var branches = Enumerable.Range(0, 18).Select(i => (Expression)new Group(Join.Any, [
            new Test(Metric.Ready, Compare.Equal, 1, $"Связь {i}"),
            new Test(Metric.Ready, Compare.Equal, 0, $"Связь {i}")
        ])).ToList();
        branches.Add(Hp(Compare.Less, 1));
        var rule = Make(Group.All([.. branches]));
        Assert.Equal(Issue.Incomplete, Only(rule).Issue);
    }
}
