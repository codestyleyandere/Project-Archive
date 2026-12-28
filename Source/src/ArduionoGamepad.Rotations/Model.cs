using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ArduionoGamepad.Rotations;

/// <summary>Кому адресована способность. Не путать с тем, у кого проверяется эффект.</summary>
public enum Aim { Self, Enemy, Ally, Current }
/// <summary>Участник, для которого проверяется бафф или дебафф.</summary>
public enum Unit { Self, Target, Ally }
/// <summary>Тип текущей цели в ручном примере. Отсутствие цели задано отдельно.</summary>
public enum TargetKind { None, Creature, EnemyPlayer, Boss, Ally }
/// <summary>Виды условий. Подписи и границы задаёт Fields.Info, значения берутся из CombatSample.</summary>
public enum Metric
{
    PlayerHealth, TargetHealth, AllyHealth, Primary, Secondary,
    Buff, BuffStacks, BuffSeconds, Debuff, DebuffStacks, DebuffSeconds,
    Ready, Distance, Enemies, InCombat, TargetType, Interruptible, Attacked
}
/// <summary>Допустимые отношения между значением примера и заданным порогом.</summary>
public enum Compare { Equal, NotEqual, Less, AtMost, AtLeast, Greater }
/// <summary>Способ объединения дочерних выражений, все сразу либо хотя бы одно.</summary>
public enum Join { All, Any }

// Названия и обозначения клавиш служат подписями. Модель не исполняет команды или сценарии.
/// <summary>Общее основание условия и группы. Признак НЕ относится ко всему этому узлу.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Test), "test")]
[JsonDerivedType(typeof(Group), "group")]
public abstract record Expression([property: JsonRequired] bool Negated);

/// <summary>Одиночная проверка показателя. Для эффекта нужны также имя и участник.</summary>
public sealed record Test(
    [property: JsonRequired] Metric Metric,
    [property: JsonRequired] Compare Operator,
    [property: JsonRequired] decimal Value,
    string Name = "", Unit Unit = Unit.Self, bool Negated = false) : Expression(Negated);

/// <summary>Составное условие. Порядок частей сохраняется для объяснения в интерфейсе.</summary>
public sealed record Group(
    [property: JsonRequired] Join Join,
    [property: JsonRequired] ImmutableArray<Expression> Children,
    bool Negated = false) : Expression(Negated)
{
    /// <summary>Собирает группу И. Пустая корневая группа разрешает правило без дополнительных условий.</summary>
    public static Group All(params Expression[] children) => new(Join.All, [.. children]);

    /// <summary>Перечисляет простые проверки внутри вложенных групп для подготовки полей формы.</summary>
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

/// <summary>Строка с подписью способности, клавишей, целью и деревом условий. Приоритет задаётся позицией.</summary>
public sealed record Rule(string Ability, string Key, [property: JsonRequired] Aim Aim,
    Group When, [property: JsonRequired] bool Enabled = true)
{
    // Отсутствие описания в старом или импортированном правиле означает только совет.
    /// <summary>Необязательное изменение ручного состояния в учебном поединке.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TrainingEffect? Training { get; init; }
}

/// <summary>Именованный список от наивысшего приоритета к низшему.</summary>
public sealed record Rotation(string Name, ImmutableArray<Rule> Rules)
{
    /// <summary>Начальный пример с защитой, прерыванием и обычной атакой.</summary>
    public static Rotation Example => new("Одна цель", [
        new("Защита", "1", Aim.Self, Group.All(new Test(Metric.PlayerHealth, Compare.AtMost, 35)))
            { Training = new(TrainingKind.Guard) },
        new("Прерывание", "2", Aim.Enemy, Group.All(new Test(Metric.Interruptible, Compare.Equal, 1)))
            { Training = new(TrainingKind.Interrupt) },
        new("Обычная атака", "3", Aim.Enemy, Group.All())
            { Training = new(TrainingKind.Damage, 100) }
    ]);

    /// <summary>Переносит правило в другую позицию. Остальные сохраняют взаимный порядок.</summary>
    public Rotation Move(int from, int to) =>
        this with { Rules = Rules.RemoveAt(from).Insert(to, Rules[from]) };
    /// <summary>Заменяет одну строку в копии списка по индексу редактора.</summary>
    public Rotation Set(int index, Rule rule) =>
        this with { Rules = index == Rules.Length ? Rules.Add(rule) : Rules.SetItem(index, rule) };
    /// <summary>Удаляет правило по позиции, сохраняя исходную ротацию для отмены правки.</summary>
    public Rotation Remove(int index) => this with { Rules = Rules.RemoveAt(index) };
}

// Пустой профиль допустим. После удаления последней ротации пример заново не создаётся.
/// <summary>Ротации одной пары персонаж и специализация с индексом текущего выбора.</summary>
public sealed record Specialization(string Character, string Spec,
    ImmutableArray<Rotation> Rotations, [property: JsonRequired] int Selected)
{
    /// <summary>Текущая ротация или отсутствие выбора у пустой специализации.</summary>
    [JsonIgnore] public Rotation? Active => Selected < 0 ? null : Rotations[Selected];
    /// <summary>Добавляет запись в конец и делает её выбранной.</summary>
    public Specialization Add(Rotation rotation) =>
        this with { Rotations = Rotations.Add(rotation), Selected = Rotations.Length };
    /// <summary>Заменяет только выбранную ротацию профиля.</summary>
    public Specialization Update(Rotation rotation) =>
        this with { Rotations = Rotations.SetItem(Selected, rotation) };
    /// <summary>Сохраняет ближайший доступный выбор. Пустой список обозначается индексом минус один.</summary>
    public Specialization Delete() =>
        this with { Rotations = Rotations.RemoveAt(Selected), Selected = Math.Min(Selected, Rotations.Length - 2) };

    /// <summary>Подбирает свободное название для копии с учётом предельной длины и регистра.</summary>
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

/// <summary>Версионный каталог специализаций. Каждая содержит собственные правила и выбор.</summary>
public sealed record Library(int Version, ImmutableArray<Specialization> Profiles, [property: JsonRequired] int Current)
{
    /// <summary>Подготавливает единственный стартовый профиль при первом запуске.</summary>
    public static Library Start(string character) =>
        new(1, [new(character, "Воздаяние", [Rotation.Example], 0)], 0);
    /// <summary>Выбранный персонаж вместе со специализацией.</summary>
    [JsonIgnore] public Specialization Profile => Profiles[Current];
    /// <summary>Заменяет активный профиль, сохраняя остальные записи.</summary>
    public Library Update(Specialization profile) => this with { Profiles = Profiles.SetItem(Current, profile) };
    /// <summary>Выбирает существующую пару без учёта регистра или создаёт пустую специализацию.</summary>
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
