using System.Collections.Immutable;

namespace Sirus.Rotations;

public readonly record struct EffectId(Unit Unit, bool Debuff, string Name)
{
    public static EffectId From(Test test) => new(test.Unit, test.Metric.IsDebuff(), test.Name);
    internal EffectId Key => this with { Name = Name.Trim().Normalize().ToUpperInvariant() };
}

public sealed record SampleEffect(int Stacks, decimal Seconds);

/// <summary>A single manual scenario, independent of the profession and of the source of the rotation.</summary>
public sealed record CombatSample
{
    public int Health { get; init; } = 30;
    public int TargetHealth { get; init; } = 85;
    public int AllyHealth { get; init; } = 60;
    public int Primary { get; init; } = 70;
    public int Secondary { get; init; } = 3;
    public decimal Distance { get; init; } = 4;
    public int Enemies { get; init; } = 1;
    public TargetKind Target { get; init; } = TargetKind.Creature;
    public bool InCombat { get; init; } = true;
    public bool Interruptible { get; init; } = true;
    public bool Attacked { get; init; }

    private ImmutableHashSet<string> Unavailable { get; init; } =
        ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);
    private ImmutableDictionary<EffectId, SampleEffect> Effects { get; init; } =
        ImmutableDictionary<EffectId, SampleEffect>.Empty;

    public bool Ready(string ability) => !Unavailable.Contains(ability);
    public CombatSample WithAbility(string ability, bool ready) => this with
    {
        Unavailable = ready ? Unavailable.Remove(ability) : Unavailable.Add(ability)
    };

    public SampleEffect? Effect(EffectId id) => Effects.GetValueOrDefault(id.Key);

    public CombatSample WithEffect(EffectId id, SampleEffect? effect)
    {
        if (effect != null && (effect.Stacks < 1 || !Metric.BuffStacks.Info().Valid(effect.Stacks) ||
            effect.Seconds <= 0 || !Metric.BuffSeconds.Info().Valid(effect.Seconds)))
            throw new ArgumentOutOfRangeException(nameof(effect), "Активный эффект требует хотя бы один стак и положительное время.");
        return this with { Effects = effect == null ? Effects.Remove(id.Key) : Effects.SetItem(id.Key, effect) };
    }

    public void Validate()
    {
        if (!Enum.IsDefined(Target))
            throw new ArgumentException("Неизвестный тип цели.");
        foreach (var metric in new[] { Metric.PlayerHealth, Metric.TargetHealth, Metric.AllyHealth,
            Metric.Primary, Metric.Secondary, Metric.Distance, Metric.Enemies })
        {
            var field = metric.Info();
            if (!field.Valid(ReadValue(new Test(metric, Compare.Equal, 0))))
                throw new ArgumentException($"«{field.Label}» вне допустимого диапазона.");
        }
    }

    internal decimal? Read(Test test) =>
        Target == TargetKind.None && TestNeedsTarget(test) ? null : ReadValue(test);

    internal static bool TestNeedsTarget(Test test) =>
        test.Metric is Metric.TargetHealth or Metric.Distance or Metric.Interruptible ||
        test.Metric.IsEffect() && test.Unit == Unit.Target;

    private decimal ReadValue(Test test) => test.Metric switch
    {
        Metric.PlayerHealth => Health,
        Metric.TargetHealth => TargetHealth,
        Metric.AllyHealth => AllyHealth,
        Metric.Primary => Primary,
        Metric.Secondary => Secondary,
        Metric.Buff or Metric.Debuff => Effect(EffectId.From(test)) != null ? 1 : 0,
        Metric.BuffStacks or Metric.DebuffStacks => Effect(EffectId.From(test))?.Stacks ?? 0,
        Metric.BuffSeconds or Metric.DebuffSeconds => Effect(EffectId.From(test))?.Seconds ?? 0,
        Metric.Ready => Ready(test.Name) ? 1 : 0,
        Metric.Distance => Distance,
        Metric.Enemies => Enemies,
        Metric.InCombat => InCombat ? 1 : 0,
        Metric.TargetType => (int)Target,
        Metric.Interruptible => Interruptible ? 1 : 0,
        Metric.Attacked => Attacked ? 1 : 0,
        _ => throw new ArgumentException("Неизвестное условие.")
    };
}

public sealed record SampleFields(ImmutableArray<string> Abilities, ImmutableArray<EffectId> Effects)
{
    public static SampleFields For(Rotation rotation)
    {
        var conditions = rotation.Rules.SelectMany(r => r.When.Leaves()).ToArray();
        return new(
            [.. rotation.Rules.Select(r => r.Ability)
                .Concat(conditions.Where(t => t.Metric == Metric.Ready).Select(t => t.Name))
                .Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. conditions.Where(t => t.Metric.IsEffect()).Select(EffectId.From).DistinctBy(id => id.Key)]);
    }
}
