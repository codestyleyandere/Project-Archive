using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Input;

// Контракт приёмника тестовых событий. В локальной демонстрации используется имитация.

/// <summary>Абстракция учебных событий ввода. Текущие примеры используют локальные приёмники.</summary>
public interface IInputSink
{
    /// <summary>Регистрирует образец с длительностью в миллисекундах и поддержкой отмены.</summary>
    Task PressAsync(HidKey key, int holdMs, CancellationToken ct);
    /// <summary>Принимает относительное смещение в системе координат примера.</summary>
    Task MoveMouseAsync(int dx, int dy, CancellationToken ct);
    /// <summary>Закрывает все незавершённые состояния приёмника.</summary>
    Task ReleaseAllAsync(CancellationToken ct);
}

/// <summary>Общие проверки образцов до передачи в приёмник.</summary>
internal static class InputChecks
{
    /// <summary>Отклоняет пустой идентификатор и недопустимое время учебного события.</summary>
    public static void Press(HidKey key, int holdMs)
    {
        if (key.Id == 0)
            throw new ArgumentOutOfRangeException(nameof(key));
        if (holdMs is < 1 or > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(holdMs));
    }
}
