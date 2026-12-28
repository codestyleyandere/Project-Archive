using ArduionoGamepad.Rotations;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки выбора способности и объяснений для вручную заданного состояния.</summary>
public class RotationPreviewTests
{
    private static readonly RotationPreview Previewer = new();
    // Создаёт правило поддержки с переданными условиями.
    private static Rule Action(Group when) => new("Свет", "Ctrl+1", Aim.Self, when);
    // Сравнивает единственное правило с выбранным состоянием.
    private static Decision Run(Group when, CombatSample sample) =>
        Previewer.Evaluate(new("Проба", [Action(when)]), sample).Decisions[0];

    /// <summary>Разные снимки позволяют проверить все действия примера и ожидание.</summary>
    [Fact]
    public void DistributedSupportExampleSelectsEveryActionOrWaitsByChangingOnlyTheSnapshot()
    {
        var example = RotationStore.Import(Path.Combine(AppContext.BaseDirectory, "Examples", "support.rotation.json"));
        Assert.Empty(RotationDiagnostics.Analyze(example));
        var sample = new CombatSample { Primary = 20, AllyHealth = 60 };
        var healing = Previewer.Evaluate(example, sample);
        Assert.Equal("Исцеление", healing.Next);
        Assert.Equal(Aim.Ally, healing.Selected!.Rule.Aim);
        Assert.Equal("Барьер", Previewer.Evaluate(example, sample with { Primary = 19 }).Next);
        Assert.Equal("Барьер", Previewer.Evaluate(example, sample with { AllyHealth = 61 }).Next);
        var attacked = sample with { Primary = 19, Health = 70, Attacked = true };
        Assert.Equal("Барьер", Previewer.Evaluate(example, attacked).Next);
        var shielded = attacked.WithEffect(new(Unit.Self, false, "Барьер"), new(1, 10));
        Assert.Equal("Ждать", Previewer.Evaluate(example, shielded).Next);
        var mark = new EffectId(Unit.Ally, true, "Метка");
        Assert.Equal("Ждать", Previewer.Evaluate(example, shielded.WithEffect(mark, new(2, 1.5m))).Next);
        var cleanse = Previewer.Evaluate(example, shielded.WithEffect(mark, new(2, 1.6m)));
        Assert.Equal("Очищение", cleanse.Next);
        Assert.Equal("Alt+3", cleanse.Selected!.Rule.Key);
    }

    /// <summary>После первого выбора остаются объяснения по всему списку приоритетов.</summary>
    [Fact]
    public void IdeasExampleExplainsTheWholePriorityListEvenAfterSelection()
    {
        var rotation = Rotation.Example;
        var state = new CombatSample();
        var result = Previewer.Evaluate(rotation, state);
        Assert.Equal("Защита", result.Next);
        Assert.Equal([Verdict.Chosen, Verdict.LowerPriority, Verdict.LowerPriority],
            result.Decisions.Select(d => d.Verdict));
        Assert.Contains("30%", result.Selected!.Detail);
        Assert.Contains("35%", result.Selected.Detail);
        Assert.All(result.Decisions, row => Assert.False(string.IsNullOrWhiteSpace(row.Reason)));
        state = state.WithAbility("защита", false);
        var fallback = Previewer.Evaluate(rotation, state);
        Assert.Equal("Прерывание", fallback.Next);
        Assert.Equal(Verdict.Unavailable, fallback.Decisions[0].Verdict);
        Assert.Equal("Прерывание", Previewer.Evaluate(rotation.Move(1, 0), new()).Next);
        Assert.Equal("Защита", Previewer.Evaluate(rotation, new() { Health = 35 }).Next);
        var ordinary = Previewer.Evaluate(rotation, new() { Health = 36, Interruptible = false });
        Assert.Equal("Обычная атака", ordinary.Next);
        Assert.Equal(Verdict.Failed, ordinary.Decisions[0].Verdict);
        Assert.Equal(Verdict.Failed, ordinary.Decisions[1].Verdict);
    }

    /// <summary>Гибель, выключение, неподходящая цель и пустой список объясняют ожидание.</summary>
    [Fact]
    public void DeadDisabledIncompatibleAndEmptyExplainWaiting()
    {
        var example = Rotation.Example;
        var empty = Previewer.Evaluate(new("Пусто", []), new());
        Assert.Equal("Ждать", empty.Next);
        Assert.Contains("нет правил", empty.Summary);
        var dead = Previewer.Evaluate(example, new() { Health = 0 });
        Assert.Null(dead.Selected);
        Assert.All(dead.Decisions, d => Assert.Equal(Verdict.Dead, d.Verdict));
        var disabled = example.Set(0, example.Rules[0] with { Enabled = false });
        var friendly = Previewer.Evaluate(disabled, new() { Target = TargetKind.Ally });
        Assert.Equal("Ждать", friendly.Next);
        Assert.Equal([Verdict.Disabled, Verdict.WrongTarget, Verdict.WrongTarget], friendly.Decisions.Select(d => d.Verdict));
        var current = disabled.Set(2, example.Rules[2] with { Aim = Aim.Current });
        Assert.Null(Previewer.Evaluate(current, new() { Target = TargetKind.None }).Selected);
        Assert.Equal("Обычная атака", Previewer.Evaluate(current, new() { Target = TargetKind.Ally }).Next);
    }

    /// <summary>Отрицание сохраняет неизвестность цели, независимая ветвь может дать решение.</summary>
    [Fact]
    public void MissingTargetStaysUnknownThroughNegationButAnIndependentBranchCanDecide()
    {
        var state = new CombatSample { Target = TargetKind.None };
        var missing = new Test(Metric.Distance, Compare.Greater, 10, Negated: true);
        var no = new Test(Metric.InCombat, Compare.Equal, 0);
        Assert.Equal(Verdict.Missing, Run(Group.All(missing), state).Verdict);
        Assert.Equal(Verdict.Missing, Run(new(Join.Any, [missing, no], true), state).Verdict);
        Assert.Equal(Verdict.Failed, Run(Group.All(missing, no), state).Verdict);
        Assert.Equal(Verdict.Chosen, Run(new(Join.Any, [missing, no with { Negated = true }]), state).Verdict);
        Assert.Equal(Verdict.Chosen, Run(Group.All(new Test(Metric.TargetType, Compare.Equal, 0)), state).Verdict);
    }

    /// <summary>Ресурс союзника, факт атаки и вложенные отрицания проверяются раздельно.</summary>
    [Fact]
    public void AllyResourcesAttackAndNestedNegationAreIndependent()
    {
        var conditions = Group.All(new Test(Metric.AllyHealth, Compare.AtMost, 60),
            new Test(Metric.Primary, Compare.AtLeast, 20),
            new Group(Join.Any, [new Test(Metric.Attacked, Compare.Equal, 1),
                new Test(Metric.Secondary, Compare.Greater, 4)], true));
        var support = Action(conditions) with { Aim = Aim.Ally };
        var rotation = new Rotation("Помощь", [support]);
        var good = new CombatSample { Primary = 20, AllyHealth = 60, Secondary = 4, Target = TargetKind.None };
        Assert.NotNull(Previewer.Evaluate(rotation, good).Selected);
        Assert.Null(Previewer.Evaluate(rotation, good with { Primary = 19 }).Selected);
        Assert.Null(Previewer.Evaluate(rotation, good with { AllyHealth = 61 }).Selected);
        Assert.Null(Previewer.Evaluate(rotation, good with { Secondary = 5 }).Selected);
        Assert.Null(Previewer.Evaluate(rotation, good with { Attacked = true }).Selected);
    }

    /// <summary>Различаются тип, владелец, имя, число эффектов и оставшееся время.</summary>
    [Fact]
    public void DistinguishesEffectTypeOwnerNameStacksAndDuration()
    {
        var aura = new EffectId(Unit.Self, false, "Щит");
        var state = new CombatSample().WithEffect(aura, new(3, 4.5m))
            .WithEffect(new(Unit.Target, true, "щит"), new(1, 2));
        var group = Group.All(
            new Test(Metric.Buff, Compare.Equal, 1, "щит"),
            new Test(Metric.BuffStacks, Compare.Equal, 3, "ЩИТ"),
            new Test(Metric.BuffSeconds, Compare.Greater, 4.4m, "Щит"),
            new Test(Metric.Debuff, Compare.Equal, 0, "Щит"),
            new Test(Metric.DebuffStacks, Compare.Equal, 1, "Щит", Unit.Target),
            new Test(Metric.DebuffSeconds, Compare.Equal, 2, "Щит", Unit.Target),
            new Test(Metric.Buff, Compare.Equal, 0, "Щит", Unit.Ally));
        Assert.Equal(Verdict.Chosen, Run(group, state).Verdict);
        Assert.Equal(Verdict.Failed, Run(group, state.WithEffect(aura, null)).Verdict);
        Assert.Equal(Verdict.Failed, Run(group, state.WithEffect(aura, new(3, 4.4m))).Verdict);
        Assert.Equal(4, SampleFields.For(new("А", [Action(group)])).Effects.Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.WithEffect(aura, new(0, 2)));
    }

    /// <summary>Повторные правила и именные ссылки используют общую готовность способности.</summary>
    [Fact]
    public void AvailabilityIsSharedBetweenRepeatedRulesAndIncludesNamedReferences()
    {
        var group = Group.All(new Test(Metric.Ready, Compare.Equal, 0, "Блок"),
            new Test(Metric.Enemies, Compare.Greater, 2),
            new Test(Metric.TargetHealth, Compare.Less, 25),
            new Test(Metric.TargetType, Compare.NotEqual, (int)TargetKind.Ally));
        var rotation = new Rotation("Проверка", [Action(group), Action(Group.All()) with { Ability = "свет" }]);
        var state = new CombatSample { Enemies = 3, TargetHealth = 24 };
        Assert.Equal(["Свет", "Блок"], SampleFields.For(rotation).Abilities.ToArray());
        Assert.Equal(2, Previewer.Evaluate(rotation, state).Selected!.Priority);
        Assert.Equal(1, Previewer.Evaluate(rotation, state.WithAbility("БЛОК", false)).Selected!.Priority);
        Assert.Null(Previewer.Evaluate(rotation, state.WithAbility("Свет", false)).Selected);
        Assert.Throws<ArgumentException>(() => Previewer.Evaluate(rotation, state with { Distance = 0.01m }));
        Assert.Throws<ArgumentException>(() => Previewer.Evaluate(rotation, state with { Health = 101 }));
    }
}
