using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ArduionoGamepad.Rotations;

/// <summary>Идентификатор ручного эффекта из участника, типа и названия.</summary>
public readonly record struct EffectId(Unit Unit, bool Debuff, string Name)
{
    /// <summary>Собирает один ключ для проверки наличия, стаков или времени одного эффекта.</summary>
    public static EffectId From(Test test) => new(test.Unit, test.Metric.IsDebuff(), test.Name);
    // Нормализуем имя для сравнения без учёта регистра и крайних пробелов.
    internal EffectId Key => this with { Name = Name.Trim().Normalize().ToUpperInvariant() };
}

/// <summary>Число наложений и оставшиеся секунды активного учебного эффекта.</summary>
public sealed record SampleEffect(int Stacks, decimal Seconds);

/// <summary>Хранит одно ручное состояние. Оно не зависит от профессии и источника ротации.</summary>
public sealed record CombatSample
{
    /// <summary>Здоровье персонажа в процентах. При нуле действие не выбирается.</summary>
    [JsonRequired] public int Health { get; init; } = 30;
    /// <summary>Здоровье текущей цели в процентах.</summary>
    [JsonRequired] public int TargetHealth { get; init; } = 85;
    /// <summary>Здоровье союзника в процентах для правил поддержки.</summary>
    [JsonRequired] public int AllyHealth { get; init; } = 60;
    /// <summary>Основной ресурс в процентах.</summary>
    [JsonRequired] public int Primary { get; init; } = 70;
    /// <summary>Дополнительный ресурс в целых единицах.</summary>
    [JsonRequired] public int Secondary { get; init; } = 3;
    /// <summary>Введённое расстояние до цели в метрах.</summary>
    [JsonRequired] public decimal Distance { get; init; } = 4;
    /// <summary>Число противников в выбранной ситуации.</summary>
    [JsonRequired] public int Enemies { get; init; } = 1;
    /// <summary>Тип цели определяет применимость связанных с ней проверок.</summary>
    [JsonRequired] public TargetKind Target { get; init; } = TargetKind.Creature;
    /// <summary>Флаг боя из ручной формы.</summary>
    [JsonRequired] public bool InCombat { get; init; } = true;
    /// <summary>В этом примере у цели есть заклинание, которое можно прервать.</summary>
    [JsonRequired] public bool Interruptible { get; init; } = true;
    /// <summary>Событие нападения на персонажа отдельно от общего состояния боя.</summary>
    [JsonRequired] public bool Attacked { get; init; }

    // В файл набора эти коллекции попадают отдельно, чтобы сохранить сравнение имён без учёта регистра.
    internal ImmutableHashSet<string> Unavailable { get; private init; } =
        ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);
    // Только действующие эффекты. Отсутствие записи означает отсутствие эффекта.
    internal ImmutableDictionary<EffectId, SampleEffect> Effects { get; private init; } =
        ImmutableDictionary<EffectId, SampleEffect>.Empty;

    // Отделяем простые поля от коллекций, которые в файле сравнения записываются отдельными списками.
    internal CombatSample WithoutSignals() => this with
    {
        Unavailable = Unavailable.Clear(), Effects = Effects.Clear()
    };

    /// <summary>Способность доступна, пока в форме не отмечена обратная ситуация.</summary>
    public bool Ready(string ability) => !Unavailable.Contains(ability);
    /// <summary>Меняет доступность указанной способности в новой копии состояния.</summary>
    public CombatSample WithAbility(string ability, bool ready) => this with
    {
        Unavailable = ready ? Unavailable.Remove(ability) : Unavailable.Add(ability)
    };

    /// <summary>Находит эффект по нормализованному ключу или возвращает отсутствие значения.</summary>
    public SampleEffect? Effect(EffectId id) => Effects.GetValueOrDefault(id.Key);

    /// <summary>Проверяет число стаков и длительность. Пустое значение удаляет эффект из копии.</summary>
    public CombatSample WithEffect(EffectId id, SampleEffect? effect)
    {
        if (effect != null && (effect.Stacks < 1 || !Metric.BuffStacks.Info().Valid(effect.Stacks) ||
            effect.Seconds <= 0 || !Metric.BuffSeconds.Info().Valid(effect.Seconds)))
            throw new ArgumentOutOfRangeException(nameof(effect), "Активный эффект требует хотя бы один стак и положительное время.");
        return this with { Effects = effect == null ? Effects.Remove(id.Key) : Effects.SetItem(id.Key, effect) };
    }

    /// <summary>Сверяет поля с допустимыми значениями, общими для редактора и симулятора.</summary>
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

    // При отсутствии необходимой цели результат неизвестен. Подстановка нуля изменила бы смысл проверки.
    internal decimal? Read(Test test) =>
        Target == TargetKind.None && TestNeedsTarget(test) ? null : ReadValue(test);

    // Определяем зависимость от цели до применения оператора НЕ.
    internal static bool TestNeedsTarget(Test test) =>
        test.Metric is Metric.TargetHealth or Metric.Distance or Metric.Interruptible ||
        test.Metric.IsEffect() && test.Unit == Unit.Target;

    // Преобразуем нужный показатель в число. Логические значения представлены единицей и нулём.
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

/// <summary>Перечень дополнительных полей формы, зависящих от выбранной ротации.</summary>
public sealed record SampleFields(ImmutableArray<string> Abilities, ImmutableArray<EffectId> Effects)
{
    /// <summary>Собирает без повторов названия способностей и эффектов из правил и их вложенных условий.</summary>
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
