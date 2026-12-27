using Sirus.Core.Model;

namespace Sirus.Core.Input;

public interface IInputSink
{
    Task PressAsync(HidKey key, int holdMs, CancellationToken ct);
    Task MoveMouseAsync(int dx, int dy, CancellationToken ct);
    Task ReleaseAllAsync(CancellationToken ct);
}

internal static class InputChecks
{
    public static void Press(HidKey key, int holdMs)
    {
        if (key.Id == 0)
            throw new ArgumentOutOfRangeException(nameof(key));
        if (holdMs is < 1 or > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(holdMs));
    }
}
