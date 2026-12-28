namespace ArduionoGamepad.Core.Logic;

// Разрешённые переходы сеанса. Повторная остановка всегда безопасна, остальные недопустимые переходы дают ошибку.

/// <summary>Состояния, общие для учебных сеансов и их журналов.</summary>
public enum SessionState { Stopped, Running, Paused }
/// <summary>Команды управления. Продолжение и новый запуск различаются.</summary>
public enum SessionCommand { Start, Pause, Resume, Stop }

/// <summary>Единая таблица переходов, не зависящая от кнопок и таймера.</summary>
public static class Fsm
{
    /// <summary>Возвращает новое состояние или сообщает о недопустимой команде до изменения сеанса.</summary>
    public static SessionState Next(SessionState current, SessionCommand command) => (current, command) switch
    {
        (SessionState.Stopped, SessionCommand.Start) => SessionState.Running,
        (SessionState.Running, SessionCommand.Pause) => SessionState.Paused,
        (SessionState.Paused, SessionCommand.Resume) => SessionState.Running,
        (_, SessionCommand.Stop) => SessionState.Stopped,
        _ => throw new InvalidOperationException($"Команда {command} недоступна в состоянии {current}.")
    };
}
