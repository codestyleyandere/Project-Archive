using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Logic;

// Предложение действия и проверка его допустимости на стенде разделены. Оба этапа получают один снимок.

/// <summary>Контракт отбора предложений на заданном состоянии локального стенда.</summary>
public interface IIntentPlanner
{
    /// <summary>Возвращает кандидатов по снимку и рассчитанной для него оценке времени.</summary>
    IReadOnlyList<Intent> Plan(WorldSnapshot snapshot, in GcdBudget budget);
}

/// <summary>Описание учебного события с приоритетом и объяснением выбора.</summary>
public sealed record Intent(HidKey Key, IntentKind Kind, int Priority, string Reason);
/// <summary>Варианты событий контракта. Наличие варианта не означает поддержку его выполнения.</summary>
public enum IntentKind { KeyDown, KeyUp, MouseMove }

/// <summary>Независимая проверка результата планирования на том же снимке.</summary>
public interface IIntentValidator
{
    /// <summary>Сообщает о допустимости кандидата. При отказе возвращает текст для журнала в reason.</summary>
    bool Validate(Intent intent, WorldSnapshot snapshot, in GcdBudget budget, out string? reason);
}
