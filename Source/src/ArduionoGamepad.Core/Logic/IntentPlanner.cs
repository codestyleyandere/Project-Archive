using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Logic;

/// <summary>Сортирует тестовые варианты по приоритету, сохраняя порядок при равенстве.</summary>
public sealed class IntentPlanner : IIntentPlanner
{
    private readonly IReadOnlyList<Intent> _ordered;
    private readonly IReadOnlyList<Intent> _cleanup;

    /// <summary>Фиксирует порядок примеров, убирает дубликаты и отдельно сохраняет события завершения.</summary>
    public IntentPlanner(IEnumerable<Intent> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        _ordered = Array.AsReadOnly(samples
            .OrderByDescending(x => x.Priority)
            .DistinctBy(x => (x.Key, x.Kind))
            .ToArray());
        _cleanup = Array.AsReadOnly(_ordered.Where(x => x.Kind == IntentKind.KeyUp).ToArray());
    }

    /// <summary>При непригодном или несовпадающем снимке оставляет только события завершения.</summary>
    public IReadOnlyList<Intent> Plan(WorldSnapshot snapshot, in GcdBudget budget) =>
        budget.SampleMs == snapshot.TimestampMs && budget.WithinHorizon && snapshot.Health > 0
            ? _ordered : _cleanup;
}

/// <summary>Проверяет ограничения стенда перед передачей учебного события следующему компоненту.</summary>
public sealed class IntentValidator : IIntentValidator
{
    /// <summary>Возвращает первую причину отказа и не исправляет исходные данные за вызывающий код.</summary>
    public bool Validate(Intent intent, WorldSnapshot snapshot, in GcdBudget budget, out string? reason)
    {
        reason = intent.Kind switch
        {
            IntentKind.KeyUp when intent.Key.Id != 0 => null,
            IntentKind.MouseMove => "В Intent отсутствуют координаты движения.",
            not IntentKind.KeyDown => "Неизвестный вид или пустой маркер.",
            _ when intent.Key.Id == 0 => "Пустой маркер.",
            _ when string.IsNullOrWhiteSpace(intent.Reason) => "Не указана причина.",
            _ when !budget.IsFresh || budget.SampleMs != snapshot.TimestampMs => "Снимок устарел или не совпадает.",
            _ when snapshot.Health <= 0 || snapshot.Health > snapshot.MaxHealth => "Неверное состояние персонажа.",
            _ when snapshot.IsCasting => "Действие ещё выполняется.",
            _ when snapshot.GcdActive || snapshot.GcdRemainingMs != 0 || budget.RemainingMs != 0 =>
                "Ожидается новый снимок с завершённым GCD.",
            _ => null
        };
        return reason is null;
    }
}
