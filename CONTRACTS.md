# CONTRACTS

```csharp
public interface IProcessMemory : IDisposable
{
    int Pid { get; }
    bool IsAlive { get; }
    nuint MainModuleBase { get; }
    int MainModuleSize { get; }
    byte[] ReadBytes(nuint address, int length);
    T Read<T>(nuint address) where T : unmanaged;
    nuint ReadPointer(nuint address);   // uint32 -> nuint, бросает на 0
    bool TryRead<T>(nuint address, out T value) where T : unmanaged;
}

public interface IWorldReader
{
    bool TryRead(out WorldSnapshot snapshot);
}

public sealed record WorldSnapshot(
    WoWGuid PlayerGuid, Vec3 Position, float Facing,
    int Health, int MaxHealth, int Power, int MaxPower,
    WoWGuid TargetGuid, bool TargetInRange, float TargetDistance,
    bool GcdActive, int GcdRemainingMs, bool IsCasting,
    IReadOnlyList<Aura> Auras, IReadOnlyDictionary<int, int> CooldownsMs,
    long TimestampMs);

public interface IIntentPlanner
{
    IReadOnlyList<Intent> Plan(WorldSnapshot snapshot, in GcdBudget budget);
}

public sealed record Intent(HidKey Key, IntentKind Kind, int Priority, string Reason);
public enum IntentKind { KeyDown, KeyUp, MouseMove }

public interface IIntentValidator
{
    bool Validate(Intent intent, WorldSnapshot snapshot, in GcdBudget budget, out string? reason);
}

public interface IInputSink
{
    Task PressAsync(HidKey key, int holdMs, CancellationToken ct);
    Task MoveMouseAsync(int dx, int dy, CancellationToken ct);
    Task ReleaseAllAsync(CancellationToken ct);
}

public interface ISerialTransport
{
    bool IsOpen { get; }
    Task OpenAsync(string port, int baud, CancellationToken ct);
    Task WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken ct);
    Task<byte[]> ReadFrameAsync(CancellationToken ct);
}
```
