using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ArduionoGamepad.Rotations;

// Эти эффекты относятся только к локальному упражнению. По тексту способности или клавише
// нельзя определить урон. Для новой способности пользователь явно выбирает результат.
/// <summary>Допустимые эффекты учебной способности. Совет сам по себе не меняет состояние.</summary>
public enum TrainingKind { Advice, Damage, Guard, Interrupt }

/// <summary>Вид учебного действия и урон в процентах здоровья условной цели.</summary>
public sealed record TrainingEffect([property: JsonRequired] TrainingKind Kind, int Damage = 0)
{
    /// <summary>Русская подпись для списка правил и разбора.</summary>
    public string Label => Kind switch
    {
        TrainingKind.Damage => $"Урон · {Damage}%",
        TrainingKind.Guard => "Защита",
        TrainingKind.Interrupt => "Прерывание",
        _ => "Только совет"
    };
}

/// <summary>Состояние цели до и после одной попытки с объяснением результата.</summary>
public sealed record TrainingStep(string Ability, int PreviousHealth, int Health, bool Applied, string Reason);

/// <summary>Учебная встреча с одной целью. Таймер идёт только за описанные изменения состояния.</summary>
public sealed record TrainingDuel(ImmutableArray<TrainingStep> Steps, CombatSample Final, string Reason)
{
    /// <summary>Количество шагов, действительно применивших эффект.</summary>
    public int Applied => Steps.Count(step => step.Applied);
    /// <summary>Условные полторы секунды за применённое действие, независимо от частоты окна.</summary>
    public TimeSpan Duration => TimeSpan.FromMilliseconds(Applied * 1500);
    /// <summary>Только подтверждённый переход от живой цели к нулевому здоровью считается победой.</summary>
    public bool Defeated => Steps is [.., { Applied: true, PreviousHealth: > 0, Health: 0 }];

    /// <summary>Проигрывает пример до первого условия остановки, сохраняя исходный снимок неизменным.</summary>
    public static TrainingDuel Play(IRotationPreview preview, Rotation rotation, CombatSample initial) =>
        Play(preview, rotation, initial, null);

    // При сравнении можно использовать уже вычисленное первое решение. Изменение данных требует повторной оценки.
    internal static TrainingDuel Play(IRotationPreview preview, Rotation rotation, CombatSample initial, Preview? first)
    {
        RotationValidation.Check(rotation);
        initial.Validate();
        var steps = ImmutableArray.CreateBuilder<TrainingStep>();
        var state = initial;
        TrainingDuel Finish(string reason) => new(steps.ToImmutable(), state, reason);
        if (state.Target is not (TargetKind.Creature or TargetKind.EnemyPlayer or TargetKind.Boss))
            return Finish("Для поединка нужен живой противник.");
        if (state.TargetHealth == 0)
            return Finish("У цели уже 0% здоровья. Нового поражения нет.");

        // Каждый результат уменьшает здоровье хотя бы на 1% или исчерпывает способность
        // до конца встречи. Поэтому на исход достаточно 100 ударов и по одному особому действию.
        int limit = state.TargetHealth + rotation.Rules.Length;
        bool dependsOnHealth = rotation.Rules.Any(rule => rule.When.Leaves().Any(t => t.Metric == Metric.TargetHealth));
        Preview? current = first;
        for (int i = 0; i < limit; i++)
        {
            current ??= preview.Evaluate(rotation, state);
            var choice = current.Selected;
            if (choice == null)
                return Finish("Нет подходящего правила.");
            var rule = choice.Rule;
            int before = state.TargetHealth;
            TrainingDuel Advice(string reason)
            {
                steps.Add(new(rule.Ability, before, before, false, reason));
                return Finish(reason);
            }

            switch (rule.Training?.Kind)
            {
                case TrainingKind.Damage:
                    state = state with { TargetHealth = Math.Max(0, before - rule.Training.Damage) };
                    break;
                case TrainingKind.Guard:
                    state = state.WithAbility(rule.Ability, false) with { Attacked = false };
                    break;
                case TrainingKind.Interrupt:
                    if (!state.Interruptible)
                        return Advice("Нет заклинания для прерывания.");
                    state = state.WithAbility(rule.Ability, false) with { Interruptible = false };
                    break;
                default:
                    return Advice("Только совет. Задайте эффект для демо в редакторе правила.");
            }
            // Если изменилось только здоровье цели и ни одно условие его не читает,
            // повтор той же атаки не требует нового разбора всего списка правил.
            if (dependsOnHealth || rule.Training.Kind != TrainingKind.Damage)
                current = null;
            steps.Add(new(rule.Ability, before, state.TargetHealth, true, rule.Training.Label));
            if (state.TargetHealth == 0)
                return Finish("Здоровье учебной цели снизилось до нуля.");
        }
        return Finish("Достигнут предел учебных действий.");
    }
}
