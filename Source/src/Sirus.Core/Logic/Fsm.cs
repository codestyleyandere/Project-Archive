namespace Sirus.Core.Logic;

public enum SessionState { Stopped, Running, Paused }
public enum SessionCommand { Start, Pause, Resume, Stop }

public static class Fsm
{
    public static SessionState Next(SessionState current, SessionCommand command) => (current, command) switch
    {
        (SessionState.Stopped, SessionCommand.Start) => SessionState.Running,
        (SessionState.Running, SessionCommand.Pause) => SessionState.Paused,
        (SessionState.Paused, SessionCommand.Resume) => SessionState.Running,
        (_, SessionCommand.Stop) => SessionState.Stopped,
        _ => throw new InvalidOperationException($"Команда {command} недоступна в состоянии {current}.")
    };
}
