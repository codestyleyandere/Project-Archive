using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Sirus.Rotations;

public enum Aim { Self, Enemy, Ally, Current }
public enum Unit { Self, Target, Ally }
public enum TargetKind { None, Creature, EnemyPlayer, Boss, Ally }
public enum Metric
{
    PlayerHealth, TargetHealth, AllyHealth, Primary, Secondary,
    Buff, BuffStacks, BuffSeconds, Debuff, DebuffStacks, DebuffSeconds,
    Ready, Distance, Enemies, InCombat, TargetType, Interruptible, Attacked
}
public enum Compare { Equal, NotEqual, Less, AtMost, AtLeast, Greater }
public enum Join { All, Any }

// Names and key labels are data only. No commands, scripts, live readers or input sinks.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Test), "test")]
[JsonDerivedType(typeof(Group), "group")]
public abstract record Expression([property: JsonRequired] bool Negated);

public sealed record Test(
    [property: JsonRequired] Metric Metric,
    [property: JsonRequired] Compare Operator,
    [property: JsonRequired] decimal Value,
    string Name = "", Unit Unit = Unit.Self, bool Negated = false) : Expression(Negated);

public sealed record Group(
    [property: JsonRequired] Join Join,
    [property: JsonRequired] ImmutableArray<Expression> Children,
    bool Negated = false) : Expression(Negated)
{
    public static Group All(params Expression[] children) => new(Join.All, [.. children]);

    public IEnumerable<Test> Leaves()
    {
        foreach (Expression node in Children)
        {
            if (node is Test test)
                yield return test;
            else if (node is Group group)
                foreach (var child in group.Leaves())
                    yield return child;
        }
    }
}

public sealed record Rule(string Ability, string Key, [property: JsonRequired] Aim Aim,
    Group When, [property: JsonRequired] bool Enabled = true);

public sealed record Rotation(string Name, ImmutableArray<Rule> Rules)
{
    public static Rotation Example => new("Одна цель", [
        new("Защита", "1", Aim.Self, Group.All(new Test(Metric.PlayerHealth, Compare.AtMost, 35))),
        new("Прерывание", "2", Aim.Enemy, Group.All(new Test(Metric.Interruptible, Compare.Equal, 1))),
        new("Обычная атака", "3", Aim.Enemy, Group.All())
    ]);

    public Rotation Move(int from, int to) =>
        this with { Rules = Rules.RemoveAt(from).Insert(to, Rules[from]) };
    public Rotation Set(int index, Rule rule) =>
        this with { Rules = index == Rules.Length ? Rules.Add(rule) : Rules.SetItem(index, rule) };
    public Rotation Remove(int index) => this with { Rules = Rules.RemoveAt(index) };
}

// A profile can exist without rotations. Removing the last one never re-creates an example.
public sealed record Specialization(string Character, string Spec,
    ImmutableArray<Rotation> Rotations, [property: JsonRequired] int Selected)
{
    [JsonIgnore] public Rotation? Active => Selected < 0 ? null : Rotations[Selected];
    public Specialization Add(Rotation rotation) =>
        this with { Rotations = Rotations.Add(rotation), Selected = Rotations.Length };
    public Specialization Update(Rotation rotation) =>
        this with { Rotations = Rotations.SetItem(Selected, rotation) };
    public Specialization Delete() =>
        this with { Rotations = Rotations.RemoveAt(Selected), Selected = Math.Min(Selected, Rotations.Length - 2) };

    public string FreeName(string requested)
    {
        var used = Rotations.Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = requested;
        for (int i = 2; used.Contains(name); ++i)
        {
            string suffix = $" ({i})";
            string prefix = requested[..Math.Min(requested.Length, RotationValidation.NameLength - suffix.Length)];
            if (prefix.Length > 0 && char.IsHighSurrogate(prefix[^1]))
                prefix = prefix[..^1];
            name = prefix.TrimEnd() + suffix;
        }
        return name;
    }
}

public sealed record Library(int Version, ImmutableArray<Specialization> Profiles, [property: JsonRequired] int Current)
{
    public static Library Start(string character) =>
        new(1, [new(character, "Воздаяние", [Rotation.Example], 0)], 0);
    [JsonIgnore] public Specialization Profile => Profiles[Current];
    public Library Update(Specialization profile) => this with { Profiles = Profiles.SetItem(Current, profile) };
    public Library Open(string character, string spec)
    {
        character = character.Trim().Normalize();
        spec = spec.Trim().Normalize();
        int index = 0;
        foreach (var profile in Profiles)
        {
            if (string.Equals(character, profile.Character, StringComparison.OrdinalIgnoreCase))
            {
                character = profile.Character;
                if (string.Equals(spec, profile.Spec, StringComparison.OrdinalIgnoreCase))
                    return this with { Current = index };
            }
            index++;
        }
        return this with { Profiles = Profiles.Add(new(character, spec, [], -1)), Current = index };
    }
}
